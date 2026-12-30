using System;
using System.IO;
using System.Text;
using MiniToolbox.Application;

namespace MiniToolbox.Infrastructure
{
    public sealed class LocalFiles : ILocalFiles
    {
        public string FullPath(string path) { if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("路径不能为空"); return Path.GetFullPath(path); }
        public string Parent(string path) { return Path.GetDirectoryName(path); }
        public string ReadManifest(string path)
        {
            if (new FileInfo(path).Length > 1048576) throw new ArgumentException("协议文件不能超过 1 MiB");
            return File.ReadAllText(path, new UTF8Encoding(false, true));
        }
        public void RequireExecutable(string path)
        {
            if (!File.Exists(path) || !String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("请选择存在的 .exe 可执行文件");
        }
        public string Resolve(string root, string value, bool directory)
        {
            if (String.IsNullOrWhiteSpace(value)) throw new ArgumentException("入口路径不能为空");
            bool absolute = Path.IsPathRooted(value);
            if (absolute && !IsFullyQualified(value)) throw new ArgumentException("不允许驱动器相对路径或根相对路径");
            string full = Path.GetFullPath(absolute ? value : Path.Combine(root, value));
            string canonicalRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!absolute && full != canonicalRoot.TrimEnd(Path.DirectorySeparatorChar) && !full.StartsWith(canonicalRoot, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("相对路径不得逃逸工具目录");
            // Reject reparse points along the resolved chain. No implicit junction/symlink traversal.
            string cursor = full;
            while (!String.IsNullOrEmpty(cursor))
            {
                if ((File.Exists(cursor) || Directory.Exists(cursor)) && (File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("入口路径包含符号链接或目录联接");
                string parent = Path.GetDirectoryName(cursor); if (parent == cursor) break; cursor = parent;
            }
            if (directory) { if (!Directory.Exists(full)) throw new DirectoryNotFoundException("工作目录不存在：" + full); }
            else RequireExecutable(full);
            return full;
        }
        private static bool IsFullyQualified(string path) { return path.StartsWith(@"\\") || (path.Length >= 3 && path[1] == ':' && (path[2] == '\\' || path[2] == '/')); }
    }
}
