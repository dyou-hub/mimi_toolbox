using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MiniToolbox.Application;

namespace MiniToolbox.Infrastructure
{
    // One process run, bounded retained text. JSONL is never interpreted as commands or markup.
    public sealed class ProtocolSession
    {
        private readonly string runId, outputDir;
        private readonly StringBuilder text = new StringBuilder();
        private bool terminal, error;
        private double lastProgress;
        public double? Progress { get; private set; }
        public ProtocolSession(string runId, string outputDir) { this.runId = runId; this.outputDir = outputDir; }
        public string Text { get { return text.ToString(); } }
        public void Append(string message)
        {
            const int limit = 16384;
            if (message.Length > limit) message = message.Substring(message.Length - limit);
            text.AppendLine(message);
            if (text.Length > limit) text.Remove(0, text.Length - limit);
        }
        public void Accept(string line)
        {
            if (String.IsNullOrWhiteSpace(line)) throw new InvalidDataException("stdout 包含空协议行");
            var obj = JsonManifestReader.Object(JsonManifestReader.Serializer().DeserializeObject(line));
            if (JsonManifestReader.Text(obj, "runId", null) != runId) throw new InvalidDataException("事件 runId 不匹配");
            string type = JsonManifestReader.Text(obj, "type", null);
            if (type == "ready")
            { if (JsonManifestReader.Text(obj, "protocolVersion", null) != "1.0") throw new InvalidDataException("ready 版本不匹配"); }
            else if (type == "log")
            {
                string level = JsonManifestReader.Text(obj, "level", null);
                if (level != "debug" && level != "info" && level != "warn" && level != "error") throw new InvalidDataException("log level 无效");
                Append("[" + level + "] " + JsonManifestReader.Text(obj, "message", null));
            }
            else if (type == "progress")
            {
                object raw; if (!obj.TryGetValue("value", out raw) || !(raw is int || raw is long || raw is decimal || raw is double)) throw new InvalidDataException("进度不是数值");
                double value = Convert.ToDouble(raw);
                if (Double.IsNaN(value) || Double.IsInfinity(value) || value < lastProgress || value > 1) throw new InvalidDataException("进度范围或顺序无效");
                lastProgress = value; Progress = value;
            }
            else if (type == "result" || type == "error")
            {
                if (terminal) throw new InvalidDataException("终态事件重复或冲突");
                terminal = true; error = type == "error";
                if (error) Append(JsonManifestReader.Text(obj, "code", null) + ": " + JsonManifestReader.Text(obj, "message", null));
                else
                {
                    foreach (var raw in JsonManifestReader.Array(obj, "artifacts"))
                    {
                        var artifact = JsonManifestReader.Object(raw);
                        string relative = JsonManifestReader.Text(artifact, "path", null);
                        if (String.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.IndexOf(':') >= 0) throw new InvalidDataException("产物路径必须为相对路径");
                        string root = Path.GetFullPath(outputDir).TrimEnd('\\') + "\\";
                        string full = Path.GetFullPath(Path.Combine(root, relative));
                        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("产物路径逃逸");
                        for (string cursor = full; !String.IsNullOrEmpty(cursor); cursor = Path.GetDirectoryName(cursor))
                            if ((File.Exists(cursor) || Directory.Exists(cursor)) && (File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("产物包含链接路径");
                    }
                    Append(line);
                }
            }
            // Unknown extension events are ignored, after validating the run identity.
        }
        public void Complete(int exitCode)
        {
            if (exitCode != 0) throw new InvalidDataException("工具退出码：" + exitCode + "\r\n" + Text);
            if (!terminal || error) throw new InvalidDataException(error ? Text : "进程退出但缺少 result 终态事件");
        }
    }
}
