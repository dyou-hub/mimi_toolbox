using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace NearDesk
{
    internal static class DesktopCapture
    {
        public static byte[] Capture()
        {
            return Capture(VideoQuality.Original);
        }
        public static byte[] Capture(VideoQuality profile)
        {
            using (var source = new Session()) return source.Capture(profile);
        }
        internal sealed class Session : IFrameSource
        {
            static readonly ImageCodecInfo codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            readonly MemoryStream encoded = new MemoryStream(512 * 1024);
            readonly EncoderParameters parameters = new EncoderParameters(1);
            Bitmap original, scaled;
            Graphics graphics, scaling;
            int jpegQuality = -1;
            public byte[] Capture(VideoQuality profile)
            {
                Rectangle bounds = Forms.Screen.PrimaryScreen.Bounds;
                if (original == null || original.Width != bounds.Width || original.Height != bounds.Height) {
                    if (graphics != null) graphics.Dispose(); if (original != null) original.Dispose();
                    original = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb); graphics = Graphics.FromImage(original);
                }
                    graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                    var cursor = new Native.CursorInfo { Size = Marshal.SizeOf(typeof(Native.CursorInfo)) };
                    if (Native.GetCursorInfo(ref cursor) && cursor.Flags == 1) {
                        IntPtr dc = graphics.GetHdc();
                        try { Native.DrawIconEx(dc, cursor.Position.X - bounds.X, cursor.Position.Y - bounds.Y, cursor.Cursor, 0, 0, 0, IntPtr.Zero, 3); }
                        finally { graphics.ReleaseHdc(dc); }
                    }
                double ratio = profile.MaxWidth == 0 ? 1.0 : Math.Min(1.0, (double)profile.MaxWidth / bounds.Width);
                Bitmap output = original;
                if (ratio < 1.0) {
                    var size = new Size(Math.Max(1, (int)(bounds.Width * ratio)), Math.Max(1, (int)(bounds.Height * ratio)));
                    if (scaled == null || scaled.Size != size) {
                        if (scaling != null) scaling.Dispose(); if (scaled != null) scaled.Dispose();
                        scaled = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb); scaling = Graphics.FromImage(scaled);
                        scaling.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        scaling.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                    }
                    scaling.DrawImage(original, new Rectangle(Point.Empty, size)); output = scaled;
                }
                if (jpegQuality != profile.JpegQuality) {
                    if (parameters.Param[0] != null) parameters.Param[0].Dispose();
                    parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)profile.JpegQuality); jpegQuality = profile.JpegQuality;
                }
                encoded.SetLength(0); output.Save(encoded, codec, parameters); return encoded.ToArray();
            }
            public void Dispose()
            {
                if (graphics != null) graphics.Dispose(); if (scaling != null) scaling.Dispose();
                if (original != null) original.Dispose(); if (scaled != null) scaled.Dispose();
                parameters.Dispose(); encoded.Dispose();
            }
        }
    }
    internal sealed class NativeInput : IDisposable
    {
        readonly object gate = new object();
        readonly HashSet<int> keys = new HashSet<int>();
        readonly HashSet<int> buttons = new HashSet<int>();
        readonly Action<byte[]> testSink;
        bool disposed;
        public NativeInput() { }
        internal NativeInput(Action<byte[]> sink) { testSink = sink; }
        public static byte[] Command(byte kind, int a, int b, int c)
        {
            byte[] data = new byte[13]; data[0] = kind;
            Buffer.BlockCopy(BitConverter.GetBytes(a), 0, data, 1, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(b), 0, data, 5, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(c), 0, data, 9, 4); return data;
        }
        public void Apply(byte[] data)
        {
            if (data.Length != 13) throw new IOException("无效的键鼠消息。");
            int a = BitConverter.ToInt32(data, 1), b = BitConverter.ToInt32(data, 5), c = BitConverter.ToInt32(data, 9);
            lock (gate) {
                if (disposed) return;
                if (data[0] == 1) {
                    if (a < 0 || a > 65535 || b < 0 || b > 65535) throw new IOException("无效鼠标坐标。");
                    if (testSink != null) { testSink(data); return; }
                    Rectangle screen = Forms.Screen.PrimaryScreen.Bounds, all = Forms.SystemInformation.VirtualScreen;
                    int x = screen.Left + (int)((long)a * (screen.Width - 1) / 65535);
                    int y = screen.Top + (int)((long)b * (screen.Height - 1) / 65535);
                    SendMouse((int)((long)(x - all.Left) * 65535 / Math.Max(1, all.Width - 1)), (int)((long)(y - all.Top) * 65535 / Math.Max(1, all.Height - 1)), 0, 0x8000 | 0x4000 | 0x0001);
                } else if (data[0] == 2) {
                    if (a < 0 || a > 2 || (b != 0 && b != 1)) throw new IOException("无效鼠标按键。");
                    if (b == 1) buttons.Add(a); else buttons.Remove(a);
                    if (testSink != null) testSink(data); else SendButton(a, b == 1);
                } else if (data[0] == 3) {
                    if (a < -12000 || a > 12000) throw new IOException("无效滚轮值。");
                    if (testSink != null) testSink(data); else SendMouse(0, 0, unchecked((uint)a), 0x0800);
                } else if (data[0] == 4) {
                    if (a < 1 || a > 255 || (b != 0 && b != 1) || (c != 0 && c != 1)) throw new IOException("无效键盘按键。");
                    int encoded = a | (c << 16);
                    if (b == 1) keys.Add(encoded); else keys.Remove(encoded);
                    if (testSink != null) testSink(data); else SendKey(a, b == 1, c == 1);
                } else throw new IOException("未知输入消息。");
            }
        }
        static void Submit(Native.Input input)
        {
            if (Native.SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Native.Input))) != 1)
                throw new IOException("Windows 拒绝了键鼠输入，请检查是否正在操作管理员窗口或安全桌面。");
        }
        static void SendKey(int vk, bool down, bool extended)
        {
            var input = new Native.Input { Type = 1 };
            input.Data.Keyboard.VirtualKey = (ushort)vk;
            input.Data.Keyboard.Flags = (down ? 0u : 2u) | (extended ? 1u : 0u);
            Submit(input);
        }
        static void SendMouse(int x, int y, uint data, uint flags)
        {
            var input = new Native.Input { Type = 0 };
            input.Data.Mouse.X = x; input.Data.Mouse.Y = y; input.Data.Mouse.Data = data; input.Data.Mouse.Flags = flags; Submit(input);
        }
        static void SendButton(int button, bool down) { SendMouse(0, 0, 0, button == 0 ? (down ? 2u : 4u) : button == 1 ? (down ? 8u : 16u) : (down ? 32u : 64u)); }
        public void ReleaseAll()
        {
            lock (gate) {
                foreach (int key in keys) {
                    try { if (testSink != null) testSink(Command(4, key & 65535, 0, key >> 16)); else SendKey(key & 65535, false, (key >> 16) != 0); } catch (IOException) { }
                }
                foreach (int button in buttons) {
                    try { if (testSink != null) testSink(Command(2, button, 0, 0)); else SendButton(button, false); } catch (IOException) { }
                }
                keys.Clear(); buttons.Clear();
            }
        }
        public void Dispose() { lock (gate) { disposed = true; ReleaseAll(); } }
    }
    internal sealed class KeyboardCapture : IDisposable
    {
        readonly Native.Hook callback;
        readonly Action<byte[]> send;
        readonly Action release;
        readonly IntPtr owner;
        IntPtr hook;
        public KeyboardCapture(System.Windows.Window window, Action<byte[]> sender, Action releaseMouse)
        {
            owner = new WindowInteropHelper(window).Handle; send = sender; release = releaseMouse; callback = Handle;
            hook = Native.SetWindowsHookEx(13, callback, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) throw new IOException("无法捕获键盘。");
        }
        IntPtr Handle(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && Native.GetForegroundWindow() == owner) {
                var key = (Native.KeyboardHookData)Marshal.PtrToStructure(data, typeof(Native.KeyboardHookData));
                // Never feed injected events back into a remote connection.
                if ((key.Flags & 0x10) == 0) {
                    bool down = message.ToInt32() == 0x100 || message.ToInt32() == 0x104;
                    bool up = message.ToInt32() == 0x101 || message.ToInt32() == 0x105;
                    if (down || up) {
                        if (key.VirtualKey == 0xA3) { if (down) release(); return new IntPtr(1); }
                        send(NativeInput.Command(4, (int)key.VirtualKey, down ? 1 : 0, (key.Flags & 1) != 0 ? 1 : 0));
                        return new IntPtr(1);
                    }
                }
            }
            return Native.CallNextHookEx(hook, code, message, data);
        }
        public void Dispose() { if (hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } }
    }
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] internal struct CursorInfo { public int Size, Flags; public IntPtr Cursor; public Point Position; }
        [StructLayout(LayoutKind.Sequential)] internal struct MouseInput { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] internal struct KeyboardInput { public ushort VirtualKey, Scan; public uint Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)] internal struct InputUnion { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyboardInput Keyboard; }
        [StructLayout(LayoutKind.Sequential)] internal struct Input { public uint Type; public InputUnion Data; }
        [StructLayout(LayoutKind.Sequential)] internal struct KeyboardHookData { public uint VirtualKey, Scan, Flags, Time; public UIntPtr Extra; }
        internal delegate IntPtr Hook(int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)] internal static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll")] internal static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] internal static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int width, int height, uint step, IntPtr brush, uint flags);
        [DllImport("user32.dll")] internal static extern bool ClipCursor(ref Rect rect);
        [DllImport("user32.dll")] internal static extern bool ClipCursor(IntPtr rect);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr SetWindowsHookEx(int id, Hook callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string name);
    }
}
