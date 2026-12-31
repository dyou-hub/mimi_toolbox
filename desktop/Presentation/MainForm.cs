using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using MiniToolbox.Application;
using MiniToolbox.Domain;

namespace MiniToolbox.Presentation
{
    internal sealed class MainForm : Form
    {
        private readonly ToolboxService service;
        private readonly string toolsDirectory;
        private readonly Action<ToolRegistration, IWin32Window> updateTool;
        private readonly ToolList list = new ToolList();
        private readonly Panel sidebar = new Panel(), content = new Panel();
        private readonly FlowLayoutPanel details = new FlowLayoutPanel();
        private readonly Label breadcrumb = Theme.Label("工具", Theme.Muted, 66), count = Theme.Label("工具  0", Theme.Muted, 35);
        private readonly Dictionary<string, Func<object>> editors = new Dictionary<string, Func<object>>();
        private readonly Button launch = Theme.Button("▷  启动工具", true), cancel = Theme.Button("取消运行", false);
        private readonly TextBox output = Theme.Input();
        private readonly Label status = Theme.Label("", Theme.Muted, 26);
        private CancellationTokenSource runCancellation;
        private bool refreshing;
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        public MainForm(ToolboxService service, string toolsDirectory, Action<ToolRegistration, IWin32Window> updateTool = null)
        {
            this.service = service; this.toolsDirectory = toolsDirectory; this.updateTool = updateTool;
            Theme.Configure(this); Text = "Mini_toolbox"; ClientSize = new Size(1080, 710); MinimumSize = new Size(740, 560);
            sidebar.Dock = DockStyle.Left; sidebar.Width = 236; sidebar.BackColor = Theme.Sidebar; sidebar.Padding = new Padding(12, 0, 12, 14); Controls.Add(sidebar);
            var brand = Theme.Label("◇  Mini_toolbox", Theme.Text, 67); brand.Font = Theme.Brand; brand.Dock = DockStyle.Top; brand.Padding = new Padding(10, 22, 0, 0);
            count.Dock = DockStyle.Top; count.Padding = new Padding(11, 7, 0, 0); count.Font = Theme.Small;
            list.Dock = DockStyle.Fill;
            var import = Theme.Button("＋  导入工具", false); import.Dock = DockStyle.Bottom;
            sidebar.Controls.Add(list); sidebar.Controls.Add(count); sidebar.Controls.Add(brand); sidebar.Controls.Add(import);
            content.Dock = DockStyle.Fill; Controls.Add(content); content.BringToFront();
            breadcrumb.Dock = DockStyle.Top; breadcrumb.Padding = new Padding(34, 25, 0, 0); breadcrumb.Font = Theme.Small;
            content.Controls.Add(breadcrumb);
            details.Dock = DockStyle.Fill; details.FlowDirection = FlowDirection.TopDown; details.WrapContents = false; details.AutoScroll = true; details.Padding = new Padding(38, 40, 30, 30);
            content.Controls.Add(details); details.BringToFront();
            output.Multiline = true; output.ReadOnly = true; output.ScrollBars = ScrollBars.Vertical; output.Height = 155; output.Font = new Font("Consolas", 9); output.Visible = false; output.MaxLength = 16384;
            status.Font = Theme.Small; cancel.Visible = false;
            list.SelectedIndexChanged += delegate { if (!refreshing) ShowSelected(); };
            list.MoveRequested += (id, direction) => { try { service.Move(id, direction); RefreshList(SelectedId); } catch (Exception ex) { ShowError(ex); } };
            import.Click += delegate { using (var dialog = new ImportDialog(service, toolsDirectory)) if (dialog.ShowDialog(this) == DialogResult.OK) { RefreshList(dialog.Imported.Id); ShowSelected(); } };
            var menu = new ContextMenuStrip();
            menu.Items.Add("重新读取协议（更新参数与版本）", null, delegate {
                if (SelectedId == null || runCancellation != null) return;
                try { string id = SelectedId; service.ReloadManifest(id); RefreshList(id); ShowSelected(); }
                catch (Exception ex) { ShowError(ex); }
            });
            menu.Items.Add("移除登记（保留工具文件）", null, delegate {
                if (SelectedId == null || runCancellation != null) return;
                if (MessageBox.Show(this, "仅移除工具登记，不删除可执行文件。是否继续？", "移除登记", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                try { service.Remove(SelectedId); RefreshList(null); ShowSelected(); } catch (Exception ex) { ShowError(ex); }
            });
            list.ContextMenuStrip = menu;
            launch.Click += async delegate {
                if (SelectedId == null || runCancellation != null) return;
                try
                {
                    var values = editors.ToDictionary(pair => pair.Key, pair => pair.Value());
                    runCancellation = new CancellationTokenSource(); sidebar.Enabled = false; launch.Enabled = false;
                    foreach (Control control in details.Controls) if (control.Tag as string == "parameter") control.Enabled = false;
                    cancel.Visible = service.Get(SelectedId).Enhanced; output.Visible = true; output.Text = ""; status.Text = "正在启动…";
                    var progress = new Progress<RunUpdate>(update => { if (!IsDisposed && runCancellation != null) { output.Text = update.Text; status.Text = update.Progress.HasValue ? "运行中  " + update.Progress.Value.ToString("P0") : "运行中…"; } });
                    var result = await service.Launch(SelectedId, values, progress, runCancellation.Token);
                    if (!IsDisposed) { output.Text = result.Output; status.Text = result.Status == "started" ? "已启动" : result.Status == "succeeded" ? "运行完成" : result.Status == "cancelled" ? "已取消" : result.Status == "timed_out" ? "已超时" : "运行失败"; }
                }
                catch (Exception ex) { if (!IsDisposed) ShowError(ex); }
                finally
                {
                    if (runCancellation != null) { runCancellation.Dispose(); runCancellation = null; }
                    if (!IsDisposed) { sidebar.Enabled = true; launch.Enabled = true; cancel.Visible = false; foreach (Control control in details.Controls) control.Enabled = true; }
                }
            };
            cancel.Click += delegate { if (runCancellation != null) { status.Text = "正在终止任务…"; runCancellation.Cancel(); } };
            FormClosing += delegate { if (runCancellation != null) runCancellation.Cancel(); };
            details.SizeChanged += delegate { ResizeDetails(); };
            Shown += delegate { int value = 1; try { DwmSetWindowAttribute(Handle, 20, ref value, 4); } catch { } };
            RefreshList(null); ShowSelected();
        }
        private string SelectedId { get { return list.SelectedItem == null ? null : ((ToolRegistration)list.SelectedItem).Id; } }
        private void RefreshList(string selected)
        {
            refreshing = true; list.BeginUpdate(); list.Items.Clear();
            foreach (var tool in service.List()) list.Items.Add(tool);
            int index = -1; for (int i = 0; i < list.Items.Count; i++) if (((ToolRegistration)list.Items[i]).Id == selected) index = i;
            list.SelectedIndex = index >= 0 ? index : list.Items.Count > 0 ? 0 : -1;
            count.Text = "工具  " + list.Items.Count; list.EndUpdate(); refreshing = false;
        }
        private void ResizeDetails()
        {
            int width = Math.Max(240, Math.Min(650, details.ClientSize.Width - details.Padding.Horizontal - 24));
            foreach (Control control in details.Controls)
            {
                control.Width = width;
                if (control.Tag as string == "parameter")
                {
                    var input = control.Controls.Cast<Control>().FirstOrDefault(c => c is TextBox || c is ComboBox);
                    if (input != null) input.Width = width - (control.Controls.OfType<Button>().Any() ? 80 : 4);
                    var browse = control.Controls.OfType<Button>().FirstOrDefault(); if (browse != null) browse.Left = width - 70;
                }
            }
        }
        private void Add(Control control, int marginBottom) { control.Margin = new Padding(0, 0, 0, marginBottom); details.Controls.Add(control); }
        private void ShowSelected()
        {
            details.SuspendLayout();
            // Shared action/output controls are detached; all generated controls are disposed.
            launch.Parent = null; cancel.Parent = null; output.Parent = null; status.Parent = null;
            foreach (Control control in details.Controls.Cast<Control>().ToArray()) control.Dispose();
            details.Controls.Clear(); editors.Clear(); output.Visible = false; output.Text = ""; status.Text = "";
            if (SelectedId == null)
            {
                breadcrumb.Text = "工具";
                var empty = Theme.Label("还没有工具", Theme.Text, 40); empty.Font = Theme.Title; Add(empty, 18);
                Add(Theme.Label("点击左侧「导入工具」，选择 .exe 或 mini-tool.json。", Theme.Muted, 45), 0);
                ResizeDetails(); details.ResumeLayout(); return;
            }
            var tool = service.Get(SelectedId); breadcrumb.Text = tool.Name;
            var title = Theme.Label("◇  " + tool.Name, Theme.Text, 45); title.Font = Theme.Title; Add(title, 4);
            var metadata = Theme.Label(tool.Enhanced ? "协议工具  ·  v" + tool.Spec.Version : "普通工具", Theme.Muted, 25); metadata.Font = Theme.Small; Add(metadata, 16);
            if (tool.Enhanced && tool.Spec.Description != "") Add(Theme.Label(tool.Spec.Description, Theme.Muted, 45), 10);
            var location = Theme.Input(); location.ReadOnly = true; location.Text = tool.Location; location.Height = 30; Add(location, 24);
            if (tool.Enhanced)
            {
                if (tool.Spec.Parameters.Count > 0) Add(Theme.Label("运行参数", Theme.Muted, 25), 8);
                foreach (var parameter in tool.Spec.Parameters) AddParameter(parameter);
            }
            var actions = new FlowLayoutPanel { Height = 46, WrapContents = false };
            actions.Controls.Add(launch); actions.Controls.Add(cancel);
            if (updateTool != null)
            {
                var updates = Theme.Button("检查版本 / 更新", false); updates.Width = 144;
                updates.Click += delegate { try { updateTool(tool, this); } catch (Exception error) { ShowError(error); } };
                actions.Controls.Add(updates);
            }
            Add(actions, 8); cancel.Visible = false;
            Add(status, 8); Add(output, 8);
            ResizeDetails(); details.ResumeLayout();
        }
        private void AddParameter(ParameterSpec p)
        {
            var panel = new Panel { Height = p.Type == "boolean" ? 35 : 74, Tag = "parameter" };
            if (p.Type == "boolean")
            {
                var check = new CheckBox { Text = p.Label, Checked = p.Default is bool && (bool)p.Default, AutoSize = true, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Location = new Point(0, 3) };
                panel.Controls.Add(check); editors[p.Key] = () => check.Checked;
            }
            else
            {
                var label = Theme.Label(p.Label + (p.Required ? " *" : ""), Theme.Muted, 24); label.Dock = DockStyle.Top; panel.Controls.Add(label);
                if (p.Type == "select")
                {
                    var select = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Field, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Top = 31, Width = 500, AccessibleName = p.Label };
                    select.Items.AddRange(p.Options.Cast<object>().ToArray()); select.SelectedItem = p.Default ?? p.Options[0];
                    panel.Controls.Add(select); editors[p.Key] = () => (string)select.SelectedItem;
                }
                else
                {
                    var input = Theme.Input(); input.Text = p.Default == null ? "" : Convert.ToString(p.Default, CultureInfo.InvariantCulture); input.SetBounds(0, 31, 500, 29); input.AccessibleName = p.Label;
                    panel.Controls.Add(input);
                    editors[p.Key] = () => {
                        if (p.Type != "number" || input.Text == "") return (object)input.Text;
                        double n; if (!Double.TryParse(input.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out n)) throw new ArgumentException(p.Label + "必须是数字"); return n;
                    };
                    if (p.Type == "file" || p.Type == "directory")
                    {
                        var browse = Theme.Button("浏览", false); browse.SetBounds(510, 29, 70, 31); panel.Controls.Add(browse);
                        browse.Click += delegate {
                            if (p.Type == "file") { using (var picker = new OpenFileDialog()) if (picker.ShowDialog(this) == DialogResult.OK) input.Text = picker.FileName; }
                            else { using (var picker = new FolderBrowserDialog()) if (picker.ShowDialog(this) == DialogResult.OK) input.Text = picker.SelectedPath; }
                        };
                    }
                }
            }
            Add(panel, 10);
        }
        private void ShowError(Exception error) { status.Text = "操作失败"; output.Visible = true; output.Text = error.Message; }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { launch.Dispose(); cancel.Dispose(); output.Font.Dispose(); output.Dispose(); status.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
