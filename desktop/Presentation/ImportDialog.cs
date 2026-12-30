using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MiniToolbox.Application;
using MiniToolbox.Domain;

namespace MiniToolbox.Presentation
{
    internal sealed class ImportDialog : Form
    {
        public ToolRegistration Imported { get; private set; }
        private readonly ToolboxService service;
        private readonly TextBox path = Theme.Input(), name = Theme.Input();
        private readonly Label message = Theme.Label("支持 tools/ 或任意外部目录。只登记，不复制或执行文件。", Theme.Muted, 90);
        public ImportDialog(ToolboxService service, string toolsDirectory)
        {
            this.service = service; Theme.Configure(this); Text = "导入工具"; ClientSize = new Size(490, 355); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            var label = Theme.Label("选择 .exe 或 mini-tool.json", Theme.Muted, 25); label.SetBounds(24, 25, 430, 25); Controls.Add(label);
            path.SetBounds(24, 58, 340, 28); path.ReadOnly = true; path.AccessibleName = "工具文件路径"; Controls.Add(path);
            var browse = Theme.Button("浏览…", false); browse.SetBounds(375, 54, 90, 34); Controls.Add(browse);
            var nameLabel = Theme.Label("工具名称", Theme.Muted, 25); nameLabel.SetBounds(24, 110, 440, 25); Controls.Add(nameLabel);
            name.SetBounds(24, 140, 440, 28); name.AccessibleName = "工具名称"; Controls.Add(name);
            message.SetBounds(24, 187, 440, 90); Controls.Add(message);
            var cancel = Theme.Button("取消", false); cancel.SetBounds(254, 297, 94, 36); cancel.DialogResult = DialogResult.Cancel; Controls.Add(cancel); CancelButton = cancel;
            var import = Theme.Button("导入工具", true); import.SetBounds(359, 297, 105, 36); Controls.Add(import); AcceptButton = import;
            browse.Click += delegate {
                using (var picker = new OpenFileDialog { Filter = "支持的工具 (*.exe;mini-tool.json)|*.exe;mini-tool.json|可执行程序 (*.exe)|*.exe|协议声明 (mini-tool.json)|mini-tool.json", InitialDirectory = toolsDirectory, CheckFileExists = true })
                {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    path.Text = picker.FileName; bool enhanced = Path.GetExtension(path.Text).Equals(".json", StringComparison.OrdinalIgnoreCase); name.ReadOnly = enhanced;
                    try
                    {
                        if (enhanced)
                        {
                            var spec = service.PreviewManifest(path.Text); name.Text = spec.Name;
                            message.Text = "协议工具 · " + spec.Version + "\r\n请求能力：" + (spec.Capabilities.Count == 0 ? "未声明" : String.Join(", ", spec.Capabilities)) + "\r\n能力声明不构成系统沙箱，请仅启动可信程序。";
                        }
                        else { name.Text = Path.GetFileNameWithoutExtension(path.Text); message.Text = "普通工具，无需符合协议。启动后独立运行。"; }
                    }
                    catch (Exception ex) { name.Clear(); message.Text = ex.Message; }
                }
            };
            import.Click += delegate {
                try
                {
                    if (String.IsNullOrWhiteSpace(path.Text)) throw new ArgumentException("请先选择工具文件");
                    Imported = Path.GetExtension(path.Text).Equals(".json", StringComparison.OrdinalIgnoreCase) ? service.ImportManifest(path.Text) : service.ImportExecutable(name.Text, path.Text);
                    DialogResult = DialogResult.OK; Close();
                }
                catch (Exception ex) { message.Text = ex.Message; }
            };
        }
    }
}
