using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NearDesk
{
    internal sealed class SessionWindow : Window
    {
        readonly RemoteClient client;
        readonly Border desktop;
        readonly Image image;
        readonly TextBlock state;
        readonly Stopwatch moveClock = Stopwatch.StartNew();
        KeyboardCapture keyboard;
        BitmapSource latest;
        int renderPending;
        bool captured, closed;
        public SessionWindow(string ip, RemoteClient connection, VideoQuality initialQuality = null, Action<VideoQuality> saveQuality = null)
        {
            client = connection;
            Title = "近桌 · " + ip + (client.CanControl ? " · 远程控制" : " · 仅查看"); Width = 1180; Height = 800; MinWidth = 850; MinHeight = 580;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brush("#182B27"); FontFamily = new FontFamily("Microsoft YaHei UI");
            var root = new DockPanel(); Content = root;
            var bar = new DockPanel { Background = Brushes.White, LastChildFill = true, Height = 64 }; DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
            var end = new Button { Content = "断开连接", Margin = new Thickness(12), Padding = new Thickness(16,6,16,6) }; DockPanel.SetDock(end, Dock.Right); bar.Children.Add(end); end.Click += delegate { Close(); };
            var maximize = new Button { Content = "最大化 / 还原", Margin = new Thickness(4,12,4,12), Padding = new Thickness(12,6,12,6) }; DockPanel.SetDock(maximize, Dock.Right); bar.Children.Add(maximize);
            maximize.Click += delegate { Release(); WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
            var quality = new ComboBox { Width = 225, Margin = new Thickness(8,17,4,17), ItemsSource = new[] { VideoQuality.Smooth, VideoQuality.High, VideoQuality.Original }, SelectedItem = initialQuality ?? VideoQuality.Original, IsEnabled = client.CanSetQuality };
            DockPanel.SetDock(quality, Dock.Right); bar.Children.Add(quality);
            quality.SelectionChanged += delegate { Release(); var selected = (VideoQuality)quality.SelectedItem; client.SetQuality(selected); if (saveQuality != null) saveQuality(selected); };
            client.SetQuality((VideoQuality)quality.SelectedItem);
            state = new TextBlock { Text = "正在接收屏幕…", Foreground = Brush("#247D61"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18,0,0,0) }; bar.Children.Add(state);
            desktop = new Border { Focusable = true, Background = Brush("#13241E"), Margin = new Thickness(12), ClipToBounds = true }; root.Children.Add(desktop);
            image = new Image { Stretch = Stretch.Uniform, IsHitTestVisible = false }; desktop.Child = image;
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            desktop.MouseDown += MouseDownOnDesktop;
            desktop.MouseUp += delegate(object s, MouseButtonEventArgs e) { if (captured) { SendPosition(e.GetPosition(desktop)); Button(e.ChangedButton, false); e.Handled = true; } };
            desktop.MouseMove += delegate(object s, MouseEventArgs e) { if (captured && moveClock.ElapsedMilliseconds >= 20) { SendPosition(e.GetPosition(desktop)); moveClock.Restart(); } };
            desktop.MouseWheel += delegate(object s, MouseWheelEventArgs e) { if (captured) { client.Send(NativeInput.Command(3, e.Delta, 0, 0)); e.Handled = true; } };
            desktop.LostMouseCapture += delegate { if (captured) Release(); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.RightCtrl) { Release(); e.Handled = true; } };
            Deactivated += delegate { Release(); }; SizeChanged += delegate { if (captured) Release(); }; LocationChanged += delegate { if (captured) Release(); };
            Closing += delegate { closed = true; Release(); client.Dispose(); };
            client.Frame += Frame;
            client.Ended += message => Dispatcher.BeginInvoke(new Action(() => {
                if (closed) return; Release(); state.Text = "连接已断开：" + message; desktop.IsEnabled = false;
            }));
            Loaded += delegate { client.Start(); };
        }
        void Frame(byte[] jpeg)
        {
            if (closed) return;
            var frame = DecodeFrame(jpeg);
            Interlocked.Exchange(ref latest, frame);
            if (Interlocked.Exchange(ref renderPending, 1) == 0) Dispatcher.BeginInvoke(new Action(() => {
                try { if (!closed) { image.Source = Interlocked.Exchange(ref latest, null); if (!captured) UpdateState(); } }
                finally { Interlocked.Exchange(ref renderPending, 0); }
            }));
        }
        internal static BitmapSource DecodeFrame(byte[] jpeg)
        {
            var frame = new BitmapImage();
            using (var stream = new MemoryStream(jpeg)) { frame.BeginInit(); frame.CacheOption = BitmapCacheOption.OnLoad; frame.StreamSource = stream; frame.EndInit(); frame.Freeze(); }
            return frame;
        }
        Rect ImageArea()
        {
            var source = image.Source as BitmapSource;
            if (source == null) return Rect.Empty;
            double scale = Math.Min(desktop.ActualWidth / source.PixelWidth, desktop.ActualHeight / source.PixelHeight);
            double width = source.PixelWidth * scale, height = source.PixelHeight * scale;
            return new Rect((desktop.ActualWidth - width) / 2, (desktop.ActualHeight - height) / 2, width, height);
        }
        void MouseDownOnDesktop(object sender, MouseButtonEventArgs e)
        {
            if (!client.CanControl || image.Source == null || !ImageArea().Contains(e.GetPosition(desktop))) return;
            if (!captured) {
                try {
                    desktop.Focus(); captured = Mouse.Capture(desktop, CaptureMode.Element);
                    if (!captured) return;
                    keyboard = new KeyboardCapture(this, client.Send, () => Dispatcher.BeginInvoke(new Action(Release)));
                    Rect area = ImageArea(); Point a = desktop.PointToScreen(area.TopLeft), b = desktop.PointToScreen(area.BottomRight);
                    var clip = new Native.Rect { Left = (int)a.X, Top = (int)a.Y, Right = (int)b.X, Bottom = (int)b.Y };
                    if (!Native.ClipCursor(ref clip)) throw new IOException("无法锁定鼠标。");
                    desktop.Cursor = Cursors.None; UpdateState(); e.Handled = true; return;
                } catch (Exception ex) { Release(); state.Text = "无法进入控制：" + ex.Message; return; }
            }
            SendPosition(e.GetPosition(desktop)); Button(e.ChangedButton, true); e.Handled = true;
        }
        void SendPosition(Point position)
        {
            Rect area = ImageArea(); if (area.IsEmpty || area.Width <= 0 || area.Height <= 0) return;
            int x = (int)Math.Round(Math.Max(0, Math.Min(1, (position.X - area.X) / area.Width)) * 65535);
            int y = (int)Math.Round(Math.Max(0, Math.Min(1, (position.Y - area.Y) / area.Height)) * 65535);
            client.Send(NativeInput.Command(1, x, y, 0));
        }
        void Button(MouseButton button, bool down)
        {
            int code = button == MouseButton.Left ? 0 : button == MouseButton.Right ? 1 : button == MouseButton.Middle ? 2 : -1;
            if (code >= 0) client.Send(NativeInput.Command(2, code, down ? 1 : 0, 0));
        }
        void UpdateState() { state.Text = !client.CanControl ? "●  仅查看 · 对方未授权键鼠控制" : captured ? "●  正在控制 · 按右 Ctrl 释放鼠标" : "鼠标已释放 · 点击画面进入控制 · 右 Ctrl 释放"; }
        void Release()
        {
            bool wasCaptured = captured; captured = false;
            if (keyboard != null) { keyboard.Dispose(); keyboard = null; }
            if (wasCaptured) Native.ClipCursor(IntPtr.Zero);
            if (Mouse.Captured == desktop) Mouse.Capture(null);
            desktop.Cursor = Cursors.Arrow; client.Release(); UpdateState();
        }
        static SolidColorBrush Brush(string color) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); }
    }
}
