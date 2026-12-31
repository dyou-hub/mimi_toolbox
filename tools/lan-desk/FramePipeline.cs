using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace NearDesk
{
    internal interface IFrameSource : IDisposable { byte[] Capture(VideoQuality quality); }
    internal sealed class DelegateFrameSource : IFrameSource
    {
        readonly Func<VideoQuality, byte[]> capture;
        public DelegateFrameSource(Func<VideoQuality, byte[]> source) { capture = source; }
        public byte[] Capture(VideoQuality quality) { return capture(quality); }
        public void Dispose() { }
    }
    internal sealed class CapturedFrame
    {
        public readonly byte[] Data;
        public readonly long CapturedAt;
        public CapturedFrame(byte[] bytes) { Data = bytes; CapturedAt = Stopwatch.GetTimestamp(); }
    }
    // One newest frame slot: a slow connection cannot accumulate captured frames.
    internal sealed class LatestFramePump : IDisposable
    {
        readonly AutoResetEvent ready = new AutoResetEvent(false);
        readonly ManualResetEventSlim stopped = new ManualResetEventSlim(false);
        readonly Task worker;
        CapturedFrame latest;
        Exception failure;
        long dropped;
        public long Dropped { get { return Interlocked.Read(ref dropped); } }
        public LatestFramePump(Func<IFrameSource> factory, Func<VideoQuality> quality)
        {
            worker = Task.Run(() => {
                try {
                    using (var source = factory()) while (!stopped.IsSet) {
                        var profile = quality(); var clock = Stopwatch.StartNew();
                        var frame = new CapturedFrame(source.Capture(profile));
                        if (frame.Data.Length >= Wire.MaxFrame) throw new System.IO.IOException("画面过大，请选择高清或流畅画质。");
                        if (Interlocked.Exchange(ref latest, frame) != null) Interlocked.Increment(ref dropped);
                        ready.Set();
                        int remaining = profile.Interval - (int)clock.ElapsedMilliseconds;
                        if (remaining > 0) stopped.Wait(remaining);
                    }
                } catch (Exception ex) { failure = ex; ready.Set(); }
            });
        }
        public CapturedFrame Take(int milliseconds)
        {
            var frame = Interlocked.Exchange(ref latest, null);
            if (frame != null) return frame;
            ready.WaitOne(milliseconds);
            frame = Interlocked.Exchange(ref latest, null);
            if (frame != null) return frame;
            if (failure != null) throw new System.IO.IOException("采集画面失败。", failure);
            return null;
        }
        public void Dispose()
        {
            stopped.Set();
            worker.ContinueWith(task => { ready.Dispose(); stopped.Dispose(); }, TaskScheduler.Default);
        }
    }
    // Preserve key/button order, but coalesce mouse motion until it is sent.
    internal sealed class ControlOutbox
    {
        readonly object gate = new object();
        readonly Queue<Packet> ordered = new Queue<Packet>();
        readonly AutoResetEvent ready = new AutoResetEvent(false);
        Packet motion;
        bool closed;
        public bool Put(Packet packet)
        {
            lock (gate) {
                if (closed) return false;
                if (packet.Kind == Wire.Input && packet.Data.Length == 13 && packet.Data[0] == 1) motion = packet;
                else {
                    if (ordered.Count >= 254) return false;
                    if (packet.Kind == Wire.Release) motion = null;
                    else if (packet.Kind == Wire.Input && motion != null) { ordered.Enqueue(motion); motion = null; }
                    ordered.Enqueue(packet);
                }
                ready.Set(); return true;
            }
        }
        Packet Poll()
        {
            lock (gate) {
                if (ordered.Count != 0) return ordered.Dequeue();
                var packet = motion; motion = null; return packet;
            }
        }
        public bool Take(out Packet packet, int milliseconds)
        {
            var clock = Stopwatch.StartNew();
            while (true) {
                packet = Poll(); if (packet != null) return true;
                lock (gate) if (closed) return false;
                int remaining = milliseconds - (int)clock.ElapsedMilliseconds;
                if (remaining <= 0) return false;
                ready.WaitOne(remaining);
            }
        }
        public void Close() { lock (gate) { closed = true; ordered.Clear(); motion = null; ready.Set(); } }
    }
}
