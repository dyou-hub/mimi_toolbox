using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace NearDesk
{
    internal static class NativeTests
    {
        public static void Run()
        {
            var results = new List<string>();
            Exception failure = null;
            var textbox = new TextBox { FontSize = 24, Margin = new Thickness(20), Height = 50 };
            var button = new Button { Content = "Native input test fixture", Height = 80, Margin = new Thickness(20) };
            var panel = new StackPanel(); panel.Children.Add(textbox); panel.Children.Add(button);
            var fixture = new Window { Title = "NearDesk · automated input check", Width = 700, Height = 400, WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = panel };
            int clicks = 0; button.Click += delegate { clicks++; };
            var native = new NativeInput();
            HostService host = null; SessionWindow session = null;
            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data-native-tests-" + Guid.NewGuid().ToString("N"));
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            int step = 0, frameWaits = 0, focusWaits = 0;
            Action<string, bool> check = (name, condition) => { if (!condition) throw new Exception(name); results.Add("PASS: " + name); };
            Action<Window> foreground = w => { if (Native.GetForegroundWindow() != new WindowInteropHelper(w).Handle) throw new Exception("Test fixture is not foreground; input check cancelled."); };
            Action<Point> move = p => {
                var screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                native.Apply(NativeInput.Command(1, (int)Math.Round((p.X - screen.X) * 65535 / (screen.Width - 1)), (int)Math.Round((p.Y - screen.Y) * 65535 / (screen.Height - 1)), 0));
            };
            Action finish = () => {
                timer.Stop(); Native.ClipCursor(IntPtr.Zero); native.Dispose();
                if (session != null) session.Close(); if (host != null) host.Dispose(); fixture.Close();
                if (Directory.Exists(directory)) { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
                File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "native-results.txt"), results.ToArray());
                Application.Current.Shutdown();
            };
            timer.Tick += delegate {
                try {
                    if (step == 0) { fixture.Activate(); textbox.Focus(); }
                    else if (step == 1) {
                        if (Native.GetForegroundWindow() != new WindowInteropHelper(fixture).Handle && focusWaits++ < 120) return;
                        foreground(fixture); check("No local modifier held before native input check", Keyboard.Modifiers == ModifierKeys.None);
                        native.Apply(NativeInput.Command(4, 0x41, 1, 0)); native.Apply(NativeInput.Command(4, 0x41, 0, 0));
                    } else if (step == 2) {
                        check("SendInput types into real WPF text field", textbox.Text == "a"); foreground(fixture);
                        native.Apply(NativeInput.Command(4, 0xA0, 1, 0)); native.Apply(NativeInput.Command(4, 0x42, 1, 0)); native.Apply(NativeInput.Command(4, 0x42, 0, 0)); native.ReleaseAll();
                    } else if (step == 3) {
                        check("Keyboard modifier and release produce uppercase character", textbox.Text == "aB"); foreground(fixture);
                        move(button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2)));
                        native.Apply(NativeInput.Command(2, 0, 1, 0)); native.Apply(NativeInput.Command(2, 0, 0, 0));
                    } else if (step == 4) {
                        check("Absolute mouse mapping clicks real WPF button", clicks == 1);
                        var settings = new LocalSettings(directory); byte[] frame = DesktopCapture.Capture();
                        host = new HostService(settings.Certificate(), () => frame, () => new NativeInput(data => { })); host.Start("NativeLetters", true, 0);
                        var client = RemoteClient.Connect("127.0.0.1", "nativeletters", cert => true, host.Port);
                        session = new SessionWindow("127.0.0.1", client); session.Show(); session.Activate();
                    } else if (step == 5) {
                        var dock = (DockPanel)session.Content; var desktop = (Border)dock.Children[1]; var image = (Image)desktop.Child;
                        if (image.Source == null && frameWaits++ < 20) return;
                        check("Session window renders transmitted JPEG", image.Source != null); foreground(session);
                        move(desktop.PointToScreen(new Point(desktop.ActualWidth / 2, desktop.ActualHeight / 2)));
                        native.Apply(NativeInput.Command(2, 0, 1, 0)); native.Apply(NativeInput.Command(2, 0, 0, 0));
                    } else if (step == 6) {
                        check("Session mouse capture activated by click", Mouse.Captured != null); foreground(session);
                        native.Apply(NativeInput.Command(4, 0xA3, 1, 1)); native.Apply(NativeInput.Command(4, 0xA3, 0, 1));
                    } else if (step == 7) {
                        check("Right Ctrl releases session mouse capture", Mouse.Captured == null);
                        foreground(session); var desktop = (Border)((DockPanel)session.Content).Children[1];
                        move(desktop.PointToScreen(new Point(desktop.ActualWidth / 2, desktop.ActualHeight / 2)));
                        native.Apply(NativeInput.Command(2, 0, 1, 0)); native.Apply(NativeInput.Command(2, 0, 0, 0));
                    } else if (step == 8) {
                        check("Control can resume after release", Mouse.Captured != null); fixture.Activate();
                    } else if (step == 9) {
                        check("Switching away automatically releases capture", Mouse.Captured == null); finish(); return;
                    }
                    step++;
                } catch (Exception ex) { failure = ex; finish(); }
            };
            fixture.Show(); fixture.Activate(); timer.Start(); Application.Current.Run();
            if (failure != null) throw new Exception("Native input check failed at step " + step, failure);
        }
    }
}
