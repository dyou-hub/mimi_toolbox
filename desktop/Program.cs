using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using MiniToolbox.Application;
using MiniToolbox.Infrastructure;
using MiniToolbox.Presentation;

namespace MiniToolbox
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            using (var mutex = new Mutex(false, @"Local\MiniToolbox.Desktop.v1"))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(0); } catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) { MessageBox.Show("Mini_toolbox 已在运行，请使用现有窗口。", "Mini_toolbox"); return; }
                try
                {
                    System.Windows.Forms.Application.EnableVisualStyles();
                    System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
                    string root = AppDomain.CurrentDomain.BaseDirectory;
                    string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mini_toolbox");
                    if (args.Length == 2 && args[0] == "--data-dir") data = Path.GetFullPath(args[1]);
                    string tools = Path.Combine(root, "tools");
                    if (!Directory.Exists(tools)) { try { Directory.CreateDirectory(tools); } catch { tools = root; } }
                    var manifests = new JsonManifestReader();
                    var service = new ToolboxService(new FileCatalogRepository(Path.Combine(data, "catalog.json"), manifests), manifests, new LocalFiles(), new ProcessExecutor(data));
                    System.Windows.Forms.Application.Run(new MainForm(service, tools));
                }
                catch (Exception ex) { MessageBox.Show("无法启动。登记文件不会被覆盖。\r\n" + ex.Message + "\r\n可检查 %LOCALAPPDATA%\\Mini_toolbox\\catalog.json 及 .bak 备份。", "Mini_toolbox", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
