using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NearDesk
{
    internal sealed class LocalSettings
    {
        readonly string folder;
        public LocalSettings(string path) { folder = path; Directory.CreateDirectory(folder); }
        public string Read(string name)
        {
            string path = Path.Combine(folder, name);
            if (!File.Exists(path)) return null;
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser));
        }
        public void Write(string name, string value)
        {
            string path = Path.Combine(folder, name), temp = path + ".tmp";
            File.WriteAllBytes(temp, ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
        public X509Certificate2 Certificate()
        {
            string saved = Read("identity.dat");
            if (saved != null) return new X509Certificate2(Convert.FromBase64String(saved), "", X509KeyStorageFlags.Exportable);
            using (var rsa = new RSACng(2048)) {
                var request = new CertificateRequest("CN=NearDesk", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
                request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
                var purposes = new OidCollection(); purposes.Add(new Oid("1.3.6.1.5.5.7.3.1"));
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(purposes, false));
                using (var cert = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(5))) {
                    byte[] bytes = cert.Export(X509ContentType.Pfx, "");
                    Write("identity.dat", Convert.ToBase64String(bytes));
                    return new X509Certificate2(bytes, "", X509KeyStorageFlags.Exportable);
                }
            }
        }
        public string Pin(string ip) { return Read("peer-" + ip + ".dat"); }
        public void Trust(string ip, string fingerprint) { Write("peer-" + ip + ".dat", fingerprint); }
        public string DevicePassword(string identity)
        {
            if (!KnownDevice.ValidId(identity)) return null;
            string value = Read("credential-" + identity + ".dat");
            return AppRules.ValidPassword(value) ? value : null;
        }
        public void SaveDevicePassword(string identity, string value)
        {
            if (!KnownDevice.ValidId(identity) || !AppRules.ValidPassword(value)) throw new ArgumentException("无效设备或密码。");
            Write("credential-" + identity + ".dat", value);
        }
        public void ForgetDevicePassword(string identity)
        {
            if (!KnownDevice.ValidId(identity)) return;
            string file = Path.Combine(folder, "credential-" + identity + ".dat");
            if (File.Exists(file)) File.Delete(file);
        }
        public KnownDevice[] Devices()
        {
            string text = Read("devices.dat");
            if (text == null) {
                // Import device identities confirmed by version 1.0, which indexed trust by IP.
                var imported = new List<KnownDevice>();
                foreach (var file in Directory.GetFiles(folder, "peer-*.dat").Take(64)) {
                    string name = Path.GetFileNameWithoutExtension(file), ip = name.Substring(5);
                    if (!AppRules.ValidIp(ip)) continue;
                    string id = Read(Path.GetFileName(file));
                    if (KnownDevice.ValidId(id)) imported.Add(new KnownDevice { Id = id, Name = "已信任设备 " + ip, Ip = ip, Port = Wire.Port });
                }
                return imported.GroupBy(d => d.Id).Select(g => g.First()).ToArray();
            }
            return text.Split('\n').Take(64).Select(KnownDevice.Parse).Where(d => d != null).GroupBy(d => d.Id).Select(g => g.First()).ToArray();
        }
        public void Remember(KnownDevice device)
        {
            if (KnownDevice.Parse(device.Serialize()) == null) throw new ArgumentException("无效设备记录。");
            var previous = Devices();
            var all = new[] { device }.Concat(previous.Where(d => d.Id != device.Id)).Take(64).ToArray();
            Write("devices.dat", string.Join("\n", all.Select(d => d.Serialize())));
            foreach (var removed in previous.Where(d => !all.Any(saved => saved.Id == d.Id))) ForgetDevicePassword(removed.Id);
            Trust(device.Ip, device.Id);
        }
        public void ClearTrust() {
            foreach (string file in Directory.GetFiles(folder, "peer-*.dat")) File.Delete(file);
            foreach (string file in Directory.GetFiles(folder, "credential-*.dat")) File.Delete(file);
            Write("devices.dat", "");
        }
        public static string Fingerprint(X509Certificate certificate)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(certificate.GetRawCertData())).Replace("-", "");
        }
    }
    internal sealed class Packet
    {
        public byte Kind;
        public byte[] Data;
        public Packet(byte kind, byte[] data) { Kind = kind; Data = data; }
    }
    internal static class Wire
    {
        public const int Port = 45832;
        public const byte Auth = 1, Welcome = 2, Frame = 3, Input = 4, Release = 5, Ping = 6, Denied = 7, Quality = 8, StreamOptions = 9, FrameAck = 10;
        public const int MaxFrame = 48 * 1024 * 1024;
        public static byte[] Text(string text) { return Encoding.UTF8.GetBytes(text); }
        public static void Write(Stream stream, byte kind, byte[] data)
        {
            // Small control packets occupy one TLS write instead of three tiny records.
            if (data.Length <= 4096) {
                byte[] packet = new byte[data.Length + 5]; Buffer.BlockCopy(BitConverter.GetBytes(data.Length + 1), 0, packet, 0, 4);
                packet[4] = kind; Buffer.BlockCopy(data, 0, packet, 5, data.Length); stream.Write(packet, 0, packet.Length);
            } else {
                byte[] header = new byte[5]; Buffer.BlockCopy(BitConverter.GetBytes(data.Length + 1), 0, header, 0, 4); header[4] = kind;
                stream.Write(header, 0, header.Length); stream.Write(data, 0, data.Length);
            }
        }
        static byte[] Exact(Stream stream, int count)
        {
            var data = new byte[count]; int offset = 0;
            while (offset < count) { int read = stream.Read(data, offset, count - offset); if (read == 0) throw new EndOfStreamException("对方已断开连接。"); offset += read; }
            return data;
        }
        public static Packet Read(Stream stream, int maximum)
        {
            int length = BitConverter.ToInt32(Exact(stream, 4), 0);
            if (length < 1 || length > maximum) throw new IOException("收到无效的数据长度。");
            int kind = stream.ReadByte(); if (kind < 0) throw new EndOfStreamException();
            return new Packet((byte)kind, Exact(stream, length - 1));
        }
        public static bool LocalAddress(IPAddress address)
        {
            if (address.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] a = address.GetAddressBytes();
            return a[0] == 10 || a[0] == 127 || (a[0] == 192 && a[1] == 168) || (a[0] == 172 && a[1] >= 16 && a[1] <= 31) || (a[0] == 169 && a[1] == 254);
        }
    }
    internal sealed class HostService : IDisposable
    {
        readonly object gate = new object();
        readonly X509Certificate2 certificate;
        readonly Func<IFrameSource> captureFactory;
        readonly Func<NativeInput> inputFactory;
        readonly Dictionary<string, Queue<DateTime>> failures = new Dictionary<string, Queue<DateTime>>();
        readonly HashSet<TcpClient> pending = new HashSet<TcpClient>();
        TcpListener listener;
        TcpClient active;
        NativeInput activeInput;
        DiscoveryResponder discovery;
        public bool Discoverable { get { lock (gate) return discovery != null; } }
        string password;
        bool inputAllowed;
        int generation;
        public event Action<string> Status;
        public int Port { get; private set; }
        public bool Running { get { lock (gate) return listener != null; } }
        public HostService(X509Certificate2 cert, Func<byte[]> frameSource, Func<NativeInput> inputs) : this(cert, quality => frameSource(), inputs) { }
        public HostService(X509Certificate2 cert, Func<VideoQuality, byte[]> frameSource, Func<NativeInput> inputs) : this(cert, () => new DelegateFrameSource(frameSource), inputs) { }
        public HostService(X509Certificate2 cert, Func<IFrameSource> frameFactory, Func<NativeInput> inputs) { certificate = cert; captureFactory = frameFactory; inputFactory = inputs; }
        public void Start(string value, bool allowInput, int port)
        {
            Stop();
            lock (gate) {
                password = value; inputAllowed = allowInput;
                var next = new TcpListener(IPAddress.Any, port);
                next.Start(8); listener = next; Port = ((IPEndPoint)next.LocalEndpoint).Port;
                if (port == Wire.Port) {
                    try { discovery = new DiscoveryResponder(LocalSettings.Fingerprint(certificate), Environment.MachineName, Port, DiscoveryResponder.DefaultPort); }
                    catch (SocketException) { discovery = null; }
                }
                int epoch = generation;
                Task.Run(() => Accept(next, epoch));
            }
        }
        void Report(string value) { var handler = Status; if (handler != null) handler(value); }
        void Accept(TcpListener source, int epoch)
        {
            try { while (true) {
                var client = source.AcceptTcpClient();
                lock (gate) {
                    if (epoch != generation || !Wire.LocalAddress(((IPEndPoint)client.Client.RemoteEndPoint).Address) || pending.Count >= 4) { client.Close(); continue; }
                    pending.Add(client);
                }
                Task.Run(() => Serve(client, epoch));
            } } catch (SocketException) { } catch (ObjectDisposedException) { }
        }
        bool Throttled(string ip)
        {
            Queue<DateTime> queue;
            if (!failures.TryGetValue(ip, out queue)) return false;
            while (queue.Count > 0 && DateTime.UtcNow - queue.Peek() > TimeSpan.FromMinutes(1)) queue.Dequeue();
            return queue.Count >= 5;
        }
        void Serve(TcpClient client, int epoch)
        {
            NativeInput input = null; bool claimed = false;
            try {
                string ip = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString();
                lock (gate) if (Throttled(ip)) return;
                client.NoDelay = true; client.ReceiveTimeout = 120000; client.SendTimeout = 12000;
                using (var ssl = new SslStream(client.GetStream(), false)) {
                    ssl.AuthenticateAsServer(certificate, false, SslProtocols.Tls12, false);
                    Packet auth = Wire.Read(ssl, 1024);
                    string supplied = Encoding.UTF8.GetString(auth.Data);
                    bool controls;
                    lock (gate) {
                        if (epoch != generation || listener == null) return;
                        if (auth.Kind != Wire.Auth || !AppRules.ValidPassword(supplied) || !AppRules.PasswordEquals(supplied, password)) {
                            Queue<DateTime> queue;
                            if (!failures.TryGetValue(ip, out queue)) {
                                if (failures.Count > 256) failures.Clear();
                                failures[ip] = queue = new Queue<DateTime>();
                            }
                            queue.Enqueue(DateTime.UtcNow);
                            Wire.Write(ssl, Wire.Denied, Wire.Text("密码不正确。连续失败 5 次后需等待一分钟。")); return;
                        }
                        if (active != null) { Wire.Write(ssl, Wire.Denied, Wire.Text("本机已有一个远程会话，请稍后再试。")); return; }
                        active = client; claimed = true; controls = inputAllowed;
                    }
                    Wire.Write(ssl, Wire.Welcome, new byte[] { (byte)(controls ? 1 : 0), 3 }.Concat(Wire.Text(Environment.MachineName)).ToArray());
                    client.ReceiveTimeout = 12000;
                    input = inputFactory();
                    lock (gate) { if (epoch != generation) return; activeInput = input; }
                    Report("●  " + ip + (controls ? " 正在控制本机" : " 正在查看本机"));
                    NativeInput currentInput = input;
                    VideoQuality profile = VideoQuality.Original;
                    int useFrameAck = 0;
                    var acknowledged = new AutoResetEvent(false);
                    Action<Packet> dispatch = packet => {
                            lock (gate) {
                                if (epoch != generation) throw new IOException("本机访问已关闭。");
                                if (packet.Kind == Wire.Input && controls) currentInput.Apply(packet.Data);
                                else if (packet.Kind == Wire.Release) currentInput.ReleaseAll();
                                else if (packet.Kind == Wire.Quality && packet.Data.Length == 1) Interlocked.Exchange(ref profile, VideoQuality.FromId(packet.Data[0]));
                                else if (packet.Kind == Wire.StreamOptions && packet.Data.Length == 1 && packet.Data[0] == 1) Volatile.Write(ref useFrameAck, 1);
                                else if (packet.Kind == Wire.FrameAck && packet.Data.Length == 0) acknowledged.Set();
                                else if (packet.Kind != Wire.Ping && packet.Kind != Wire.Input) throw new IOException("无效控制消息。");
                            }
                    };
                    // New clients negotiate before any frame is sent, eliminating startup backlog.
                    dispatch(Wire.Read(ssl, 1024));
                    var reader = Task.Run(() => {
                        try { while (true) {
                            dispatch(Wire.Read(ssl, 1024));
                        } } catch { client.Close(); } finally { acknowledged.Set(); }
                    });
                    try { using (var frames = new LatestFramePump(captureFactory, () => Volatile.Read(ref profile))) {
                        while (!reader.IsCompleted) {
                            lock (gate) if (epoch != generation) break;
                            var frame = frames.Take(250); if (frame == null) continue;
                            Wire.Write(ssl, Wire.Frame, frame.Data);
                            // Keep a single frame in transit. Capture continues into the newest-frame slot.
                            if (Volatile.Read(ref useFrameAck) != 0) {
                                while (!acknowledged.WaitOne(100)) { if (reader.IsCompleted) break; lock (gate) if (epoch != generation) break; }
                            }
                        }
                    } } finally { client.Close(); reader.ContinueWith(task => acknowledged.Dispose(), TaskScheduler.Default); }
                }
            } catch (Exception ex) { if (claimed && !(ex is IOException) && !(ex is SocketException) && !(ex is ObjectDisposedException)) Report("会话结束：" + ex.Message); }
            finally {
                client.Close();
                if (input != null) input.Dispose();
                lock (gate) { pending.Remove(client); if (active == client) { active = null; activeInput = null; } }
                lock (gate) if (claimed && epoch == generation) Report("●  远程会话已结束");
            }
        }
        public void Stop()
        {
            lock (gate) {
                generation++;
                if (listener != null) { listener.Stop(); listener = null; }
                if (discovery != null) { discovery.Dispose(); discovery = null; }
                foreach (var client in pending) client.Close();
                if (activeInput != null) { activeInput.Dispose(); activeInput = null; }
                active = null;
            }
        }
        public void Dispose() { Stop(); certificate.Dispose(); }
    }
    internal sealed class RemoteClient : IDisposable
    {
        readonly TcpClient tcp;
        readonly SslStream stream;
        readonly ControlOutbox outgoing = new ControlOutbox();
        int disposed;
        public bool CanControl { get; private set; }
        public bool CanSetQuality { get; private set; }
        public bool CanUseFrameAck { get; private set; }
        public string PeerId { get; private set; }
        public string PeerName { get; private set; }
        public event Action<byte[]> Frame;
        public event Action<string> Ended;
        RemoteClient(TcpClient client, SslStream ssl, bool controls) { tcp = client; stream = ssl; CanControl = controls; }
        public static RemoteClient Connect(string ip, string password, Func<X509Certificate, bool> trust, int port)
        {
            var tcp = new TcpClient();
            try {
                var connect = tcp.ConnectAsync(ip, port);
                if (!connect.Wait(6000)) throw new IOException("连接超时，请检查 IP、同一局域网及 Windows 防火墙。");
                connect.GetAwaiter().GetResult();
                tcp.NoDelay = true; tcp.ReceiveTimeout = 120000; tcp.SendTimeout = 12000;
                var ssl = new SslStream(tcp.GetStream(), false, (sender, cert, chain, errors) => cert != null && trust(cert));
                try {
                    ssl.AuthenticateAsClient("NearDesk", null, SslProtocols.Tls12, false);
                    Wire.Write(ssl, Wire.Auth, Wire.Text(password));
                    Packet answer = Wire.Read(ssl, 1024);
                    if (answer.Kind == Wire.Denied) throw new IOException(Encoding.UTF8.GetString(answer.Data));
                    if (answer.Kind != Wire.Welcome || answer.Data.Length < 1) throw new IOException("对方使用了不兼容的协议。");
                    tcp.ReceiveTimeout = 12000;
                    var connected = new RemoteClient(tcp, ssl, answer.Data[0] == 1) {
                        CanSetQuality = answer.Data.Length >= 2 && (answer.Data[1] & 1) != 0,
                        CanUseFrameAck = answer.Data.Length >= 2 && (answer.Data[1] & 2) != 0,
                        PeerId = LocalSettings.Fingerprint(ssl.RemoteCertificate),
                        PeerName = answer.Data.Length > 2 ? Encoding.UTF8.GetString(answer.Data, 2, answer.Data.Length - 2) : "远程工作站"
                    };
                    if (connected.CanUseFrameAck) Wire.Write(ssl, Wire.StreamOptions, new byte[] { 1 });
                    return connected;
                } catch { ssl.Dispose(); throw; }
            } catch { tcp.Close(); throw; }
        }
        public void Start()
        {
            Task.Run(() => {
                try { while (Volatile.Read(ref disposed) == 0) {
                    Packet packet;
                    if (outgoing.Take(out packet, 2000)) Wire.Write(stream, packet.Kind, packet.Data);
                    else Wire.Write(stream, Wire.Ping, new byte[0]);
                } } catch (Exception ex) { Finish(ex.Message); }
            });
            Task.Run(() => {
                try { while (Volatile.Read(ref disposed) == 0) {
                    Packet packet = Wire.Read(stream, Wire.MaxFrame);
                    if (packet.Kind != Wire.Frame || packet.Data.Length == 0) throw new IOException("收到无效屏幕数据。");
                    var handler = Frame; if (handler != null) handler(packet.Data);
                    if (CanUseFrameAck && !outgoing.Put(new Packet(Wire.FrameAck, new byte[0]))) throw new IOException("画面确认队列拥堵。");
                } } catch (Exception ex) { Finish(ex.Message); }
            });
        }
        public void Send(byte[] data)
        {
            if (!CanControl || Volatile.Read(ref disposed) != 0) return;
            if (!outgoing.Put(new Packet(Wire.Input, data))) Finish("控制消息拥堵，已断开以释放按键。");
        }
        public void Release() { if (Volatile.Read(ref disposed) == 0 && !outgoing.Put(new Packet(Wire.Release, new byte[0]))) Finish("连接拥堵，已释放会话。"); }
        public void SetQuality(VideoQuality quality)
        {
            if (CanSetQuality && Volatile.Read(ref disposed) == 0 && !outgoing.Put(new Packet(Wire.Quality, new[] { quality.Id }))) Finish("连接拥堵，请重新连接。");
        }
        void Finish(string message)
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            tcp.Close();
            outgoing.Close();
            var handler = Ended; if (handler != null) handler(message);
        }
        public void Dispose() { Finish("连接已关闭。"); }
    }
}
