using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading;
using System.Windows.Media.Imaging;

namespace NearDesk
{
    internal static class IntegrationTests
    {
        static readonly System.Collections.Generic.List<string> results = new System.Collections.Generic.List<string>();
        static void Check(bool condition, string name) { if (!condition) throw new Exception("FAIL: " + name); results.Add("PASS: " + name); }
        static void Wait(Func<bool> condition, string name) { if (!SpinWait.SpinUntil(condition, 6000)) throw new Exception("TIMEOUT: " + name); results.Add("PASS: " + name); }
        static void Reject(Action action, string name)
        {
            bool failed = false; try { action(); } catch { failed = true; }
            Check(failed, name);
        }
        public static void Run()
        {
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data-tests-" + Guid.NewGuid().ToString("N"));
            var store = new LocalSettings(root);
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "performance-results.txt"), "");
            try {
                Check(AppRules.ValidPassword("AbCd") && AppRules.ValidPassword("x") && !AppRules.ValidPassword("abc1") && !AppRules.ValidPassword("abc\n") && !AppRules.ValidPassword(""), "English-only password validation");
                Check(AppRules.PasswordEquals("NearDesk", "NEARDESK"), "Case-insensitive comparison");
                Check(AppRules.ValidIp("192.168.1.108") && AppRules.ValidIp("10.1.0.8") && !AppRules.ValidIp("8.8.8.8") && !AppRules.ValidIp("999.1.1.1") && !AppRules.ValidIp("127.1"), "LAN IPv4 validation");
                store.Write("password.dat", "MyLetters");
                Check(store.Read("password.dat") == "MyLetters" && !System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(root, "password.dat"))).Contains("MyLetters"), "DPAPI custom password persistence");
                using (var cert = store.Certificate()) using (var reloaded = store.Certificate()) {
                    Check(LocalSettings.Fingerprint(cert) == LocalSettings.Fingerprint(reloaded), "Stable self-signed device identity");
                    store.Trust("127.0.0.1", LocalSettings.Fingerprint(cert));
                    Check(store.Pin("127.0.0.1") == LocalSettings.Fingerprint(cert), "Persisted peer fingerprint");
                    Check(store.Devices().Length == 1 && store.Devices()[0].Id == LocalSettings.Fingerprint(cert), "Version 1.0 IP trust migrates to remembered identity");
                    string savedIdentity = LocalSettings.Fingerprint(cert);
                    store.SaveDevicePassword(savedIdentity, "RememberLetters");
                    Check(new LocalSettings(root).DevicePassword(savedIdentity) == "RememberLetters", "Remembered device password survives settings reload");
                    Check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(root, "credential-" + savedIdentity + ".dat"))).Contains("RememberLetters"), "Remembered password is protected by DPAPI at rest");
                    Check(store.DevicePassword(new string('F', 64)) == null, "Saved password is not reused for a different device identity");
                    store.ForgetDevicePassword(savedIdentity); Check(store.DevicePassword(savedIdentity) == null, "Individual saved password can be forgotten");
                    store.SaveDevicePassword(savedIdentity, "RememberLetters");
                    store.ClearTrust(); Check(store.Pin("127.0.0.1") == null, "Clear device trust");
                    Check(store.DevicePassword(savedIdentity) == null, "Clearing trusted devices also removes stored remote passwords");
                    byte[] actualFrame = DesktopCapture.Capture();
                    Check(SessionWindow.DecodeFrame(actualFrame).PixelWidth == System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width, "Viewer decoding preserves native resolution without 1600px cap");
                    using (var memory = new MemoryStream(actualFrame)) {
                        var decoder = BitmapDecoder.Create(memory, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        Check(decoder.Frames[0].PixelWidth == System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width && decoder.Frames[0].PixelHeight == System.Windows.Forms.Screen.PrimaryScreen.Bounds.Height, "Original quality retains native screen resolution");
                    }
                    using (var memory = new MemoryStream(DesktopCapture.Capture(VideoQuality.Smooth))) {
                        var decoder = BitmapDecoder.Create(memory, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        Check(decoder.Frames[0].PixelWidth <= 1600 && decoder.Frames[0].PixelHeight > 0, "Smooth quality still limits resolution");
                    }
                    using (var memory = new MemoryStream(DesktopCapture.Capture(VideoQuality.High))) {
                        var decoder = BitmapDecoder.Create(memory, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        Check(decoder.Frames[0].PixelWidth == Math.Min(2560, System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width), "High quality capture and JPEG decode");
                    }
                    var inputs = new ConcurrentQueue<byte[]>();
                    var profiles = new ConcurrentQueue<byte>();
                    var frameReceived = new ManualResetEventSlim();
                    using (var host = new HostService(new System.Security.Cryptography.X509Certificates.X509Certificate2(cert.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx, ""), ""), profile => { profiles.Enqueue(profile.Id); return actualFrame; }, () => new NativeInput(data => inputs.Enqueue(data)))) {
                        host.Start("MyLetters", true, 0);
                        int port = host.Port;
                        string id = LocalSettings.Fingerprint(cert);
                        store.Remember(new KnownDevice { Id = id, Name = "Test Workstation", Ip = "192.168.100.21", Port = port });
                        store.SaveDevicePassword(id, "MyLetters");
                        var remembered = new LocalSettings(root).Devices().Single();
                        Check(remembered.Id == id && remembered.Ip == "192.168.100.21", "Remembered device survives settings reload");
                        using (var responder = new DiscoveryResponder(id, "Test Workstation", port, 0)) {
                            var discovered = DeviceDiscovery.Discover(responder.Port, new[] { "127.0.0.1" }, 450);
                            var moved = discovered.Single(d => d.Id == remembered.Id);
                            Check(moved.Ip != remembered.Ip && moved.Port == port && moved.Name == remembered.Name, "UDP discovery locates remembered identity at changed IP");
                            using (var resolved = RemoteClient.Connect(moved.Ip, store.DevicePassword(remembered.Id), c => LocalSettings.Fingerprint(c) == remembered.Id, moved.Port)) {
                                Check(resolved.PeerId == remembered.Id, "Reconnection verifies remembered TLS identity at discovered address");
                            }
                            store.Remember(moved);
                            Check(store.Devices().Length == 1 && store.Devices()[0].Ip == moved.Ip, "Changed IP updates existing device rather than adding duplicate");
                            Check(store.DevicePassword(moved.Id) == "MyLetters", "Saved credential remains bound to identity after IP changes");
                        }
                        host.Start("MyLetters", true, 0); port = host.Port;
                        Check(DeviceDiscovery.ParseReply(Wire.Text("NEARDESK_DEVICE_1|badnonce|" + id + "|45832|VGVzdA=="), "expected", new IPEndPoint(IPAddress.Loopback, 45833)) == null, "Discovery ignores unrelated response nonce");
                        Reject(() => RemoteClient.Connect("127.0.0.1", "Wrong", c => true, port).Dispose(), "Incorrect password denied");
                        Reject(() => RemoteClient.Connect("127.0.0.1", "MyLetters", c => false, port).Dispose(), "Untrusted TLS identity denied");
                        using (var client = RemoteClient.Connect("127.0.0.1", "mYlEtTeRs", c => LocalSettings.Fingerprint(c) == LocalSettings.Fingerprint(cert), port)) {
                            Check(client.CanControl, "TLS authentication with mixed-case password");
                            client.Frame += bytes => { if (bytes.SequenceEqual(actualFrame)) frameReceived.Set(); };
                            client.Start(); Check(frameReceived.Wait(6000), "Actual JPEG frame transmitted through TLS");
                            Check(client.CanSetQuality && profiles.Contains(VideoQuality.Original.Id), "Original quality is default and negotiation succeeds");
                            client.SetQuality(VideoQuality.Smooth); Wait(() => profiles.Contains(VideoQuality.Smooth.Id), "Live smooth quality reaches host");
                            client.SetQuality(VideoQuality.High); Wait(() => profiles.Contains(VideoQuality.High.Id), "Live high quality reaches host");
                            int before = profiles.Count; client.SetQuality(VideoQuality.Original); Wait(() => profiles.Count > before && profiles.Last() == VideoQuality.Original.Id, "Live original quality restores native profile");
                            Reject(() => RemoteClient.Connect("127.0.0.1", "MyLetters", c => true, port).Dispose(), "Second concurrent session denied");
                            client.Send(NativeInput.Command(1, 12345, 32000, 0));
                            client.Send(NativeInput.Command(4, 0x41, 1, 0));
                            client.Send(NativeInput.Command(2, 0, 1, 0));
                            Wait(() => inputs.Count >= 3, "Mouse and keyboard commands delivered");
                            client.Release();
                            Wait(() => inputs.Any(d => d[0] == 4 && BitConverter.ToInt32(d,5) == 0) && inputs.Any(d => d[0] == 2 && BitConverter.ToInt32(d,5) == 0), "Release message clears held keys and buttons");
                            int count = inputs.Count;
                            client.Send(NativeInput.Command(4, 0x42, 1, 0));
                            Wait(() => inputs.Count > count, "Key press before disconnect delivered");
                        }
                        Wait(() => inputs.Any(d => d[0] == 4 && BitConverter.ToInt32(d,1) == 0x42 && BitConverter.ToInt32(d,5) == 0), "Disconnect automatically releases held key");
                        host.Start("MyLetters", false, 0); port = host.Port;
                        using (var client = RemoteClient.Connect("127.0.0.1", "MyLetters", c => true, port)) {
                            Check(!client.CanControl, "Read-only permission advertised");
                        }
                        // Send input even when the viewer is read-only: the host must enforce permission.
                        using (var tcp = new TcpClient("127.0.0.1", port))
                        using (var ssl = new SslStream(tcp.GetStream(), false, (s,c,ch,e) => true)) {
                            // The prior connection may still be completing cleanup.
                            Thread.Sleep(200);
                            ssl.AuthenticateAsClient("NearDesk", null, SslProtocols.Tls12, false);
                            Wire.Write(ssl, Wire.Auth, Wire.Text("MyLetters"));
                            Packet welcome = Wire.Read(ssl, 1024);
                            Check(welcome.Kind == Wire.Welcome && welcome.Data[0] == 0, "Read-only raw session established");
                            int count = inputs.Count;
                            Wire.Write(ssl, Wire.Input, NativeInput.Command(4, 0x43, 1, 0));
                            Check(Wire.Read(ssl, 12 * 1024 * 1024).Kind == Wire.Frame, "Read-only session still receives screen");
                            Thread.Sleep(200); Check(inputs.Count == count, "Host rejects input without keyboard permission");
                        }
                        host.Start("NewLetters", true, 0); port = host.Port;
                        Reject(() => RemoteClient.Connect("127.0.0.1", "MyLetters", c => true, port).Dispose(), "Old password rejected after password update");
                        using (var client = RemoteClient.Connect("127.0.0.1", "NEWLETTERS", c => true, port)) {
                            var ended = new ManualResetEventSlim(); client.Ended += m => ended.Set(); client.Start();
                            client.Send(NativeInput.Command(4, 0x44, 1, 0));
                            Wait(() => inputs.Any(d => d[0] == 4 && BitConverter.ToInt32(d,1) == 0x44 && BitConverter.ToInt32(d,5) == 1), "New password authenticated");
                            host.Stop(); Check(ended.Wait(6000), "Revocation closes live session");
                            Check(inputs.Any(d => d[0] == 4 && BitConverter.ToInt32(d,1) == 0x44 && BitConverter.ToInt32(d,5) == 0), "Revocation releases held key immediately");
                        }
                        Check(!host.Running, "Listener stopped after revocation");
                        Reject(() => { using (var tcp = new TcpClient("127.0.0.1", port)) { } }, "No connections after host shutdown");
                    }
                    PerformanceChecks.Run(cert, actualFrame, Check);
                }
                var commands = new ConcurrentQueue<byte[]>();
                using (var input = new NativeInput(d => commands.Enqueue(d))) {
                    Reject(() => input.Apply(new byte[2]), "Invalid input length rejected");
                    Reject(() => input.Apply(NativeInput.Command(1, -1, 0, 0)), "Invalid pointer coordinates rejected");
                }
                using (var memory = new MemoryStream(BitConverter.GetBytes(int.MaxValue))) Reject(() => Wire.Read(memory, 1024), "Packet size is bounded");
                Check(System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Input)) == (IntPtr.Size == 8 ? 40 : 28), "Native SendInput ABI layout");
            } finally {
                File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-results.txt"), results.ToArray());
                foreach (string file in Directory.GetFiles(root)) File.Delete(file);
                Directory.Delete(root);
            }
        }
    }
}
