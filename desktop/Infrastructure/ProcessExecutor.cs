using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MiniToolbox.Application;

namespace MiniToolbox.Infrastructure
{
    public sealed class ProcessExecutor : IToolExecutor
    {
        private readonly string dataDirectory;
        private readonly TimeSpan timeLimit;
        public ProcessExecutor(string dataDirectory) : this(dataDirectory, TimeSpan.FromSeconds(120)) { }
        public ProcessExecutor(string dataDirectory, TimeSpan timeLimit) { if (timeLimit <= TimeSpan.Zero) throw new ArgumentException("Timeout must be positive"); this.dataDirectory = dataDirectory; this.timeLimit = timeLimit; }
        // Windows CommandLineToArgvW/CRT quoting, without a command shell.
        public static string QuoteArgument(string value)
        {
            var result = new StringBuilder("\""); int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { result.Append('\\', slashes * 2 + 1); result.Append(c); }
                else { result.Append('\\', slashes); result.Append(c); }
                slashes = 0;
            }
            result.Append('\\', slashes * 2); result.Append('"'); return result.ToString();
        }
        public Task<LaunchResult> Execute(LaunchRequest request, IProgress<RunUpdate> progress, CancellationToken cancellation)
        {
            if (!request.Tool.Enhanced)
            {
                cancellation.ThrowIfCancellationRequested();
                using (var process = Process.Start(new ProcessStartInfo(request.Executable) { UseShellExecute = false, WorkingDirectory = request.WorkingDirectory }))
                    return Task.FromResult(LaunchResult.Of("started", "已启动进程 PID " + process.Id + "。普通工具独立运行，关闭工具箱不会关闭它。", process.Id));
            }
            return Task.Run(() => ExecuteManaged(request, progress, cancellation));
        }
        private async Task<LaunchResult> ExecuteManaged(LaunchRequest request, IProgress<RunUpdate> progress, CancellationToken cancellation)
        {
            string runId = Guid.NewGuid().ToString("N");
            string outputDir = Path.Combine(dataDirectory, "outputs", runId);
            Directory.CreateDirectory(outputDir);
            var session = new ProtocolSession(runId, outputDir);
            var gate = new object();
            var clock = Stopwatch.StartNew(); long lastUpdate = -100;
            int bytes = 0, pid = 0;
            Action publish = () => { if (progress != null && clock.ElapsedMilliseconds - lastUpdate >= 100) { lastUpdate = clock.ElapsedMilliseconds; progress.Report(new RunUpdate { Text = session.Text, Progress = session.Progress }); } };
            using (var timeout = new CancellationTokenSource(timeLimit))
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, timeout.Token))
            using (var job = new ProcessJob())
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo(request.Executable) {
                    UseShellExecute = false, WorkingDirectory = request.WorkingDirectory,
                    Arguments = String.Join(" ", request.Tool.Spec.Arguments.Select(QuoteArgument)),
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = new UTF8Encoding(false, true), StandardErrorEncoding = new UTF8Encoding(false, true), CreateNoWindow = true
                };
                // Do not pass arbitrary API tokens or development secrets to enhanced tools.
                var allowed = new[] { "PATH", "SYSTEMROOT", "WINDIR", "TEMP", "TMP", "USERPROFILE", "HOMEDRIVE", "HOMEPATH", "APPDATA", "LOCALAPPDATA", "PROGRAMFILES", "PROGRAMFILES(X86)", "PROGRAMDATA", "COMSPEC", "PATHEXT" };
                foreach (string key in process.StartInfo.EnvironmentVariables.Keys.Cast<string>().ToArray())
                    if (!allowed.Contains(key.ToUpperInvariant())) process.StartInfo.EnvironmentVariables.Remove(key);
                try
                {
                    process.Start(); pid = process.Id;
                    try { job.Attach(process); } catch { try { process.Kill(); } catch { } throw; }
                    using (linked.Token.Register(job.Terminate))
                    {
                        Action<int> count = n => { if (Interlocked.Add(ref bytes, n) > 10 * 1024 * 1024) throw new IOException("输出超过 10 MiB，任务已终止"); };
                        Action<string> stdout = line => { if (Encoding.UTF8.GetByteCount(line) > 1048576) throw new IOException("输出行超过 1 MiB"); lock (gate) { session.Accept(line); publish(); } };
                        Action<string> stderr = line => { lock (gate) { session.Append("[stderr] " + line); publish(); } };
                        // A failing drain immediately ends the process group instead of waiting on a blocked pipe.
                        var outputTask = Drain(process.StandardOutput, stdout, count, job);
                        var errorTask = Drain(process.StandardError, stderr, count, job);
                        var payload = new { protocolVersion = "1.0", runId = runId, toolId = request.Tool.Id, parameters = request.Values, context = new { workspaceDir = request.Tool.Location, outputDir = outputDir, locale = "zh-CN" } };
                        byte[] input = new UTF8Encoding(false).GetBytes(JsonManifestReader.Serializer().Serialize(payload) + "\n");
                        await process.StandardInput.BaseStream.WriteAsync(input, 0, input.Length, linked.Token).ConfigureAwait(false);
                        process.StandardInput.Close();
                        await Task.Run(() => process.WaitForExit()).ConfigureAwait(false);
                        job.Terminate(); // Enhanced tools may not leave helper processes behind after the root exits.
                        await Task.WhenAll(outputTask, errorTask).ConfigureAwait(false);
                        linked.Token.ThrowIfCancellationRequested();
                        session.Complete(process.ExitCode);
                        return LaunchResult.Of("succeeded", session.Text, pid);
                    }
                }
                catch (Exception ex)
                {
                    job.Terminate();
                    string status = cancellation.IsCancellationRequested ? "cancelled" : timeout.IsCancellationRequested ? "timed_out" : "failed";
                    return LaunchResult.Of(status, status == "cancelled" ? "任务已取消" : status == "timed_out" ? "运行超过 120 秒，任务已终止" : ex.Message, pid);
                }
            }
        }
        private static async Task Drain(StreamReader reader, Action<string> accept, Action<int> count, ProcessJob job)
        {
            try
            {
                var buffer = new char[2048]; var line = new StringBuilder(); int length;
                while ((length = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                {
                    count(Encoding.UTF8.GetByteCount(buffer, 0, length));
                    for (int i = 0; i < length; i++)
                    {
                        if (buffer[i] == '\n') { accept(line.ToString().TrimEnd('\r')); line.Clear(); }
                        else { line.Append(buffer[i]); if (line.Length > 1048576) throw new IOException("输出行超过限制"); }
                    }
                }
                if (line.Length > 0) accept(line.ToString().TrimEnd('\r'));
            }
            catch { job.Terminate(); throw; }
        }
    }
}
