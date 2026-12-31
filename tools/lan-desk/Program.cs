using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NearDesk
{
    internal static class AppRules
    {
        public static bool ValidIp(string value)
        {
            IPAddress ip;
            return Regex.IsMatch(value, @"^\d{1,3}(\.\d{1,3}){3}$") && IPAddress.TryParse(value, out ip) && Wire.LocalAddress(ip);
        }
        public static bool ValidPassword(string value) { return value != null && Regex.IsMatch(value, "\\A[A-Za-z]{1,32}\\z"); }
        public static bool PasswordEquals(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        public static string GeneratePassword()
        {
            var bytes = new byte[12];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return new string(bytes.Select(b => (char)('A' + b % 26)).ToArray());
        }
        public static string[] Addresses()
        {
            try {
                return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .OrderBy(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) ? 0 : 1)
                    .ThenBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 0 : 1)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && Wire.LocalAddress(a) && !IPAddress.IsLoopback(a))
                    .Select(a => a.ToString()).Distinct().ToArray();
            } catch { return new string[0]; }
        }
    }
    internal sealed class DeskApp
    {
        readonly Window window;
        readonly LocalSettings settings;
        readonly bool preview;
        readonly MiniToolbox.Updates.UpdateController updates;
        sealed class UpdateOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public UpdateOwner(IntPtr handle) { Handle = handle; }
        }
        HostService host;
        bool showingPassword, connecting, inputAllowed, closed;
        string password;
        readonly DispatcherTimer addressTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        T Get<T>(string name) where T : class { return window.FindName(name) as T; }
        public DeskApp(bool offline)
        {
            preview = offline;
            using (var stream = typeof(DeskApp).Assembly.GetManifestResourceStream("MainWindow.xaml")) window = (Window)XamlReader.Load(stream);
            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            if (File.Exists(iconPath)) window.Icon = BitmapFrame.Create(new Uri(iconPath));
            if (!offline)
            {
                try { updates = MiniToolbox.Updates.UpdateController.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update.json"), AppDomain.CurrentDomain.BaseDirectory, System.Diagnostics.Process.GetCurrentProcess().Id); }
                catch { Get<Button>("UpdatesNav").Content = "更新配置异常"; }
                On("UpdatesNav", delegate { if (updates != null) updates.Show(new UpdateOwner(new System.Windows.Interop.WindowInteropHelper(window).Handle)); else MessageBox.Show(window, "无法读取更新设置，远程桌面功能不受影响。请检查程序旁的 update.json。", "版本与更新"); });
                if (updates != null) window.Loaded += delegate { updates.Start(action => window.Dispatcher.BeginInvoke(action), text => { if (!closed) Get<Button>("UpdatesNav").Content = text; }); };
            }
            settings = new LocalSettings(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, offline ? "data-preview" : "data"));
            try { password = settings.Read("password.dat"); } catch (CryptographicException) { password = null; }
            if (!AppRules.ValidPassword(password)) password = AppRules.GeneratePassword();
            Get<TextBox>("LocalPassword").Text = password;
            UpdateAddresses();
            addressTimer.Tick += delegate { UpdateAddresses(); };
            addressTimer.Start();
            Get<ComboBox>("QualityChoice").ItemsSource = new[] { VideoQuality.Smooth, VideoQuality.High, VideoQuality.Original };
            byte qualityId;
            string qualitySetting = settings.Read("quality.dat");
            Get<ComboBox>("QualityChoice").SelectedItem = byte.TryParse(qualitySetting, out qualityId) && qualityId <= 2 ? VideoQuality.FromId(qualityId) : VideoQuality.Original;
            Get<ComboBox>("QualityChoice").SelectionChanged += delegate { SaveQuality((VideoQuality)Get<ComboBox>("QualityChoice").SelectedItem); };
            Get<ComboBox>("KnownDevices").SelectionChanged += delegate { FillDevicePassword(); };
            RefreshKnown();
            On("ForgetRemotePassword", delegate {
                var device = Get<ComboBox>("KnownDevices").SelectedItem as KnownDevice;
                if (device == null) return;
                try { settings.ForgetDevicePassword(device.Id); SetRemotePassword(""); Get<CheckBox>("RememberPassword").IsChecked = false; Notify("已删除这台设备保存的密码。"); }
                catch (Exception ex) { Notify("无法删除密码：" + ex.Message); }
            });
            On("Authorize", delegate { SetAccess(true); });
            On("Skip", delegate { SetAccess(false); });
            On("StopAccess", delegate { SetAccess(false); });
            On("SettingsNav", delegate { Get<Border>("Overlay").Visibility = Visibility.Visible; });
            On("HomeNav", delegate { Get<TextBox>("RemoteIp").Focus(); });
            On("SessionsNav", delegate { Notify("选择设备后点击“一键连接”；已勾选记住密码的设备无需再次输入。"); Get<ComboBox>("KnownDevices").Focus(); });
            On("CopyIp", delegate {
                try { if (AppRules.Addresses().Length == 0) { Notify("尚未找到局域网 IP，请检查网络。"); return; } Clipboard.SetText(Get<TextBlock>("LocalIp").Text); Notify("本机 IP 已复制；将鼠标移到 IP 上可查看所有网卡地址。"); }
                catch { Notify("剪贴板暂不可用，请手动复制本机 IP。"); }
            });
            On("SavePassword", SavePassword);
            On("CopyFingerprint", delegate {
                try { using (var cert = settings.Certificate()) { Clipboard.SetText(LocalSettings.Fingerprint(cert)); Notify("本机 SHA-256 设备指纹已复制，可提供给连接方核对。"); } }
                catch (Exception ex) { Notify("无法复制设备指纹：" + ex.Message); }
            });
            On("NewPassword", delegate { Get<TextBox>("LocalPassword").Text = AppRules.GeneratePassword(); SavePassword(); });
            On("ClearTrust", delegate {
                try { settings.ClearTrust(); RefreshKnown(); Notify("已清除设备和信任记录，下次连接将重新确认设备指纹。"); }
                catch (Exception ex) { Notify("无法清除信任记录：" + ex.Message); }
            });
            On("ToggleRemotePassword", delegate {
                showingPassword = !showingPassword;
                if (showingPassword) Get<TextBox>("VisiblePassword").Text = Get<PasswordBox>("RemotePassword").Password;
                else Get<PasswordBox>("RemotePassword").Password = Get<TextBox>("VisiblePassword").Text;
                Get<TextBox>("VisiblePassword").Visibility = showingPassword ? Visibility.Visible : Visibility.Collapsed;
                Get<PasswordBox>("RemotePassword").Visibility = showingPassword ? Visibility.Collapsed : Visibility.Visible;
                Get<Button>("ToggleRemotePassword").Content = showingPassword ? "隐藏" : "显示";
            });
            On("Connect", async delegate { await Connect(null); });
            On("Reconnect", async delegate { await Connect(Get<ComboBox>("KnownDevices").SelectedItem as KnownDevice); });
            On("RefreshDevices", async delegate {
                Get<Button>("RefreshDevices").IsEnabled = false;
                try {
                    Notify("正在查找已开启访问的局域网设备…");
                    var devices = await Task.Run(() => DeviceDiscovery.Discover(null));
                    var known = settings.Devices();
                    var selected = Get<ComboBox>("KnownDevices").SelectedItem as KnownDevice;
                    var found = devices.FirstOrDefault(d => selected != null && d.Id == selected.Id);
                    if (found != null) Get<TextBlock>("RecentDetail").Text = "发现当前地址 " + found.Ip + " · 点击再次连接";
                    Notify("发现 " + devices.Length + " 个地址，其中 " + devices.Select(d => d.Id).Distinct().Count(id => known.Any(k => k.Id == id)) + " 台为已记住的设备。选中设备后可自动定位并重连。");
                } catch (Exception ex) { Notify("查找设备失败：" + ex.Message); }
                finally { if (!closed) Get<Button>("RefreshDevices").IsEnabled = true; }
            });
            Get<CheckBox>("AllowScreen").Unchecked += delegate { Get<CheckBox>("AllowInput").IsChecked = false; };
            Get<CheckBox>("AllowInput").Checked += delegate { Get<CheckBox>("AllowScreen").IsChecked = true; };
            window.Closed += delegate { closed = true; addressTimer.Stop(); if (host != null) host.Dispose(); if (updates != null) updates.Stop(); };
        }
        void UpdateAddresses()
        {
            string[] addresses = AppRules.Addresses();
            Get<TextBlock>("LocalIp").Text = addresses.FirstOrDefault() ?? "无局域网 IPv4";
            Get<TextBlock>("LocalIp").ToolTip = addresses.Length == 0 ? "请先连接局域网。" : string.Join("\n", addresses);
        }
        void RefreshKnown()
        {
            var choice = Get<ComboBox>("KnownDevices"); var old = choice.SelectedItem as KnownDevice;
            var devices = settings.Devices(); choice.ItemsSource = devices;
            choice.SelectedItem = devices.FirstOrDefault(d => old != null && d.Id == old.Id) ?? devices.FirstOrDefault();
            Get<Button>("Reconnect").IsEnabled = devices.Length > 0 && !connecting;
        }
        void SetRemotePassword(string value)
        {
            Get<PasswordBox>("RemotePassword").Password = value;
            Get<TextBox>("VisiblePassword").Text = value;
        }
        void FillDevicePassword()
        {
            var device = Get<ComboBox>("KnownDevices").SelectedItem as KnownDevice;
            try {
                string saved = device == null ? null : settings.DevicePassword(device.Id);
                SetRemotePassword(saved ?? "");
                Get<CheckBox>("RememberPassword").IsChecked = saved != null;
                Get<Button>("ForgetRemotePassword").IsEnabled = saved != null;
                if (device != null) Get<TextBlock>("RecentDetail").Text = saved != null ? "密码已加密保存 · 点击一键连接" : "此设备未保存密码 · 请填写密码后连接";
            } catch (Exception ex) { SetRemotePassword(""); Get<CheckBox>("RememberPassword").IsChecked = false; Notify("读取已保存密码失败：" + ex.Message); }
        }
        void SaveQuality(VideoQuality quality)
        {
            try { settings.Write("quality.dat", quality.Id.ToString()); }
            catch (Exception ex) { Notify("无法保存画质选项：" + ex.Message); }
        }
        void On(string name, Action action) { Get<Button>(name).Click += delegate { action(); }; }
        void Notify(string message) { Get<TextBlock>("Toast").Text = message; }
        void SavePassword()
        {
            string value = Get<TextBox>("LocalPassword").Text;
            if (!AppRules.ValidPassword(value)) { Notify("密码须为 1–32 个英文字母，不含数字、空格或符号。"); return; }
            try {
                settings.Write("password.dat", value); password = value;
                if (host != null && host.Running) { host.Start(password, inputAllowed, Wire.Port); Notify("密码已保存，旧会话已断开。新连接使用此密码。"); }
                else Notify("自定义密码已加密保存。");
            } catch (Exception ex) { if (host != null) host.Stop(); Notify("保存或更新访问失败：" + ex.Message); UpdateAccess(false); }
        }
        void UpdateAccess(bool enabled)
        {
            Get<TextBlock>("AccessBadge").Text = enabled ? "●  等待连接" : "○  未开启";
            Get<TextBlock>("AccessSummary").Text = enabled ? (inputAllowed ? "已允许屏幕、键盘与鼠标" : "仅允许查看本机屏幕") : "本机访问已关闭";
        }
        void SetAccess(bool allow)
        {
            bool screen = allow && Get<CheckBox>("AllowScreen").IsChecked == true;
            inputAllowed = screen && Get<CheckBox>("AllowInput").IsChecked == true;
            try {
                if (!preview) {
                    if (screen) {
                        string value = Get<TextBox>("LocalPassword").Text;
                        if (!AppRules.ValidPassword(value)) { Notify("请先设置纯英文字母密码。"); return; }
                        settings.Write("password.dat", value); password = value;
                        if (host == null) {
                            host = new HostService(settings.Certificate(), () => new DesktopCapture.Session(), () => new NativeInput());
                            host.Status += message => window.Dispatcher.BeginInvoke(new Action(() => {
                                if (closed) return;
                                Notify(message);
                                if (host.Running) Get<TextBlock>("AccessBadge").Text = message.Contains("正在") ? "●  会话进行中" : "●  等待连接";
                            }));
                        }
                        host.Start(password, inputAllowed, Wire.Port);
                    } else if (host != null) host.Stop();
                }
                UpdateAccess(screen); Get<Border>("Overlay").Visibility = Visibility.Collapsed;
                Notify(screen ? "●  等待连接 · TCP " + Wire.Port + (preview || host.Discoverable ? " · 设备发现已开启" : " · UDP 发现端口被占用，仍可通过 IP 连接") : "本机访问已关闭，可继续连接其他电脑。");
            } catch (Exception ex) {
                if (host != null) host.Stop(); UpdateAccess(false);
                Notify("开启访问失败：" + ex.Message);
                MessageBox.Show(window, "无法开启本机访问：\n" + ex.Message + "\n请检查端口 45832 是否被占用，以及程序目录是否可写。", "近桌", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        bool Trust(string ip, string expectedId, System.Security.Cryptography.X509Certificates.X509Certificate cert)
        {
            string fingerprint = LocalSettings.Fingerprint(cert), pin = settings.Pin(ip);
            if (expectedId != null) {
                if (fingerprint == expectedId) return true;
                throw new IOException("此地址不是已记住的设备，已停止连接。请检查对方是否重装或丢失了身份数据。");
            }
            if (settings.Devices().Any(d => d.Id == fingerprint)) return true;
            if (pin != null) {
                if (pin == fingerprint) return true;
                throw new IOException("对方的设备指纹已改变。请核实设备后，在访问设置中清除信任记录。");
            }
            return window.Dispatcher.Invoke(new Func<bool>(() => {
                if (closed) return false;
                string display = string.Join(" ", Enumerable.Range(0, fingerprint.Length / 8).Select(i => fingerprint.Substring(i * 8, 8)));
                var answer = MessageBox.Show(window, "首次连接 " + ip + "。请与对方核对设备指纹，确认后会记住此设备。\n\nSHA-256：\n" + display + "\n\n是否信任这台设备？", "确认远程设备", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes) return false;
                settings.Trust(ip, fingerprint); return true;
            }));
        }
        async Task Connect(KnownDevice remembered)
        {
            if (connecting || closed || preview) return;
            string ip = Get<TextBox>("RemoteIp").Text.Trim();
            string pass = showingPassword ? Get<TextBox>("VisiblePassword").Text : Get<PasswordBox>("RemotePassword").Password;
            bool rememberPassword = Get<CheckBox>("RememberPassword").IsChecked == true;
            if (remembered == null && !AppRules.ValidIp(ip)) { Get<TextBlock>("ConnectionHint").Text = "请输入局域网 IPv4，例如 192.168.1.108"; return; }
            if (!AppRules.ValidPassword(pass)) { Get<TextBlock>("ConnectionHint").Text = "密码须为 1–32 个英文字母"; return; }
            connecting = true; Get<Button>("Connect").IsEnabled = false; Get<Button>("Reconnect").IsEnabled = false;
            Get<ComboBox>("KnownDevices").IsEnabled = false; Get<CheckBox>("RememberPassword").IsEnabled = false;
            Get<TextBlock>("ConnectionHint").Text = "正在建立加密连接…";
            try {
                int port = Wire.Port;
                if (remembered != null) {
                    Get<TextBlock>("ConnectionHint").Text = "正在查找“" + remembered.Name + "”的当前地址…";
                    var candidates = await Task.Run(() => DeviceDiscovery.Find(remembered));
                    var found = candidates.FirstOrDefault(d => d.Id == remembered.Id);
                    ip = found == null ? remembered.Ip : found.Ip; port = found == null ? remembered.Port : found.Port;
                    Get<TextBox>("RemoteIp").Text = ip;
                }
                if (closed) return;
                if (AppRules.Addresses().Contains(ip) || IPAddress.IsLoopback(IPAddress.Parse(ip))) { Get<TextBlock>("ConnectionHint").Text = "请连接另一台电脑，不能控制本机自身。"; return; }
                var client = await Task.Run(() => RemoteClient.Connect(ip, pass, cert => Trust(ip, remembered == null ? null : remembered.Id, cert), port));
                if (closed) { client.Dispose(); return; }
                try {
                    settings.Remember(new KnownDevice { Id = client.PeerId, Name = client.PeerName, Ip = ip, Port = port });
                    if (rememberPassword) settings.SaveDevicePassword(client.PeerId, pass); else settings.ForgetDevicePassword(client.PeerId);
                    RefreshKnown();
                    Get<ComboBox>("KnownDevices").SelectedItem = Get<ComboBox>("KnownDevices").Items.Cast<KnownDevice>().FirstOrDefault(d => d.Id == client.PeerId);
                }
                catch (Exception ex) { Notify("已连接，但无法记住设备：" + ex.Message); }
                Get<TextBlock>("RecentDetail").Text = "已核对设备身份 · " + ip + "  ·  " + DateTime.Now.ToString("HH:mm");
                Get<TextBlock>("ConnectionHint").Text = "已连接 · TLS 1.2 加密";
                try { new SessionWindow(ip, client, (VideoQuality)Get<ComboBox>("QualityChoice").SelectedItem, quality => { Get<ComboBox>("QualityChoice").SelectedItem = quality; SaveQuality(quality); }) { Owner = window }.ShowDialog(); } finally { client.Dispose(); }
                Notify("会话已结束，鼠标已释放。");
            } catch (Exception ex) { if (!closed) Get<TextBlock>("ConnectionHint").Text = "连接失败：" + ex.GetBaseException().Message; }
            finally { connecting = false; if (!closed) { Get<Button>("Connect").IsEnabled = true; Get<Button>("Reconnect").IsEnabled = Get<ComboBox>("KnownDevices").SelectedItem != null; Get<ComboBox>("KnownDevices").IsEnabled = true; Get<CheckBox>("RememberPassword").IsEnabled = true; } }
        }
        public void Show() { window.Show(); }
        public void Snapshot(string path)
        {
            window.Show(); SetAccess(true); window.UpdateLayout();
            var root = Get<Grid>("Root");
            root.Background = window.Background;
            var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(path)) encoder.Save(stream); window.Close();
        }
        public void Smoke()
        {
            window.Show(); window.UpdateLayout(); SetAccess(true);
            if (Get<TextBlock>("AccessBadge").Text != "●  等待连接") throw new Exception("Authorization failed");
            SetAccess(false);
            if (Get<TextBlock>("AccessSummary").Text != "本机访问已关闭") throw new Exception("Revoke failed");
            Get<TextBox>("LocalPassword").Text = "CustomLetters"; SavePassword();
            if (settings.Read("password.dat") != "CustomLetters") throw new Exception("Custom password persistence failed");
            Get<TextBox>("LocalPassword").Text = "abc1"; SavePassword();
            if (settings.Read("password.dat") != "CustomLetters") throw new Exception("Invalid password was saved");
            Get<ComboBox>("QualityChoice").SelectedItem = VideoQuality.High;
            if (settings.Read("quality.dat") != "1") throw new Exception("Quality preference was not saved");
            Get<ComboBox>("QualityChoice").SelectedItem = VideoQuality.Original;
            string firstId = new string('D', 64), secondId = new string('E', 64);
            settings.Remember(new KnownDevice { Id = firstId, Name = "Saved password UI fixture", Ip = "192.168.254.253", Port = Wire.Port });
            settings.SaveDevicePassword(firstId, "FirstLetters"); RefreshKnown();
            Get<ComboBox>("KnownDevices").SelectedItem = Get<ComboBox>("KnownDevices").Items.Cast<KnownDevice>().First(d => d.Id == firstId);
            if (Get<PasswordBox>("RemotePassword").Password != "FirstLetters" || Get<CheckBox>("RememberPassword").IsChecked != true) throw new Exception("Selecting device did not load saved credential");
            settings.Remember(new KnownDevice { Id = secondId, Name = "Another UI fixture", Ip = "192.168.254.252", Port = Wire.Port });
            settings.SaveDevicePassword(secondId, "SecondLetters"); RefreshKnown();
            Get<ComboBox>("KnownDevices").SelectedItem = Get<ComboBox>("KnownDevices").Items.Cast<KnownDevice>().First(d => d.Id == secondId);
            if (Get<PasswordBox>("RemotePassword").Password != "SecondLetters") throw new Exception("Switching devices reused wrong credential");
            Get<Button>("ForgetRemotePassword").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (settings.DevicePassword(secondId) != null || Get<PasswordBox>("RemotePassword").Password != "" || Get<CheckBox>("RememberPassword").IsChecked != false) throw new Exception("Forget password UI failed");
            settings.ClearTrust(); RefreshKnown();
            window.Close();
        }
        [STAThread] public static int Main(string[] args)
        {
            try {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
#if TEST_BUILD
                if (args.Length > 0 && args[0] == "--test") { IntegrationTests.Run(); return 0; }
                if (args.Length > 0 && args[0] == "--native-test") { NativeTests.Run(); return 0; }
#endif
                if (args.Length > 0 && args[0] == "--smoke") { new DeskApp(true).Smoke(); return 0; }
                if (args.Length > 1 && args[0] == "--preview") { new DeskApp(true).Snapshot(args[1]); return 0; }
                bool created;
                using (var mutex = new Mutex(true, "Local\\NearDesk.Windows.1", out created)) {
                    if (!created) { MessageBox.Show("近桌已经在运行，请切换到现有窗口。", "近桌"); return 0; }
                    var desk = new DeskApp(false); desk.Show(); app.MainWindow = desk.window; app.ShutdownMode = ShutdownMode.OnMainWindowClose; app.Run();
                }
                return 0;
            } catch (Exception ex) {
                try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "error.log"), ex.ToString()); } catch { }
                if (args.Length == 0) MessageBox.Show("近桌启动失败：" + ex.Message, "近桌", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
