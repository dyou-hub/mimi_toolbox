using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DiskMonitor
{
    public sealed class FileRecord
    {
        public long Id;
        public string Path, Source = "来源未知", Url = "", Status = "写入中";
        public long Size = -1;
        public DateTime Seen, Changed;
        public bool Internet;
        public string Category = "其他写入", Evidence = "等待检查文件线索";
        internal LinkedListNode<FileRecord> OrderNode;
        public FileRecord Copy() { return (FileRecord)MemberwiseClone(); }
    }

    // Watcher callbacks only update bounded state. File inspection runs on a worker timer.
    public sealed class MonitorService : IDisposable
    {
        private readonly object gate = new object();
        private readonly Dictionary<string, FileRecord> records = new Dictionary<string, FileRecord>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, FileSystemWatcher> watchers = new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> rootStates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<FileRecord> order = new LinkedList<FileRecord>();
        private readonly Func<string[]> discoverRoots;
        private string[] desiredRoots = new string[0];
        private bool allDisks;
        private int generation;
        private DateTime nextDiscovery;
        private System.Threading.Timer timer;
        private long sequence;
        private int probing;
        public const int Capacity = 5000;
        public string Health { get; private set; }
        public int RootCount { get { lock (gate) return watchers.Count; } }
        public bool Running { get; private set; }
        public long Evicted { get; private set; }
        public MonitorService() : this(LocalRoots) { }
        public MonitorService(Func<string[]> discoverRoots) { this.discoverRoots = discoverRoots; Health = "尚未开始监控"; }
        public string[] RootStates() { lock (gate) return rootStates.OrderBy(p => p.Key).Select(p => p.Key + "  ·  " + p.Value).ToArray(); }
        public void StartAll() { StartCore(new string[0], true); }
        public void Start(IEnumerable<string> roots)
        { StartCore(roots.Select(System.IO.Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), false); }
        private void StartCore(string[] roots, bool all)
        {
            Stop();
            lock (gate)
            {
                desiredRoots = roots; allDisks = all; rootStates.Clear(); Running = true; nextDiscovery = DateTime.MinValue;
                Health = all ? "正在发现磁盘 · 每 5 秒接入新磁盘，失败路径自动重试" : "正在接入监控路径";
                timer = new System.Threading.Timer(Probe, null, 0, 700);
            }
        }
        private void ReconcileRoots(int session)
        {
            string[] discovered;
            bool automatic;
            lock (gate) { automatic = allDisks; discovered = desiredRoots; }
            try { if (automatic) discovered = discoverRoots(); }
            catch (Exception ex) { lock (gate) { if (session == generation) Health = "磁盘发现失败，将重试：" + ex.Message; } return; }
            lock (gate)
            {
                if (!Running || session != generation) return;
                foreach (string gone in watchers.Keys.Where(root => !discovered.Contains(root, StringComparer.OrdinalIgnoreCase)).ToArray())
                { watchers[gone].Dispose(); watchers.Remove(gone); rootStates[gone] = "已断开 · 等待重新接入"; }
                foreach (string root in discovered.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (watchers.ContainsKey(root)) continue;
                    FileSystemWatcher watcher = null;
                    try
                    {
                        watcher = new FileSystemWatcher(System.IO.Path.GetFullPath(root));
                        watcher.IncludeSubdirectories = true;
                        watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite;
                        watcher.InternalBufferSize = 65536;
                        watcher.Created += (s, e) => { lock (gate) if (session == generation) Touch(e.FullPath, true); };
                        watcher.Changed += (s, e) => { lock (gate) if (session == generation) Touch(e.FullPath, false); };
                        watcher.Deleted += (s, e) => { lock (gate) if (session == generation && Running) Deleted(e.FullPath); };
                        watcher.Renamed += (s, e) => { lock (gate) if (session == generation) Renamed(e.OldFullPath, e.FullPath); };
                        watcher.Error += (s, e) => {
                            lock (gate)
                            {
                                if (session != generation || !Running) return;
                                FileSystemWatcher active;
                                if (!watchers.TryGetValue(root, out active) || !Object.ReferenceEquals(active, s)) return;
                                rootStates[root] = "通知异常，存在缺口 · " + e.GetException().Message;
                                Health = "发生过事件缺口；重新接入只能恢复后续监听，不能补回丢失记录。";
                                // Retry on the next discovery pass; keep the gap warning visible.
                                watchers.Remove(root); ((FileSystemWatcher)s).Dispose();
                            }
                        };
                        watchers.Add(root, watcher);
                        watcher.EnableRaisingEvents = true;
                        rootStates[root] = rootStates.ContainsKey(root) && rootStates[root].Contains("缺口") ? "监听中 · 此路径曾发生事件缺口" : "监听中";
                    }
                    catch (Exception ex) { if (watcher != null) { watchers.Remove(root); watcher.Dispose(); } rootStates[root] = "接入失败，等待重试 · " + ex.Message; }
                }
                if (!Health.Contains("缺口")) Health = rootStates.Values.Any(v => v.Contains("失败")) ? "部分路径接入失败，将自动重试；其余路径持续监听。" : "实时监听 · " + (automatic ? "每 5 秒发现磁盘并重试；" : "") + "仅记录启动后事件，受系统权限限制。";
            }
        }
        private void Touch(string path, bool created)
        {
            int streamSeparator = path.IndexOf(':', 2);
            if (streamSeparator >= 0) path = path.Substring(0, streamSeparator);
            lock (gate)
            {
                if (!Running) return;
                FileRecord record;
                if (!records.TryGetValue(path, out record))
                {
                    // Include overwrites: a download can replace an existing file.
                    if (records.Count >= Capacity) { var oldest = order.First.Value; order.RemoveFirst(); records.Remove(oldest.Path); Evicted++; }
                    record = new FileRecord { Id = ++sequence, Path = path, Seen = DateTime.Now };
                    SourceHints.Classify(record); record.OrderNode = order.AddLast(record);
                    records[path] = record;
                }
                record.Changed = DateTime.Now; record.Status = "写入中";
            }
        }
        private void Deleted(string path)
        {
            lock (gate) foreach (var r in records.Values.Where(r => r.Path.Equals(path, StringComparison.OrdinalIgnoreCase) || r.Path.StartsWith(path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) { r.Status = "已移除"; r.Changed = DateTime.Now; }
        }
        private void Renamed(string oldPath, string newPath)
        {
            lock (gate)
            {
                if (!Running) return;
                foreach (var r in records.Values.Where(r => r.Path.Equals(oldPath, StringComparison.OrdinalIgnoreCase) || r.Path.StartsWith(oldPath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)).ToArray())
                {
                    records.Remove(r.Path); r.Path = newPath + r.Path.Substring(oldPath.Length); r.Changed = DateTime.Now; r.Status = "写入中";
                    FileRecord replaced; if (records.TryGetValue(r.Path, out replaced)) order.Remove(replaced.OrderNode);
                    SourceHints.Classify(r); records[r.Path] = r;
                }
                // A move from outside the watched tree also arrives as a rename on some volumes.
                if (!records.ContainsKey(newPath)) Touch(newPath, true);
            }
        }
        private static bool Temporary(string path)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            return ext == ".crdownload" || ext == ".part" || ext == ".partial" || ext == ".download" || ext == ".tmp";
        }
        private void Probe(object state)
        {
            if (System.Threading.Interlocked.Exchange(ref probing, 1) != 0) return;
            try
            {
                int session;
                lock (gate) { if (!Running) return; session = generation; }
                if (DateTime.UtcNow >= nextDiscovery) { ReconcileRoots(session); lock (gate) { if (session != generation) return; nextDiscovery = DateTime.UtcNow.AddSeconds(5); } }
                foreach (var snapshot in Snapshot().Where(r => r.Status == "写入中"))
                {
                    try
                    {
                        if (Directory.Exists(snapshot.Path)) { lock (gate) { FileRecord dir; if (records.TryGetValue(snapshot.Path, out dir) && dir.Id == snapshot.Id) { records.Remove(snapshot.Path); order.Remove(dir.OrderNode); } } continue; }
                        var info = new FileInfo(snapshot.Path);
                        if (!info.Exists) continue;
                        long size = info.Length;
                        bool readable = false;
                        try { using (var stream = new FileStream(snapshot.Path, FileMode.Open, FileAccess.Read, FileShare.Read)) readable = true; } catch (IOException) { } catch (UnauthorizedAccessException) { }
                        string zone = ReadZone(snapshot.Path);
                        lock (gate)
                        {
                            FileRecord r;
                            if (!Running || session != generation || !records.TryGetValue(snapshot.Path, out r) || r.Id != snapshot.Id || r.Changed != snapshot.Changed) continue;
                            if (r.Size != size) { r.Size = size; r.Changed = DateTime.Now; r.Status = "写入中"; }
                            r.Internet = false; r.Source = "来源未知"; r.Url = "";
                            if (zone != null)
                            {
                                r.Internet = zone.Contains("ZoneId=3") || zone.Contains("ZoneId=4");
                                r.Source = r.Internet ? "互联网标记" : "本地区域标记";
                                r.Url = zone.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Where(l => l.StartsWith("HostUrl=", StringComparison.OrdinalIgnoreCase)).Select(l => l.Substring(8)).FirstOrDefault() ?? "";
                            }
                            if (readable && !Temporary(r.Path) && (DateTime.Now - r.Changed).TotalSeconds >= 3) r.Status = "已稳定";
                            if (Temporary(r.Path) && !r.Internet) r.Source = "疑似下载 / 临时文件";
                            SourceHints.Classify(r);
                        }
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (System.Security.SecurityException) { }
                }
            }
            finally { System.Threading.Interlocked.Exchange(ref probing, 0); }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        public static void WriteDemoZone(string path)
        {
            using (var handle = CreateFile(path + ":Zone.Identifier", 0x40000000, 7, IntPtr.Zero, 2, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw new IOException("当前文件系统无法写入互联网来源标记。");
                using (var stream = new FileStream(handle, FileAccess.Write))
                using (var writer = new StreamWriter(stream)) writer.Write("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://example.com/demo.zip\r\n");
            }
        }
        private static string ReadZone(string path)
        {
            try
            {
                using (var handle = CreateFile(path + ":Zone.Identifier", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (handle.IsInvalid) return null;
                    using (var stream = new FileStream(handle, FileAccess.Read))
                    using (var reader = new StreamReader(stream)) { char[] buffer = new char[8192]; return new string(buffer, 0, reader.Read(buffer, 0, buffer.Length)); }
                }
            }
            catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }
        public FileRecord[] Snapshot() { lock (gate) return records.Values.Select(r => r.Copy()).OrderByDescending(r => r.Seen).ToArray(); }
        public void Clear() { lock (gate) { records.Clear(); order.Clear(); Evicted = 0; } }
        public void Stop()
        {
            lock (gate)
            {
                Running = false;
                generation++;
                if (timer != null) { timer.Dispose(); timer = null; }
                foreach (var watcher in watchers.Values) watcher.Dispose();
                watchers.Clear();
                foreach (string root in rootStates.Keys.ToArray()) rootStates[root] = "监控已停止";
                foreach (var record in records.Values.Where(r => r.Status == "写入中")) record.Status = "监控已停止";
                Health = "监控已停止 · 停止期间的事件不会补录";
            }
        }
        public static string[] LocalRoots()
        {
            // Keep not-ready removable/network roots in the list, so failures are visible and retried.
            return DriveInfo.GetDrives().Where(d => d.DriveType != DriveType.CDRom && d.DriveType != DriveType.Unknown && d.DriveType != DriveType.NoRootDirectory).Select(d => d.RootDirectory.FullName).ToArray();
        }
        public static string Csv(IEnumerable<FileRecord> rows)
        {
            Func<string, string> cell = value => "\"" + ((value ?? "").Length > 0 && "=+-@\t\r\n".Contains((value ?? "")[0]) ? "'" : "") + (value ?? "").Replace("\"", "\"\"") + "\"";
            var text = new StringBuilder("发现时间,文件名,路径,大小字节,状态,来源标记,来源地址,场景线索,判断依据\r\n");
            foreach (var r in rows) text.AppendLine(String.Join(",", new[] { r.Seen.ToString("yyyy-MM-dd HH:mm:ss"), System.IO.Path.GetFileName(r.Path), r.Path, r.Size < 0 ? "" : r.Size.ToString(), r.Status, r.Source, r.Url, r.Category, r.Evidence }.Select(cell)));
            return text.ToString();
        }
        public void Dispose() { Stop(); }
    }
}
