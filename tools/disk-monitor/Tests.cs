using System;
using System.IO;
using System.Linq;
using System.Threading;
namespace DiskMonitor
{
    internal static class Tests
    {
        private static void Wait(Func<bool> condition, string message) { for (int i = 0; i < 120; i++) { if (condition()) return; Thread.Sleep(100); } throw new Exception(message); }
        private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
        private static int Main()
        {
            string root = Path.Combine(Path.GetTempPath(), "disk-monitor-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
            try
            {
                string existing = Path.Combine(root, "old.txt"); File.WriteAllText(existing, "old");
                using (var service = new MonitorService())
                {
                    service.Start(new[] { root }); Wait(() => service.RootCount == 1, "start failed");
                    File.AppendAllText(existing, "edit"); Wait(() => service.Snapshot().Any(r => r.Path == existing), "overwrite was missed"); Require(!service.Snapshot().First(r => r.Path == existing).Internet, "local edit misclassified as Internet");
                    string temp = Path.Combine(root, "中文 demo.zip.crdownload");
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { stream.Write(new byte[4096], 0, 4096); stream.Flush(); Wait(() => service.Snapshot().Any(r => r.Path == temp && r.Size == 4096), "created file not detected"); Thread.Sleep(3500); Require(service.Snapshot().First(r => r.Path == temp).Status == "写入中", "temporary download marked stable"); }
                    string final = Path.Combine(root, "中文 demo.zip"); File.Move(temp, final); MonitorService.WriteDemoZone(final);
                    Wait(() => service.Snapshot().Any(r => r.Path == final && r.Internet && r.Status == "已稳定"), "rename, zone or stable status failed");
                    Require(service.Snapshot().Count(r => r.Path == temp) == 0, "rename duplicated record"); Require(service.Snapshot().First(r => r.Path == final).Url == "https://example.com/demo.zip", "URL missing");
                    string local = Path.Combine(root, "local.txt"); File.WriteAllText(local, "hello"); Wait(() => service.Snapshot().Any(r => r.Path == local && r.Status == "已稳定"), "local file not stable"); Require(!service.Snapshot().First(r => r.Path == local).Internet, "local file misclassified");
                    File.Delete(final); Wait(() => service.Snapshot().Any(r => r.Path == final && r.Status == "已移除"), "deletion not detected");
                    Require(MonitorService.Csv(new[] { new FileRecord { Path = "=SUM(1).txt", Seen = DateTime.Now } }).Contains("\"'=SUM(1).txt\""), "CSV formula escape failed");
                    service.Stop(); File.WriteAllText(Path.Combine(root, "after-stop.txt"), "no"); Thread.Sleep(500); Require(!service.Snapshot().Any(r => r.Path.EndsWith("after-stop.txt")), "stop did not stop watcher");
                    service.Start(new[] { Path.Combine(root, "missing"), root }); Wait(() => service.RootCount == 1 && service.Health.Contains("部分"), "partial failure not reported"); service.Clear(); Require(service.Snapshot().Length == 0, "clear failed");
                    string retry = Path.Combine(root, "missing"); Directory.CreateDirectory(retry); Wait(() => service.RootCount == 2, "failed root not retried");
                }
                string diskA = Path.Combine(root, "disk-a"), diskB = Path.Combine(root, "disk-b"); Directory.CreateDirectory(diskA); Directory.CreateDirectory(diskB);
                using (var selected = new MonitorService())
                {
                    selected.Start(new[] { diskA }); Wait(() => selected.RootCount == 1, "single selected disk not active");
                    File.WriteAllText(Path.Combine(diskA, "only-a.txt"), "a"); File.WriteAllText(Path.Combine(diskB, "excluded-b.txt"), "b");
                    Wait(() => selected.Snapshot().Any(r => r.Path.EndsWith("only-a.txt")), "selected disk A did not receive events");
                    Require(!selected.Snapshot().Any(r => r.Path.StartsWith(diskB, StringComparison.OrdinalIgnoreCase)), "unselected disk B monitored");
                    selected.Start(new[] { diskB }); Wait(() => selected.RootCount == 1 && selected.RootStates().Any(s => s.StartsWith(diskB)), "switch to disk B failed");
                    File.WriteAllText(Path.Combine(diskA, "excluded-a.txt"), "a"); File.WriteAllText(Path.Combine(diskB, "only-b.txt"), "b");
                    Wait(() => selected.Snapshot().Any(r => r.Path.EndsWith("only-b.txt")), "selected disk B did not receive events");
                    Require(!selected.Snapshot().Any(r => r.Path.EndsWith("excluded-a.txt")), "old disk A still monitored");
                    selected.Start(new[] { diskA, diskB }); Wait(() => selected.RootCount == 2, "multiple selected disks not active");
                    File.WriteAllText(Path.Combine(diskA, "both-a.txt"), "a"); File.WriteAllText(Path.Combine(diskB, "both-b.txt"), "b");
                    Wait(() => selected.Snapshot().Any(r => r.Path.EndsWith("both-a.txt")) && selected.Snapshot().Any(r => r.Path.EndsWith("both-b.txt")), "multiple disk selection missed events");
                }
                var discoveryGate = new object(); string[] discovered = new[] { diskA, diskB };
                using (var service = new MonitorService(() => { lock (discoveryGate) return discovered.ToArray(); }))
                {
                    service.StartAll(); Wait(() => service.RootCount == 2, "simultaneous roots not active");
                    File.WriteAllText(Path.Combine(diskA, "from-a.txt"), "a"); File.WriteAllText(Path.Combine(diskB, "from-b.txt"), "b");
                    Wait(() => service.Snapshot().Any(r => r.Path.EndsWith("from-a.txt")) && service.Snapshot().Any(r => r.Path.EndsWith("from-b.txt")), "events from both roots not collected");
                    lock (discoveryGate) discovered = new[] { diskA };
                    Wait(() => service.RootCount == 1 && service.RootStates().Any(s => s.Contains("已断开")), "removed root not detected");
                    lock (discoveryGate) discovered = new[] { diskA, diskB };
                    Wait(() => service.RootCount == 2, "new/reconnected root not attached");
                    File.WriteAllText(Path.Combine(diskB, "reconnect.txt"), "b"); Wait(() => service.Snapshot().Any(r => r.Path.EndsWith("reconnect.txt")), "reattached watcher not receiving events");
                    foreach (string relative in new[] { "Downloads\\browser.zip", "Tencent Files\\10000\\FileRecv\\QQ.pdf", "Pictures\\Screenshots\\屏幕截图.png", ".cache\\pip\\package.whl", "project\\node_modules\\demo\\index.js" })
                    { string path = Path.Combine(diskB, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, "sample"); }
                    Wait(() => service.Snapshot().Any(r => r.Category == "浏览器 / 下载目录") && service.Snapshot().Any(r => r.Category == "QQ / 聊天文件") && service.Snapshot().Any(r => r.Category == "截图 / 屏幕捕获") && service.Snapshot().Count(r => r.Category == "开发环境 / 依赖") >= 2, "scenario files not detected or classified");
                    Require(!service.Snapshot().Where(r => r.Category == "QQ / 聊天文件" || r.Category == "截图 / 屏幕捕获" || r.Category == "开发环境 / 依赖").Any(r => r.Internet), "heuristics incorrectly claimed Internet evidence");
                    var unrecognized = new FileRecord { Path = "D:\\custom\\photo.png" }; SourceHints.Classify(unrecognized); Require(unrecognized.Category == "其他写入", "arbitrary image classified as screenshot");
                    var boundary = new FileRecord { Path = "D:\\not-pip\\test.txt" }; SourceHints.Classify(boundary); Require(boundary.Category == "其他写入", "rule ignored directory segment boundary");
                }
                Console.WriteLine("PASS: create/overwrite/rename/Internet ADS/stability/delete/stop/restart/partial failure/retry/CSV.");
                Console.WriteLine("PASS: selected A only / selected B only / selected A+B, with unselected paths excluded.");
                Console.WriteLine("PASS: simultaneous roots/dynamic removal/reconnection/browser/QQ/screenshots/pip/npm/unknown and evidence boundaries (injected drive discovery, real filesystem events)."); return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.GetType().FullName); Console.Error.WriteLine(ex.Message); return 1; }
            finally { Directory.Delete(root, true); }
        }
    }
}
