using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MiniToolbox.Updates.Application;
using MiniToolbox.Updates.Domain;

namespace MiniToolbox.Updates.Infrastructure
{
    public sealed class UpdateInstaller : IUpdateInstaller
    {
        private readonly string installRoot, helperDirectory, stateRoot;
        private readonly int ownerPid;
        private readonly string ownerPidFile;
        private readonly string runningMutex;
        public UpdateInstaller(string installRoot, string helperDirectory, string stateRoot, int ownerPid, string ownerPidFile = "", string runningMutex = "")
        { this.installRoot = Path.GetFullPath(installRoot); this.helperDirectory = helperDirectory; this.stateRoot = stateRoot; this.ownerPid = ownerPid; this.ownerPidFile = ownerPidFile; this.runningMutex = runningMutex; }
        public async Task<string> Stage(UpdateIdentity identity, UpdateRelease release, IProgress<int> progress, CancellationToken cancellation)
        {
            if (!release.IsNewerThan(identity)) throw new InvalidOperationException("拒绝降级或重复更新");
            if (runningMutex != "" && (ownerPidFile == "" || !File.Exists(SafePath(installRoot,ownerPidFile))) && MutexExists(runningMutex)) throw new InvalidOperationException("旧版工具仍在运行且没有 GUI 进程记录，请先从托盘完全退出该工具再更新");
            string stage = Path.Combine(stateRoot, "staging", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(stage);
            string archive = Path.Combine(stage, "update.zip");
            try
            {
                using (var stream = new FileStream(archive, FileMode.CreateNew, FileAccess.Write, FileShare.None, 32768, true))
                    await GitHubFeed.Download(release.DownloadUrl, stream, release.Size, progress, cancellation).ConfigureAwait(false);
                if (new FileInfo(archive).Length != release.Size || Hash(archive) != release.Sha256) throw new InvalidDataException("更新包大小或 SHA-256 校验失败");
                VerifyArchive(archive, stage, identity.AppId, release.Version, identity.Executable);
                cancellation.ThrowIfCancellationRequested();
                // Existing trusted helper is copied outside the installation so its own files may be updated.
                File.Copy(Path.Combine(helperDirectory, "MiniToolbox.UpdateHost.exe"), Path.Combine(stage, "MiniToolbox.UpdateHost.exe"));
                File.Copy(Path.Combine(helperDirectory, "MiniToolbox.Updates.dll"), Path.Combine(stage, "MiniToolbox.Updates.dll"));
                string start = "";
                if (ownerPid > 0) using (var owner = Process.GetProcessById(ownerPid)) start = owner.StartTime.ToUniversalTime().ToString("o");
                var plan = new { schemaVersion = 1, appId = identity.AppId, version = release.Version, executable = identity.Executable, target = installRoot, archive = archive, sha256 = release.Sha256, ownerPid = ownerPid, ownerStartUtc = start, ownerPidFile = ownerPidFile, runningMutex = runningMutex };
                string path = Path.Combine(stage, "plan.json"); File.WriteAllText(path, new BoundedJson().Serialize(plan), new UTF8Encoding(false)); return path;
            }
            catch
            {
                try
                {
                    string allowed = Path.GetFullPath(Path.Combine(stateRoot,"staging")).TrimEnd('\\') + "\\";
                    string resolved = Path.GetFullPath(stage);
                    if (resolved.StartsWith(allowed,StringComparison.OrdinalIgnoreCase)) Directory.Delete(resolved,true);
                }
                catch { }
                throw;
            }
        }
        public static string Hash(string path)
        { using (var stream = File.OpenRead(path)) using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(); }
        private static bool MutexExists(string name)
        {
            if (!name.StartsWith(@"Local\",StringComparison.Ordinal) || name.Length>128) throw new InvalidDataException("工具运行标识无效");
            try { using (var mutex=Mutex.OpenExisting(name)) return true; } catch (WaitHandleCannotBeOpenedException) { return false; }
        }
        public static bool Protected(string relative)
        {
            string value = relative.Replace('\\', '/').ToLowerInvariant();
            return value == "runtime.json" || value == "catalog.json" || value.EndsWith(".bak") || value.StartsWith("data/") || value.StartsWith("tools/") || value.StartsWith(".venv/") || value.StartsWith("bin/sensors/") || value == "data" || value == "tools";
        }
        public static string SafePath(string root, string relative)
        {
            if (String.IsNullOrWhiteSpace(relative) || relative.Contains(":") || relative.Contains("\\") || relative.StartsWith("/") || relative.Split('/').Any(p => p == ".." || p == "." || p == "" || p.EndsWith(".") || p.EndsWith(" "))) throw new InvalidDataException("更新包路径无效");
            string fullRoot = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            string full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("更新路径逃逸");
            for (string cursor = full; !String.IsNullOrEmpty(cursor); cursor = Path.GetDirectoryName(cursor))
                if ((Directory.Exists(cursor) || File.Exists(cursor)) && (File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("更新目标包含链接或联接");
            return full;
        }
        public static IDictionary<string, object> VerifyArchive(string archive, string stage, string appId, string version, string executable)
        {
            using (var zip = ZipFile.OpenRead(archive))
            {
                if (zip.Entries.Count > 5000) throw new InvalidDataException("更新包文件数过多");
                var manifest = zip.GetEntry("update-package.json");
                if (manifest == null || manifest.Length > 512 * 1024) throw new InvalidDataException("缺少更新包清单");
                IDictionary<string, object> obj;
                using (var reader = new StreamReader(manifest.Open(), new UTF8Encoding(false, true))) obj = GitHubFeed.JsonObject(new BoundedJson().DeserializeObject(reader.ReadToEnd()));
                if (GitHubFeed.Text(obj, "appId") != appId || GitHubFeed.Text(obj, "version") != version || GitHubFeed.Text(obj, "executable") != executable) throw new InvalidDataException("更新包身份不匹配");
                var files = GitHubFeed.JsonObject(obj["files"]);
                if (!files.ContainsKey(executable) || files.Count == 0 || files.Count > 4999) throw new InvalidDataException("更新入口不在包中");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
                foreach (var entry in zip.Entries)
                {
                    if (!seen.Add(entry.FullName)) throw new InvalidDataException("ZIP 文件名重复");
                    if (entry.FullName == "update-package.json") continue;
                    string target = SafePath(Path.Combine(stage, "extracted"), entry.FullName);
                    if (Protected(entry.FullName) || !files.ContainsKey(entry.FullName) || !(files[entry.FullName] is string)) throw new InvalidDataException("ZIP 包含未声明或用户数据文件");
                    total += entry.Length; if (total > 512L * 1024 * 1024 || entry.Length > 128L * 1024 * 1024) throw new InvalidDataException("解压大小超限");
                    if ((entry.ExternalAttributes & 0x400) != 0 || ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000) throw new InvalidDataException("ZIP 不允许链接");
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (var source = entry.Open()) using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[32768]; long written = 0; int read;
                        while ((read = source.Read(buffer,0,buffer.Length)) > 0) { written += read; if (written > entry.Length || written > 128L*1024*1024) throw new InvalidDataException("ZIP 实际解压大小超限"); output.Write(buffer,0,read); }
                        if (written != entry.Length) throw new InvalidDataException("ZIP 文件长度不匹配");
                    }
                    if (Hash(target) != (string)files[entry.FullName]) throw new InvalidDataException("包内文件校验失败");
                }
                if (files.Keys.Any(key => !seen.Contains(key))) throw new InvalidDataException("清单包含缺失文件");
                return obj;
            }
        }
        public static void Schedule(string plan)
        {
            string helper = Path.Combine(Path.GetDirectoryName(plan), "MiniToolbox.UpdateHost.exe");
            Process.Start(new ProcessStartInfo(helper, "\"" + plan + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(plan) }).Dispose();
        }
        public static void ApplyPlan(string planPath, bool waitForOwner)
        {
            var plan = GitHubFeed.JsonObject(new BoundedJson().DeserializeObject(File.ReadAllText(planPath, Encoding.UTF8)));
            string stage = Path.GetDirectoryName(Path.GetFullPath(planPath));
            string archive = GitHubFeed.Text(plan, "archive");
            if (Path.GetFullPath(archive) != Path.Combine(stage, "update.zip") || Hash(archive) != GitHubFeed.Text(plan, "sha256")) throw new InvalidDataException("更新计划或包已变化");
            if (waitForOwner)
            {
                int pid = Convert.ToInt32(plan["ownerPid"]);
                try
                {
                    if (pid > 0) using (var owner = Process.GetProcessById(pid))
                    {
                        string start = owner.StartTime.ToUniversalTime().ToString("o");
                        if (start == GitHubFeed.Text(plan, "ownerStartUtc")) owner.WaitForExit();
                    }
                }
                catch (ArgumentException) { } // The original owner already exited; PID reuse is not waited on.
                string installedExecutable = SafePath(GitHubFeed.Text(plan, "target"), GitHubFeed.Text(plan, "executable"));
                foreach (var running in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(installedExecutable)))
                {
                    using (running)
                    {
                        bool matches = false;
                        try { matches = String.Equals(running.MainModule.FileName, installedExecutable, StringComparison.OrdinalIgnoreCase); } catch { }
                        if (matches) running.WaitForExit();
                    }
                }
                object ownerFile;
                if (plan.TryGetValue("ownerPidFile", out ownerFile) && ownerFile is string && (string)ownerFile != "")
                {
                    string ownerPath = SafePath(GitHubFeed.Text(plan, "target"), (string)ownerFile);
                    if (File.Exists(ownerPath))
                    {
                        if (new FileInfo(ownerPath).Length > 16384) throw new InvalidDataException("GUI 进程记录过大");
                        var data = GitHubFeed.JsonObject(new BoundedJson().DeserializeObject(File.ReadAllText(ownerPath)));
                        try
                        {
                            using (var gui = Process.GetProcessById(Convert.ToInt32(data["pid"])))
                            {
                                if (gui.StartTime.ToUniversalTime().ToFileTimeUtc().ToString() == GitHubFeed.Text(data, "createdFileTime")) gui.WaitForExit();
                            }
                        }
                        catch (ArgumentException) { }
                    }
                }
                object mutexName;
                if (plan.TryGetValue("runningMutex",out mutexName) && mutexName is string && (string)mutexName!="" && MutexExists((string)mutexName)) throw new InvalidOperationException("目标工具仍在运行，请完全退出后重新准备更新");
            }
            var manifest = VerifyArchive(archive, stage, GitHubFeed.Text(plan, "appId"), GitHubFeed.Text(plan, "version"), GitHubFeed.Text(plan, "executable"));
            string root = GitHubFeed.Text(plan, "target");
            string installedDescriptor = Path.Combine(Path.GetDirectoryName(SafePath(root, GitHubFeed.Text(plan,"executable"))),"update.json");
            if (File.Exists(installedDescriptor) && new FileInfo(installedDescriptor).Length <= 16384)
            {
                var installed = GitHubFeed.JsonObject(new BoundedJson().DeserializeObject(File.ReadAllText(installedDescriptor)));
                if (installed.ContainsKey("appId") && GitHubFeed.Text(installed,"appId") == GitHubFeed.Text(plan,"appId") && SemVersion.Parse(GitHubFeed.Text(installed,"version")).CompareTo(SemVersion.Parse(GitHubFeed.Text(plan,"version"))) >= 0)
                { File.WriteAllText(Path.Combine(stage,"result.txt"),"已安装相同或更新版本，跳过重复安装"); return; }
            }
            using (var installLock = new FileStream(SafePath(root,".update-install.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose))
            {
            var files = GitHubFeed.JsonObject(manifest["files"]);
            var changed = new List<string>(); var existing = new HashSet<string>();
            try
            {
                foreach (string relative in files.Keys)
                {
                    string target = SafePath(root, relative), backup = SafePath(Path.Combine(stage, "backup"), relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)); Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    if (File.Exists(target)) { File.Copy(target, backup, false); existing.Add(relative); }
                    string pending = target + ".update-new";
                    try
                    {
                        File.Copy(SafePath(Path.Combine(stage, "extracted"), relative), pending, true);
                        if (File.Exists(target)) File.Replace(pending, target, null); else File.Move(pending, target);
                        changed.Add(relative);
                    }
                    finally { if (File.Exists(pending)) File.Delete(pending); }
                }
                File.WriteAllText(Path.Combine(stage, "result.txt"), "更新完成 " + GitHubFeed.Text(plan, "version"), new UTF8Encoding(false));
            }
            catch (Exception error)
            {
                foreach (string relative in changed.AsEnumerable().Reverse())
                {
                    string target = SafePath(root, relative);
                    if (existing.Contains(relative)) File.Copy(SafePath(Path.Combine(stage, "backup"), relative), target, true); else File.Delete(target);
                }
                File.WriteAllText(Path.Combine(stage, "result.txt"), "更新失败，已回滚：" + error.Message, new UTF8Encoding(false)); throw;
            }
            }
        }
    }
}
