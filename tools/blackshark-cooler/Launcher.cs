using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Windows.Forms;

class Launcher
{
    [STAThread] static int Main(string[] args)
    {
        bool protocol = Array.IndexOf(args, "--mini-tool") >= 0;
        try
        {
            string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
            if (Array.IndexOf(args, "--check-updates") >= 0 || Array.IndexOf(args, "--update-auto") >= 0)
            {
                int owner = Process.GetCurrentProcess().Id, index = Array.IndexOf(args, "--owner-pid");
                if (index >= 0 && index + 1 < args.Length) owner = Int32.Parse(args[index + 1]);
                return MiniToolbox.Updates.UpdateController.RunStandalone(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update.json"), root, owner, Array.IndexOf(args, "--update-auto") >= 0);
            }
            var config = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root, "runtime.json")));
            string python = config["python"];
            if (!File.Exists(python)) throw new FileNotFoundException("找不到 Python，请重新运行 cooler:build 指定 Python 路径。", python);
            if (protocol)
            {
                var utf8 = new System.Text.UTF8Encoding(false);
                var output = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true };
                var errors = new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true };
                var input = new StreamReader(Console.OpenStandardInput(), utf8);
                var info = new ProcessStartInfo(python, Quote(Path.Combine(root, "src", "protocol.py"))) {
                    WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = new System.Text.UTF8Encoding(false), StandardErrorEncoding = new System.Text.UTF8Encoding(false)
                };
                using (var process = new Process())
                {
                    process.StartInfo = info;
                    process.OutputDataReceived += (s, e) => { if (e.Data != null) output.WriteLine(e.Data); };
                    process.ErrorDataReceived += (s, e) => { if (e.Data != null) errors.WriteLine(e.Data); };
                    process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
                    var buffer = new char[1048577];
                    int count = input.ReadBlock(buffer, 0, buffer.Length);
                    byte[] payload = utf8.GetBytes(buffer, 0, count);
                    process.StandardInput.BaseStream.Write(payload, 0, payload.Length); process.StandardInput.Close();
                    process.WaitForExit(); return process.ExitCode;
                }
            }
            string pythonw = Path.Combine(Path.GetDirectoryName(python), "pythonw.exe");
            if (!File.Exists(pythonw)) pythonw = python;
            bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            string arguments = Quote(Path.Combine(root, "src", "app.py"));
            if (Array.IndexOf(args, "--tray") >= 0) arguments += " --tray";
            var start = new ProcessStartInfo(pythonw, arguments) { WorkingDirectory = root, UseShellExecute = true, WindowStyle = ProcessWindowStyle.Normal };
            if (!admin) start.Verb = "runas";
            Process.Start(start); return 0;
        }
        catch (Exception ex)
        {
            if (protocol) { var writer = new StreamWriter(Console.OpenStandardError(), new System.Text.UTF8Encoding(false)); writer.WriteLine(ex.Message); writer.Flush(); }
            else MessageBox.Show(ex.Message, "黑鲨散热控制 · 启动失败");
            return 1;
        }
    }
    static string Quote(string value) { return "\"" + value.Replace("\"", "\\\"") + "\""; }
}
