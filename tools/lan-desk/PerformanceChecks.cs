using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading;

namespace NearDesk
{
    internal static class PerformanceChecks
    {
        sealed class CountWrites : MemoryStream
        {
            public int Writes;
            public override void Write(byte[] buffer, int offset, int count) { Writes++; base.Write(buffer, offset, count); }
        }
        public static void Run(X509Certificate2 certificate, byte[] jpeg, Action<bool, string> check)
        {
            using (var wire = new CountWrites()) {
                Wire.Write(wire, Wire.Input, NativeInput.Command(4, 0x41, 1, 0));
                check(wire.Writes == 1, "Small control command uses a single stream write");
                wire.Position = 0; check(Wire.Read(wire, 1024).Kind == Wire.Input, "Batched control packet retains wire compatibility");
            }
            var output = new ControlOutbox();
            for (int i = 0; i < 10000; i++) checkPut(output.Put(new Packet(Wire.Input, NativeInput.Command(1, i, 0, 0))));
            checkPut(output.Put(new Packet(Wire.Input, NativeInput.Command(2, 0, 1, 0))));
            Packet next;
            check(output.Take(out next, 0) && next.Data[0] == 1 && BitConverter.ToInt32(next.Data, 1) == 9999, "Ten thousand mouse motions coalesce to the latest position");
            check(output.Take(out next, 0) && next.Data[0] == 2, "Mouse position remains ordered before button press");
            check(!output.Take(out next, 0), "No stale mouse-motion backlog remains");
            output.Put(new Packet(Wire.Input, NativeInput.Command(1, 500, 500, 0))); output.Put(new Packet(Wire.Release, new byte[0]));
            check(output.Take(out next, 0) && next.Kind == Wire.Release && !output.Take(out next, 0), "Release discards pending mouse motion"); output.Close();

            int generated = 0;
            using (var pump = new LatestFramePump(() => new DelegateFrameSource(q => BitConverter.GetBytes(Interlocked.Increment(ref generated))), () => VideoQuality.Smooth)) {
                CapturedFrame first = null; check(SpinWait.SpinUntil(() => (first = pump.Take(10)) != null, 2000), "Capture pump produces first frame");
                int firstId = BitConverter.ToInt32(first.Data, 0);
                check(SpinWait.SpinUntil(() => Volatile.Read(ref generated) >= firstId + 5, 2500), "Capture keeps running while consumer is slow");
                var newest = pump.Take(100);
                check(newest != null && BitConverter.ToInt32(newest.Data, 0) >= firstId + 4 && pump.Dropped > 0, "Slow consumer receives newest frame instead of accumulated old frames");
            }

            var received = new ConcurrentQueue<int>(); var firstEntered = new ManualResetEventSlim(); var unblock = new ManualResetEventSlim(); var inputArrived = new ManualResetEventSlim();
            int sequence = 0;
            using (var host = new HostService(new X509Certificate2(certificate.Export(X509ContentType.Pfx, ""), ""), profile => {
                var bytes = new byte[jpeg.Length + 4]; Buffer.BlockCopy(jpeg, 0, bytes, 0, jpeg.Length);
                Buffer.BlockCopy(BitConverter.GetBytes(Interlocked.Increment(ref sequence)), 0, bytes, jpeg.Length, 4); return bytes;
            }, () => new NativeInput(data => inputArrived.Set()))) {
                host.Start("LatencyLetters", true, 0);
                using (var client = RemoteClient.Connect("127.0.0.1", "latencyletters", cert => LocalSettings.Fingerprint(cert) == LocalSettings.Fingerprint(certificate), host.Port)) {
                    check(client.CanUseFrameAck, "Low-latency frame flow control negotiated");
                    client.Frame += bytes => {
                        received.Enqueue(BitConverter.ToInt32(bytes, bytes.Length - 4));
                        if (received.Count == 1) { firstEntered.Set(); unblock.Wait(5000); }
                    };
                    try {
                        client.Start(); check(firstEntered.Wait(3000), "Slow-viewer fixture receives first encrypted frame");
                        var inputClock = Stopwatch.StartNew(); client.Send(NativeInput.Command(4, 0x41, 1, 0));
                        check(inputArrived.Wait(1000), "Keyboard command is delivered while video consumer is blocked");
                        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "performance-results.txt"), "Loopback input dispatch while viewer blocked: " + inputClock.ElapsedMilliseconds + " ms\r\n");
                        check(SpinWait.SpinUntil(() => Volatile.Read(ref sequence) >= 6, 2000), "Host continues capture with only one frame in transit");
                        unblock.Set(); check(SpinWait.SpinUntil(() => received.Count >= 2, 3000), "Video resumes after viewer acknowledges frame");
                        int[] ids = received.ToArray(); check(ids[1] >= ids[0] + 3, "Encrypted stream skips stale captured frames after slow decode");
                    } finally { unblock.Set(); }
                }
            }
            BenchmarkCapture(check);
        }
        static void checkPut(bool value) { if (!value) throw new Exception("Unexpected control queue overflow"); }
        // Version 1.1 capture path retained only in the test binary for comparative measurements.
        static byte[] Baseline()
        {
            var bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            using (var original = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb)) {
                using (var graphics = Graphics.FromImage(original)) graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                using (var scaled = new Bitmap(original, bounds.Size))
                using (var memory = new MemoryStream())
                using (var parameters = new EncoderParameters(1)) {
                    parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
                    scaled.Save(memory, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), parameters); return memory.ToArray();
                }
            }
        }
        static void BenchmarkCapture(Action<bool, string> check)
        {
            var baseline = new List<double>(); var optimized = new List<double>();
            using (var source = new DesktopCapture.Session()) {
                Baseline(); source.Capture(VideoQuality.Original);
                for (int i = 0; i < 6; i++) {
                    var clock = Stopwatch.StartNew(); byte[] before = Baseline(); baseline.Add(clock.Elapsed.TotalMilliseconds);
                    clock.Restart(); byte[] after = source.Capture(VideoQuality.Original); optimized.Add(clock.Elapsed.TotalMilliseconds);
                    check(after.Length > 0 && before.Length > 0, "Capture comparison sample " + (i + 1) + " encoded successfully");
                }
                check(SessionWindow.DecodeFrame(source.Capture(VideoQuality.High)).PixelWidth == Math.Min(2560, System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width), "Reusable capture switches to high profile");
                check(SessionWindow.DecodeFrame(source.Capture(VideoQuality.Smooth)).PixelWidth <= 1600, "Reusable capture switches to smooth profile");
                check(SessionWindow.DecodeFrame(source.Capture(VideoQuality.Original)).PixelWidth == System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width, "Reusable capture switches back to original without resampling");
            }
            var screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "performance-results.txt"),
                "Primary screen: " + screen.Width + " x " + screen.Height + "\r\n" +
                "Baseline capture + JPEG 95 mean (6 samples): " + baseline.Average().ToString("0.0") + " ms\r\n" +
                "Optimized capture + JPEG 95 mean (6 samples): " + optimized.Average().ToString("0.0") + " ms\r\n" +
                "Old extra post-send sleep: 100 ms; new pacing includes capture time and overlaps network/decode.\r\n" +
                "These local measurements are not end-to-end remote latency.\r\n");
        }
    }
}
