using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace NearDesk
{
    internal sealed class VideoQuality
    {
        public readonly byte Id;
        public readonly int MaxWidth, JpegQuality, Interval;
        public readonly string Name;
        VideoQuality(byte id, string name, int width, int quality, int interval) { Id = id; Name = name; MaxWidth = width; JpegQuality = quality; Interval = interval; }
        public static readonly VideoQuality Smooth = new VideoQuality(0, "流畅 · 1600 / 65%", 1600, 65, 33);
        public static readonly VideoQuality High = new VideoQuality(1, "高清 · 2560 / 90%", 2560, 90, 33);
        public static readonly VideoQuality Original = new VideoQuality(2, "原画 · 原始分辨率 / 95%", 0, 95, 50);
        public static VideoQuality FromId(byte id) { if (id == 0) return Smooth; if (id == 1) return High; if (id == 2) return Original; throw new System.IO.IOException("无效的画质选项。"); }
        public override string ToString() { return Name; }
    }
    internal sealed class KnownDevice
    {
        public string Id, Name, Ip;
        public int Port;
        public override string ToString() { return Name + "  ·  " + Ip; }
        public static bool ValidId(string id) { return id != null && Regex.IsMatch(id, "\\A[0-9A-F]{64}\\z"); }
        public string Serialize() { return Id + "|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Name)) + "|" + Ip + "|" + Port; }
        public static KnownDevice Parse(string text)
        {
            try {
                string[] fields = text.Split('|'); int port;
                if (fields.Length != 4 || !ValidId(fields[0]) || !AppRules.ValidIp(fields[2]) || !int.TryParse(fields[3], out port) || port < 1 || port > 65535) return null;
                string name = Encoding.UTF8.GetString(Convert.FromBase64String(fields[1]));
                if (name.Length < 1 || name.Length > 128 || name.Any(char.IsControl)) return null;
                return new KnownDevice { Id = fields[0], Name = name, Ip = fields[2], Port = port };
            } catch (FormatException) { return null; }
        }
    }
    // Advertisements locate candidates only. TLS fingerprint verification remains mandatory.
    internal sealed class DiscoveryResponder : IDisposable
    {
        public const int DefaultPort = 45833;
        readonly UdpClient socket;
        readonly string identity, name;
        readonly int servicePort;
        public int Port { get { return ((IPEndPoint)socket.Client.LocalEndPoint).Port; } }
        public DiscoveryResponder(string id, string machineName, int tcpPort, int udpPort)
        {
            if (!KnownDevice.ValidId(id)) throw new ArgumentException("Invalid device identity");
            identity = id; name = Convert.ToBase64String(Encoding.UTF8.GetBytes(machineName)); servicePort = tcpPort;
            socket = new UdpClient(new IPEndPoint(IPAddress.Any, udpPort));
            Task.Run((Action)Listen);
        }
        void Listen()
        {
            var recently = new Dictionary<string, DateTime>();
            try { while (true) {
                IPEndPoint peer = new IPEndPoint(IPAddress.Any, 0); byte[] data = socket.Receive(ref peer);
                if (data.Length > 128 || !Wire.LocalAddress(peer.Address)) continue;
                string request = Encoding.ASCII.GetString(data);
                const string prefix = "NEARDESK_DISCOVER_1|";
                if (!request.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string nonce = request.Substring(prefix.Length);
                if (!Regex.IsMatch(nonce, "\\A[0-9a-f]{32}\\z")) continue;
                string ip = peer.Address.ToString(); DateTime last;
                if (recently.TryGetValue(ip, out last) && DateTime.UtcNow - last < TimeSpan.FromMilliseconds(250)) continue;
                if (recently.Count >= 512) recently.Clear(); recently[ip] = DateTime.UtcNow;
                byte[] answer = Encoding.UTF8.GetBytes("NEARDESK_DEVICE_1|" + nonce + "|" + identity + "|" + servicePort + "|" + name);
                socket.Send(answer, answer.Length, peer);
            } } catch (ObjectDisposedException) { } catch (SocketException) { }
        }
        public void Dispose() { socket.Close(); }
    }
    internal static class DeviceDiscovery
    {
        public static string[] Targets(string previousIp)
        {
            var targets = new HashSet<string>(); targets.Add("255.255.255.255");
            if (AppRules.ValidIp(previousIp ?? "")) targets.Add(previousIp);
            try {
                foreach (var network in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
                    foreach (var address in network.GetIPProperties().UnicastAddresses) {
                        if (address.Address.AddressFamily != AddressFamily.InterNetwork || !Wire.LocalAddress(address.Address) || address.IPv4Mask == null) continue;
                        byte[] ip = address.Address.GetAddressBytes(), mask = address.IPv4Mask.GetAddressBytes();
                        if (mask.All(b => b == 255)) continue;
                        targets.Add(new IPAddress(ip.Select((b, i) => (byte)(b | (255 ^ mask[i]))).ToArray()).ToString());
                    }
            } catch (NetworkInformationException) { }
            return targets.Take(32).ToArray();
        }
        public static KnownDevice[] Discover(string previousIp) { return Discover(DiscoveryResponder.DefaultPort, Targets(previousIp), 2200); }
        public static KnownDevice[] Find(KnownDevice device) { return Discover(DiscoveryResponder.DefaultPort, Targets(device.Ip), 2200, device.Id); }
        internal static KnownDevice ParseReply(byte[] data, string nonce, IPEndPoint source)
        {
            if (data.Length > 1024 || !Wire.LocalAddress(source.Address)) return null;
            string[] fields = Encoding.UTF8.GetString(data).Split('|');
            if (fields.Length != 5 || fields[0] != "NEARDESK_DEVICE_1" || fields[1] != nonce) return null;
            return KnownDevice.Parse(fields[2] + "|" + fields[4] + "|" + source.Address + "|" + fields[3]);
        }
        internal static KnownDevice[] Discover(int port, string[] targets, int milliseconds, string expectedId = null)
        {
            string nonce = Guid.NewGuid().ToString("N");
            byte[] request = Encoding.ASCII.GetBytes("NEARDESK_DISCOVER_1|" + nonce);
            var found = new Dictionary<string, KnownDevice>();
            using (var socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0))) {
                socket.EnableBroadcast = true; socket.Client.ReceiveTimeout = 100;
                var timer = Stopwatch.StartNew(); long lastSend = -1000;
                while (timer.ElapsedMilliseconds < milliseconds) {
                    if (timer.ElapsedMilliseconds - lastSend >= 750) {
                        foreach (string target in targets.Take(32)) try { socket.Send(request, request.Length, new IPEndPoint(IPAddress.Parse(target), port)); } catch (SocketException) { }
                        lastSend = timer.ElapsedMilliseconds;
                    }
                    try {
                        var source = new IPEndPoint(IPAddress.Any, 0); byte[] reply = socket.Receive(ref source);
                        var candidate = ParseReply(reply, nonce, source);
                        if (candidate != null && found.Count < 64) found[candidate.Id + "|" + candidate.Ip] = candidate;
                        if (candidate != null && candidate.Id == expectedId) return found.Values.ToArray();
                    } catch (SocketException ex) { if (ex.SocketErrorCode != SocketError.TimedOut && ex.SocketErrorCode != SocketError.ConnectionReset) throw; }
                }
            }
            return found.Values.ToArray();
        }
    }
}
