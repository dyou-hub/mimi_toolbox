using System;
using System.IO;
using System.Linq;

namespace DiskMonitor
{
    public static class SourceHints
    {
        public static void Classify(FileRecord record)
        {
            string path = record.Path.Replace('/', '\\').ToLowerInvariant();
            string name = Path.GetFileName(path), ext = Path.GetExtension(path);
            record.Category = "其他写入"; record.Evidence = "没有匹配到场景规则；保留记录，不能据此判断写入程序。";
            if (HasSegment(path, "filerecv", "qqfile_recv", "qqfiles", "tencent files", "nt_qq", "qqnt"))
            { record.Category = "QQ / 聊天文件"; record.Evidence = "路径命中 QQ 常见存储目录；可能是接收文件、图片或缓存，未验证写入进程。"; }
            else if (new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp" }.Contains(ext) &&
                (HasSegment(path, "screenshots", "screen captures", "截图", "屏幕截图") || new[] { "screenshot", "screen shot", "屏幕截图", "截图", "snipaste", "qq截图", "微信截图" }.Any(n => name.StartsWith(n, StringComparison.OrdinalIgnoreCase))))
            { record.Category = "截图 / 屏幕捕获"; record.Evidence = "图片扩展名与截图文件名或目录匹配；只记录已保存到磁盘的图片。"; }
            else if (HasSegment(path, ".npm", "npm-cache", "_cacache", "pip", "conda", "pkgs", "site-packages", "node_modules", ".nuget", ".m2", ".gradle", ".cargo", "gomodcache") || path.Contains("\\go\\pkg\\mod\\") || path.Contains("\\uv\\cache\\") || path.Contains("\\.cache\\uv\\"))
            { record.Category = "开发环境 / 依赖"; record.Evidence = "路径命中包管理器缓存或依赖目录；包含下载、解压和安装生成的文件，未验证联网行为。"; }
            else if (ext == ".crdownload" || ext == ".download" || HasSegment(path, "downloads", "下载"))
            { record.Category = "浏览器 / 下载目录"; record.Evidence = "命中下载临时后缀或常见下载目录；也可能是其他软件或手动保存的文件。"; }
            else if (record.Internet)
            { record.Category = "其他互联网文件"; record.Evidence = "文件带 Windows 互联网来源标记，无法确认由哪个应用创建。"; }
            else if (ext == ".part" || ext == ".partial" || ext == ".tmp")
            { record.Category = "临时文件"; record.Evidence = "临时扩展名线索，可能来自下载或普通应用写入。"; }
        }
        private static bool HasSegment(string path, params string[] segments)
        {
            return segments.Any(segment => ("\\" + path.TrimStart('\\')).Contains("\\" + segment + "\\"));
        }
    }
}
