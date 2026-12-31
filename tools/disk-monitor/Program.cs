using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MiniToolbox.Presentation;

namespace DiskMonitor
{
    internal sealed class MonitorForm : Form
    {
        private readonly MonitorService service = new MonitorService();
        private readonly ComboBox scope = new ComboBox(), filter = new ComboBox(), category = new ComboBox();
        private readonly TextBox disks = Theme.Input();
        private readonly FlowLayoutPanel driveChoices = new FlowLayoutPanel();
        private readonly Dictionary<string, CheckBox> driveChecks = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
        private readonly Button selectAll = Theme.Button("全选", false), selectNone = Theme.Button("全不选", false), reloadDrives = Theme.Button("刷新磁盘", false);
        private bool loadingDrives, loadedDrives;
        private readonly TextBox search = Theme.Input(), detail = Theme.Input();
        private readonly Label summary = Theme.Label("", Theme.Text, 64), health = Theme.Label("", Theme.Muted, 46);
        private readonly DataGridView grid = new DataGridView();
        private readonly Button start = Theme.Button("开始监控", true);
        private readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer { Interval = 1000 };
        private string folder;
        private FileRecord[] visible = new FileRecord[0];
        private FileRecord[] displayed = new FileRecord[0];
        private string signature = "";
        public MonitorForm()
        {
            Theme.Configure(this); Text = "全盘文件监控 · Mini_toolbox Demo"; ClientSize = new Size(1320, 860); MinimumSize = new Size(1180, 740);
            MiniToolbox.Updates.UpdateController.Attach(this, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update.json"), AppDomain.CurrentDomain.BaseDirectory, true);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(28, 20, 28, 18), ColumnCount = 1, RowCount = 10 };
            foreach (int height in new[] { 44, 34, 54, 48, 68, 66, 48 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48)); Controls.Add(layout);
            var title = Theme.Label("◉  全盘文件监控", Theme.Text, 44); title.Font = Theme.Title; title.Dock = DockStyle.Fill; layout.Controls.Add(title);
            var subtitle = Theme.Label("同时监听各盘：浏览器下载、QQ 文件、落盘截图、开发依赖及其他写入。场景为规则线索，不代表已识别写入程序。", Theme.Muted, 30); subtitle.Dock = DockStyle.Fill; layout.Controls.Add(subtitle);
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 5, 0, 0) };
            StyleCombo(scope, 270); scope.AccessibleName = "监控范围"; scope.Items.AddRange(new object[] { "所有磁盘（自动发现与接入）", "自选磁盘（可多选）", "选择文件夹…" }); scope.SelectedIndex = 1;
            var choose = Theme.Button("选择文件夹", false); var demo = Theme.Button("运行演示", false);
            toolbar.Controls.AddRange(new Control[] { scope, choose, start, demo }); layout.Controls.Add(toolbar);
            var driveRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            driveRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); driveRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270));
            driveChoices.Dock = DockStyle.Fill; driveChoices.WrapContents = false; driveChoices.AutoScroll = true; driveChoices.AccessibleName = "勾选需要监控的磁盘"; driveChoices.Padding = new Padding(0, 7, 0, 0);
            var driveActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            selectAll.Width = 72; selectNone.Width = 82; reloadDrives.Width = 98;
            driveActions.Controls.AddRange(new Control[] { selectAll, selectNone, reloadDrives }); driveRow.Controls.Add(driveChoices, 0, 0); driveRow.Controls.Add(driveActions, 1, 0); layout.Controls.Add(driveRow);
            disks.Multiline = true; disks.ReadOnly = true; disks.Dock = DockStyle.Fill; disks.ScrollBars = ScrollBars.Vertical; disks.AccessibleName = "各磁盘监听状态"; layout.Controls.Add(disks);
            summary.Font = new Font("Microsoft YaHei UI", 14); summary.Dock = DockStyle.Fill; summary.Padding = new Padding(0, 18, 0, 0); layout.Controls.Add(summary);
            var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            search.Width = 240; search.Height = 30; search.AccessibleName = "搜索文件名或路径";
            StyleCombo(category, 190); category.AccessibleName = "场景筛选"; category.Items.AddRange(new object[] { "全部场景", "浏览器 / 下载目录", "QQ / 聊天文件", "截图 / 屏幕捕获", "开发环境 / 依赖", "其他互联网文件", "临时文件", "其他写入" }); category.SelectedIndex = 0;
            StyleCombo(filter, 170); filter.AccessibleName = "状态或来源筛选"; filter.Items.AddRange(new object[] { "全部状态 / 来源", "有互联网标记", "疑似下载 / 临时文件", "写入中", "已稳定", "已移除" }); filter.SelectedIndex = 0;
            var export = Theme.Button("导出 CSV", false); var clear = Theme.Button("清空记录", false);
            var hint = Theme.Label("搜索", Theme.Muted, 30); hint.Width = 44; hint.Padding = new Padding(0, 6, 0, 0);
            filters.Controls.AddRange(new Control[] { hint, search, category, filter, export, clear }); layout.Controls.Add(filters);
            grid.Dock = DockStyle.Fill; grid.BackgroundColor = Theme.Sidebar; grid.BorderStyle = BorderStyle.None; grid.ReadOnly = true; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false; grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false; grid.MultiSelect = false; grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill; grid.EnableHeadersVisualStyles = false;
            grid.DefaultCellStyle.BackColor = Theme.Sidebar; grid.DefaultCellStyle.ForeColor = Theme.Text; grid.DefaultCellStyle.SelectionBackColor = Theme.Selected; grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Field; grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted; grid.ColumnHeadersHeight = 36; grid.RowTemplate.Height = 35; grid.GridColor = Theme.Line;
            string[] names = { "发现时间", "文件名", "大小", "状态", "场景线索", "来源标记", "保存位置" };
            foreach (string name in names) grid.Columns.Add(name, name);
            float[] weights = { 70, 155, 65, 80, 145, 125, 240 }; for (int i = 0; i < weights.Length; i++) { grid.Columns[i].FillWeight = weights[i]; grid.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable; }
            grid.VirtualMode = true;
            grid.CellValueNeeded += (s, e) => {
                if (e.RowIndex < 0 || e.RowIndex >= displayed.Length) return;
                var r = displayed[e.RowIndex];
                switch (e.ColumnIndex) { case 0: e.Value = r.Seen.ToString("HH:mm:ss"); break; case 1: e.Value = Path.GetFileName(r.Path); break; case 2: e.Value = FormatSize(r.Size); break; case 3: e.Value = r.Status; break; case 4: e.Value = r.Category; break; case 5: e.Value = r.Source; break; case 6: e.Value = Path.GetDirectoryName(r.Path); break; }
            };
            grid.CellFormatting += (s, e) => {
                if (e.RowIndex < 0 || e.RowIndex >= displayed.Length) return;
                var r = displayed[e.RowIndex];
                if (e.ColumnIndex == 3 && r.Status == "写入中") e.CellStyle.ForeColor = Color.FromArgb(218, 181, 111);
                if (e.ColumnIndex == 5 && r.Internet) e.CellStyle.ForeColor = Color.FromArgb(146, 185, 165);
            };
            layout.Controls.Add(grid);
            detail.Multiline = true; detail.ReadOnly = true; detail.Dock = DockStyle.Fill; detail.Margin = new Padding(0, 12, 0, 0); detail.ScrollBars = ScrollBars.Vertical; detail.Text = "选中文件查看完整路径与来源；双击记录可在资源管理器中定位。"; layout.Controls.Add(detail);
            health.Dock = DockStyle.Fill; health.Font = Theme.Small; layout.Controls.Add(health);
            start.Click += delegate { if (service.Running) { service.Stop(); start.Text = "开始监控"; scope.Enabled = true; UpdateDriveControls(); } else Begin(); Render(); };
            choose.Click += delegate { PickFolder(); };
            scope.SelectedIndexChanged += delegate { UpdateDriveControls(); if (scope.SelectedIndex == 2 && folder == null) PickFolder(); };
            selectAll.Click += delegate { foreach (var check in driveChecks.Values) check.Checked = true; };
            selectNone.Click += delegate { foreach (var check in driveChecks.Values) check.Checked = false; };
            reloadDrives.Click += async delegate { await LoadDrives(); };
            Shown += async delegate { await LoadDrives(); };
            search.TextChanged += delegate { signature = ""; Render(); }; filter.SelectedIndexChanged += delegate { signature = ""; Render(); };
            category.SelectedIndexChanged += delegate { signature = ""; Render(); };
            clear.Click += delegate { service.Clear(); signature = ""; Render(); };
            export.Click += delegate { using (var dialog = new SaveFileDialog { Filter = "CSV 文件|*.csv", FileName = "磁盘监控-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv" }) if (dialog.ShowDialog(this) == DialogResult.OK) { try { File.WriteAllText(dialog.FileName, MonitorService.Csv(visible), new UTF8Encoding(true)); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "导出失败"); } } };
            grid.SelectionChanged += delegate { ShowDetail(); }; grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Locate(); };
            var menu = new ContextMenuStrip(); menu.Items.Add("在资源管理器中定位", null, delegate { Locate(); }); menu.Items.Add("复制完整路径", null, delegate { var r = Selected(); if (r != null) { try { Clipboard.SetText(r.Path); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } } }); grid.ContextMenuStrip = menu;
            demo.Click += async delegate { demo.Enabled = false; start.Enabled = false; choose.Enabled = false; try { await Demo(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "演示失败"); } finally { if (!IsDisposed) { demo.Enabled = true; start.Enabled = true; choose.Enabled = true; } } };
            refresh.Tick += delegate { Render(); }; refresh.Start(); FormClosed += delegate { refresh.Dispose(); service.Dispose(); };
            Render();
        }
        private static void StyleCombo(ComboBox box, int width) { box.Width = width; box.DropDownStyle = ComboBoxStyle.DropDownList; box.BackColor = Theme.Field; box.ForeColor = Theme.Text; box.FlatStyle = FlatStyle.Flat; }
        private void UpdateDriveControls()
        {
            bool editable = !service.Running && !loadingDrives;
            driveChoices.Enabled = editable && scope.SelectedIndex == 1; selectAll.Enabled = selectNone.Enabled = driveChoices.Enabled; reloadDrives.Enabled = editable;
        }
        private async Task LoadDrives()
        {
            if (loadingDrives || service.Running) return;
            loadingDrives = true; start.Enabled = false; scope.Enabled = false; UpdateDriveControls();
            try
            {
                string[] roots = await Task.Run(() => MonitorService.LocalRoots());
                if (IsDisposed) return;
                var selected = new HashSet<string>(driveChecks.Where(p => p.Value.Checked).Select(p => p.Key), StringComparer.OrdinalIgnoreCase);
                string[] choices = roots.Concat(driveChecks.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(r => r).ToArray();
                driveChoices.SuspendLayout(); foreach (var check in driveChecks.Values) check.Dispose(); driveChecks.Clear(); driveChoices.Controls.Clear();
                foreach (string root in choices)
                {
                    var check = new CheckBox { Text = root, AccessibleName = "监控 " + root, Checked = !loadedDrives || selected.Contains(root), AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(3, 0, 22, 0), FlatStyle = FlatStyle.Flat };
                    driveChecks.Add(root, check); driveChoices.Controls.Add(check);
                }
                loadedDrives = true; driveChoices.ResumeLayout();
            }
            catch (Exception ex) { if (!IsDisposed) MessageBox.Show(this, ex.Message, "读取磁盘列表失败"); }
            finally { loadingDrives = false; if (!IsDisposed) { start.Enabled = true; scope.Enabled = !service.Running; UpdateDriveControls(); } }
        }
        private void PickFolder()
        {
            if (service.Running) { MessageBox.Show(this, "请先停止监控，再切换监控范围。"); return; }
            using (var dialog = new FolderBrowserDialog { Description = "选择监控目录（包括子目录）", ShowNewFolderButton = false })
            { if (dialog.ShowDialog(this) == DialogResult.OK) { folder = dialog.SelectedPath; scope.Items[2] = folder; scope.SelectedIndex = 2; } else if (folder == null) scope.SelectedIndex = 1; }
        }
        private void Begin()
        {
            try
            {
                if (scope.SelectedIndex == 0) service.StartAll();
                else if (scope.SelectedIndex == 1)
                {
                    string[] selected = driveChecks.Where(p => p.Value.Checked).Select(p => p.Key).ToArray();
                    if (selected.Length == 0) { MessageBox.Show(this, "请至少勾选一个磁盘，例如 C:\\ 或 D:\\。", "选择监控磁盘"); return; }
                    service.Start(selected);
                }
                else service.Start(new[] { folder });
                start.Text = service.Running ? "停止监控" : "开始监控"; scope.Enabled = !service.Running; UpdateDriveControls();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "监控启动失败"); }
        }
        private FileRecord Selected() { int row = grid.SelectedRows.Count == 0 ? -1 : grid.SelectedRows[0].Index; return row < 0 || row >= displayed.Length ? null : displayed[row]; }
        private void ShowDetail()
        {
            var r = Selected(); if (r == null) return;
            detail.Text = r.Path + Environment.NewLine + "场景：" + r.Category + " · " + r.Evidence + Environment.NewLine + "来源：" + r.Source + (r.Url.Length == 0 ? " · 未取得来源地址" : " · " + r.Url) + "；已稳定 ≠ 应用已完成。";
        }
        private void Locate()
        {
            var r = Selected(); if (r == null) return;
            try { if (!File.Exists(r.Path)) { MessageBox.Show(this, "文件已移动或移除，无法定位。"); return; } Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + r.Path + "\"") { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "定位失败"); }
        }
        private static string FormatSize(long bytes) { return bytes < 0 ? "—" : bytes >= 1048576 ? (bytes / 1048576d).ToString("0.0") + " MB" : bytes >= 1024 ? (bytes / 1024d).ToString("0.0") + " KB" : bytes + " B"; }
        private void Render()
        {
            var all = service.Snapshot(); string query = search.Text.Trim(); int type = filter.SelectedIndex;
            visible = all.Where(r => (query.Length == 0 || r.Path.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) && (category.SelectedIndex == 0 || r.Category == (string)category.SelectedItem) && (type == 0 || type == 1 && r.Internet || type == 2 && r.Source.StartsWith("疑似") || type >= 3 && r.Status == (string)filter.SelectedItem)).ToArray();
            string diskText = String.Join(Environment.NewLine, service.RootStates()); if (diskText.Length == 0) diskText = "尚未接入磁盘。点击开始后，同时监听所有可接入的固定盘、移动盘及映射网络盘。"; if (disks.Text != diskText) disks.Text = diskText;
            summary.Text = all.Length + "  个记录     /     " + all.Count(r => r.Status == "写入中") + "  写入中     /     " + all.Count(r => r.Internet) + "  有互联网标记     /     " + FormatSize(all.Where(r => r.Size > 0).Sum(r => r.Size));
            health.Text = (service.Running ? "● 监控中 · " + service.RootCount + " 个路径    " : "○ 未监控    ") + service.Health + "\n本次会话最多保留 " + MonitorService.Capacity + " 条；已淘汰 " + service.Evicted + " 条。当前显示 " + visible.Length + " 条。";
            string next = String.Join("|", visible.Select(r => r.Id + ":" + r.Path + ":" + r.Size + ":" + r.Status + ":" + r.Source + ":" + r.Category + ":" + r.Url));
            if (next == signature) return; signature = next; var selected = Selected(); long selectedId = selected == null ? -1 : selected.Id;
            int scroll = grid.FirstDisplayedScrollingRowIndex;
            grid.SuspendLayout(); displayed = visible; grid.RowCount = displayed.Length;
            grid.ClearSelection(); int selectedRow = Array.FindIndex(displayed, r => r.Id == selectedId); if (selectedRow >= 0) grid.Rows[selectedRow].Selected = true;
            if (scroll >= 0 && scroll < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = scroll;
            if (Selected() == null) detail.Text = "选中文件查看完整路径与来源；双击记录可在资源管理器中定位。";
            grid.ResumeLayout(); grid.Invalidate(); ShowDetail();
        }
        private async Task Demo()
        {
            // Real filesystem operations, confined to a new demo directory; no network requests.
            if (!service.Running)
            {
                folder = Path.Combine(Path.GetTempPath(), "MiniToolbox-DiskMonitor-Demo-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(folder); scope.Items[2] = folder; scope.SelectedIndex = 2; Begin();
                if (!service.Running) return;
            }
            if (scope.SelectedIndex != 2) { MessageBox.Show(this, "演示需要专用文件夹。请停止当前监控后点击“运行演示”，将自动创建临时演示目录。"); return; }
            string demoFolder = Path.Combine(folder, "monitor-demo-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(demoFolder);
            await Task.Delay(500);
            string temp = Path.Combine(demoFolder, "示例安装包.zip.crdownload");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            { byte[] block = new byte[65536]; for (int i = 0; i < 8; i++) { await stream.WriteAsync(block, 0, block.Length); await stream.FlushAsync(); await Task.Delay(450); } }
            string final = Path.Combine(demoFolder, "示例安装包.zip"); File.Move(temp, final);
            try { MonitorService.WriteDemoZone(final); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            File.WriteAllText(Path.Combine(demoFolder, "本地笔记.txt"), "本地新建文件，来源应为未知。演示安装包只是占位数据。", Encoding.UTF8);
            string removed = Path.Combine(demoFolder, "即将移除.tmp"); File.WriteAllText(removed, "demo"); await Task.Delay(1200); File.Delete(removed);
            foreach (string relative in new[] { "Downloads\\浏览器文件.zip", "Tencent Files\\10000\\FileRecv\\QQ接收文件.pdf", "Pictures\\Screenshots\\屏幕截图-demo.png", ".cache\\pip\\依赖包.whl", "project\\node_modules\\demo\\index.js" })
            { string path = Path.Combine(demoFolder, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, "演示占位数据，不是实际下载或图片。", Encoding.UTF8); }
        }
    }
    internal static class Program
    {
        [STAThread] private static void Main() { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new MonitorForm()); }
    }
}
