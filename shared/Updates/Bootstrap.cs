using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MiniToolbox.Updates.Application;
using MiniToolbox.Updates.Domain;
using MiniToolbox.Updates.Infrastructure;
using MiniToolbox.Updates.Presentation;

namespace MiniToolbox.Updates
{
    // Composition root of the reusable Updates bounded context.
    public sealed class UpdateController
    {
        private readonly UpdateService service;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private volatile bool scheduled, working;
        private UpdateController(UpdateService service) { this.service = service; }
        public static UpdateController Create(string descriptor, string installRoot, int ownerPid)
        {
            var obj = GitHubFeed.JsonObject(new BoundedJson { MaxJsonLength = 16384 }.DeserializeObject(File.ReadAllText(descriptor)));
            if (GitHubFeed.Text(obj, "provider") != "github") throw new InvalidDataException("只支持 GitHub 更新源");
            var identity = new UpdateIdentity(GitHubFeed.Text(obj, "appId"), GitHubFeed.Text(obj, "version"), GitHubFeed.Text(obj, "repository"), GitHubFeed.Text(obj, "manifestPath"), GitHubFeed.Text(obj, "executable"));
            string state = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mini_toolbox", "updates", identity.AppId);
            return new UpdateController(new UpdateService(identity, new GitHubFeed(), new FileUpdateSettings(Path.Combine(state, "settings.json")), new UpdateInstaller(installRoot, Path.GetDirectoryName(descriptor), state, ownerPid, obj.ContainsKey("ownerPidFile") ? GitHubFeed.Text(obj,"ownerPidFile") : "",obj.ContainsKey("runningMutex")?GitHubFeed.Text(obj,"runningMutex"):"")));
        }
        public static UpdateController ForTool(string executable, string manifestPath)
        {
            executable = Path.GetFullPath(executable);
            string descriptor = File.Exists(executable + ".update.json") ? executable + ".update.json" : Path.Combine(Path.GetDirectoryName(executable), "update.json");
            System.Collections.Generic.IDictionary<string, object> obj;
            string installRoot;
            if (File.Exists(descriptor))
            {
                if (new FileInfo(descriptor).Length > 16384) throw new InvalidDataException("工具更新声明过大");
                obj = GitHubFeed.JsonObject(new BoundedJson().DeserializeObject(File.ReadAllText(descriptor)));
                string relative = obj.ContainsKey("installRoot") ? GitHubFeed.Text(obj, "installRoot") : ".";
                if (relative != "." && relative != "..") throw new InvalidDataException("sidecar 安装根目录只允许 . 或 ..");
                installRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(descriptor), relative));
            }
            else if (!String.IsNullOrEmpty(manifestPath) && File.Exists(manifestPath))
            {
                if (new FileInfo(manifestPath).Length > 1048576) throw new InvalidDataException("工具协议过大");
                var manifest = GitHubFeed.JsonObject(new BoundedJson().DeserializeObject(File.ReadAllText(manifestPath)));
                if (!manifest.ContainsKey("updates")) throw new InvalidDataException("此工具没有声明更新信息，仍可正常启动");
                var update = GitHubFeed.JsonObject(manifest["updates"]);
                string mode = GitHubFeed.Text(update, "mode");
                if (mode != "toolbox-managed" && mode != "shared") throw new InvalidDataException("此工具更新由工具自身管理");
                installRoot = Path.GetDirectoryName(manifestPath);
                string prefix = Path.GetFullPath(installRoot).TrimEnd('\\') + "\\";
                if (!executable.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("工具入口不在声明的安装目录内");
                obj = new System.Collections.Generic.Dictionary<string, object>(update);
                obj["version"] = GitHubFeed.Text(update,"currentVersion");
                obj["executable"] = executable.Substring(prefix.Length).Replace('\\','/');
            }
            else throw new InvalidDataException("此工具未声明更新源，仍可正常启动");
            if (GitHubFeed.Text(obj,"provider") != "github") throw new InvalidDataException("只支持 GitHub 更新源");
            var identity = new UpdateIdentity(GitHubFeed.Text(obj,"appId"), GitHubFeed.Text(obj,"version"), GitHubFeed.Text(obj,"repository"), GitHubFeed.Text(obj,"manifestPath"), GitHubFeed.Text(obj,"executable"));
            if (!String.Equals(UpdateInstaller.SafePath(installRoot,identity.Executable),executable,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("更新信息与当前选中的工具不一致");
            string state = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Mini_toolbox","updates",identity.AppId);
            return new UpdateController(new UpdateService(identity,new GitHubFeed(),new FileUpdateSettings(Path.Combine(state,"settings.json")),new UpdateInstaller(installRoot,AppDomain.CurrentDomain.BaseDirectory,state,0,obj.ContainsKey("ownerPidFile")?GitHubFeed.Text(obj,"ownerPidFile"):"",obj.ContainsKey("runningMutex")?GitHubFeed.Text(obj,"runningMutex"):"")));
        }
        public void Start(Action<Action> dispatch, Action<string> notify)
        {
            Task.Run(async delegate {
                working = true;
                try
                {
                    var release = await service.Check(true, lifetime.Token).ConfigureAwait(false);
                    if (release == null || !release.IsNewerThan(service.Identity)) { working = false; return; }
                    if (service.Preferences.AutoUpdate)
                    {
                        working = true;
                        string plan = await service.Stage(release, null, lifetime.Token).ConfigureAwait(false);
                        UpdateInstaller.Schedule(plan); scheduled = true; working = false;
                        dispatch(() => notify("新版已下载，退出后自动更新"));
                    }
                    else { working = false; dispatch(() => notify("发现新版 " + release.Version)); }
                }
                catch { working = false; } // No startup interruption; manual check exposes the precise failure.
            });
        }
        public void Show(IWin32Window owner)
        {
            if (scheduled) { MessageBox.Show(owner, "更新已准备好，请完全退出需要更新的目标程序后重新打开。工具箱内更新工具时无需退出工具箱。", "版本与更新"); return; }
            if (working) { MessageBox.Show(owner, "后台正在下载更新，请稍候。", "版本与更新"); return; }
            using (var dialog = new UpdateWindow(service, plan => { UpdateInstaller.Schedule(plan); scheduled = true; })) dialog.ShowDialog(owner);
        }
        public void Stop() { lifetime.Cancel(); }
        public static UpdateController Attach(Form owner, string descriptor, string installRoot, bool automatic)
        {
            var item = new Button { Text = "版本与更新", Width = 104, Height = 29, FlatStyle = FlatStyle.Flat, BackColor = owner.BackColor, ForeColor = owner.ForeColor, Anchor = AnchorStyles.Right | AnchorStyles.Top, Left = owner.ClientSize.Width - 126, Top = 15, Font = owner.Font };
            item.FlatAppearance.BorderColor = System.Drawing.Color.FromArgb(55, 56, 67); owner.Controls.Add(item); item.BringToFront();
            UpdateController controller;
            try { controller = Create(descriptor, installRoot, Process.GetCurrentProcess().Id); }
            catch (Exception error) { item.Text = "更新配置异常"; item.Click += delegate { MessageBox.Show(owner, error.Message, "版本与更新"); }; return null; }
            item.Click += delegate { controller.Show(owner); };
            if (automatic) owner.Shown += delegate { controller.Start(action => { if (!owner.IsDisposed) owner.BeginInvoke(action); }, text => { if (!owner.IsDisposed) item.Text = text; }); };
            owner.FormClosed += delegate { controller.Stop(); };
            return controller;
        }
        public static int RunStandalone(string descriptor, string installRoot, int ownerPid, bool onlyIfDue)
        {
            var controller = Create(descriptor, installRoot, ownerPid);
            using (var mutex = new Mutex(false, @"Local\MiniToolbox.Updater." + controller.service.Identity.AppId))
            {
            bool acquired; try { acquired = mutex.WaitOne(0); } catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) return 0;
            try
            {
            System.Windows.Forms.Application.EnableVisualStyles();
            if (onlyIfDue)
            {
                try
                {
                    var release = controller.service.Check(true, CancellationToken.None).GetAwaiter().GetResult();
                    if (release == null || !release.IsNewerThan(controller.service.Identity)) return 0;
                    if (controller.service.Preferences.AutoUpdate)
                    {
                        string plan = controller.service.Stage(release, null, CancellationToken.None).GetAwaiter().GetResult(); UpdateInstaller.Schedule(plan); return 0;
                    }
                }
                catch { return 1; }
            }
            controller.Show(null); return 0;
            }
            finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
