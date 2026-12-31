using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using MiniToolbox.Updates.Application;
using MiniToolbox.Updates.Domain;

namespace MiniToolbox.Updates.Presentation
{
    public sealed class UpdateWindow : Form
    {
        private readonly UpdateService service;
        private readonly Action<string> install;
        private readonly Label state = new Label();
        private readonly TextBox notes = new TextBox();
        private readonly Button check = new Button(), download = new Button();
        private readonly CheckBox automatic = new CheckBox(), autoInstall = new CheckBox();
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private UpdateRelease release;
        private bool busy, pending;
        public UpdateWindow(UpdateService service, Action<string> install)
        {
            this.service = service; this.install = install;
            Text = "版本与更新"; ClientSize = new Size(510, 368); MinimumSize = MaximumSize = Size; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(23, 24, 28); ForeColor = Color.FromArgb(220, 221, 230); Font = new Font("Microsoft YaHei UI", 9);
            try { Icon = Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath); } catch { }
            var title = new Label { Text = service.Identity.AppId + "  ·  当前 " + service.Identity.CurrentVersion, AutoSize = false, Bounds = new Rectangle(24, 20, 465, 30) }; Controls.Add(title);
            state.SetBounds(24, 57, 465, 45); state.Text = "更新源：GitHub / " + service.Identity.Repository; Controls.Add(state);
            notes.SetBounds(24, 109, 462, 95); notes.Multiline = true; notes.ReadOnly = true; notes.ScrollBars = ScrollBars.Vertical; notes.BackColor = Color.FromArgb(29, 30, 36); notes.ForeColor = ForeColor; notes.BorderStyle = BorderStyle.FixedSingle; notes.Text = "检查新版后可下载并在退出程序后自动安装。只替换程序文件，保留个人设置与工具数据。"; Controls.Add(notes);
            automatic.SetBounds(24, 216, 462, 27); automatic.Text = "启动时自动检查（最多每 24 小时一次）"; automatic.Checked = service.Preferences.AutoCheck; Controls.Add(automatic);
            autoInstall.SetBounds(24, 246, 462, 27); autoInstall.Text = "自动下载新版，退出后自动更新（默认关闭）"; autoInstall.Checked = service.Preferences.AutoUpdate; Controls.Add(autoInstall);
            automatic.CheckedChanged += Save; autoInstall.CheckedChanged += Save;
            check.SetBounds(24, 306, 128, 36); check.Text = "检查更新"; Style(check); Controls.Add(check);
            download.SetBounds(275, 306, 210, 36); download.Text = "下载并在退出后更新"; download.Enabled = false; Style(download); download.BackColor = Color.FromArgb(165, 150, 214); download.ForeColor = BackColor; Controls.Add(download);
            check.Click += async delegate {
                SetBusy(true); state.Text = "正在检查 GitHub…";
                try
                {
                    release = await service.Check(false, cancellation.Token);
                    if (IsDisposed) return;
                    bool newer = release.IsNewerThan(service.Identity);
                    state.Text = newer ? "发现新版本 " + release.Version + "，当前 " + service.Identity.CurrentVersion : "当前已是最新版（" + service.Identity.CurrentVersion + "）";
                    notes.Text = release.Notes + "\r\n\r\n" + release.ReleaseUrl;
                    download.Enabled = newer;
                }
                catch (Exception error) { if (!IsDisposed) { state.Text = "无法确认最新版本，请重试或检查网络"; notes.Text = error.Message; release = null; download.Enabled = false; } }
                finally { if (!IsDisposed) SetBusy(false); }
            };
            download.Click += async delegate {
                if (release == null) return;
                SetBusy(true); download.Enabled = false;
                try
                {
                    var progress = new Progress<int>(value => { if (!IsDisposed) state.Text = "正在下载并验证  " + value + "%"; });
                    string plan = await service.Stage(release, progress, cancellation.Token);
                    if (IsDisposed) return;
                    install(plan); pending = true; state.Text = "已准备好更新，目标程序完全退出后自动安装";
                    notes.Text = "请完全退出需要更新的目标程序；工具箱内更新工具时可保持工具箱打开。更新完成后手动重新打开工具。\r\n不会覆盖 data/、tools/、runtime.json 或传感器目录。\r\n更新记录：" + System.IO.Path.Combine(System.IO.Path.GetDirectoryName(plan), "result.txt");
                    check.Enabled = false;
                }
                catch (Exception error) { if (!IsDisposed) { state.Text = "下载或准备更新失败，当前版本未改变"; notes.Text = error.Message; download.Enabled = true; } }
                finally { if (!IsDisposed) { busy = false; automatic.Enabled = autoInstall.Enabled = true; check.Enabled = !pending; download.Enabled = !pending && release != null && release.IsNewerThan(service.Identity); } }
            };
            FormClosing += delegate { if (busy) cancellation.Cancel(); };
            Shown += delegate { check.PerformClick(); };
        }
        private void SetBusy(bool value) { busy = value; check.Enabled = !value; automatic.Enabled = autoInstall.Enabled = !value; }
        private void Save(object sender, EventArgs args)
        {
            try { service.SavePreferences(automatic.Checked, autoInstall.Checked); }
            catch (Exception error) { state.Text = "无法保存更新设置"; notes.Text = error.Message; }
        }
        private static void Style(Button b) { b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Color.FromArgb(57, 59, 70); b.BackColor = Color.FromArgb(35, 36, 43); b.ForeColor = Color.FromArgb(220, 221, 230); }
    }
}
