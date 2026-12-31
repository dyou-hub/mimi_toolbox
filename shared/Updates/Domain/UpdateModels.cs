using System;
using System.Text.RegularExpressions;

namespace MiniToolbox.Updates.Domain
{
    public sealed class UpdateIdentity
    {
        public string AppId { get; private set; }
        public string CurrentVersion { get; private set; }
        public string Repository { get; private set; }
        public string ManifestPath { get; private set; }
        public string Executable { get; private set; }
        public UpdateIdentity(string appId, string version, string repository, string path, string executable)
        {
            if (appId == null || !Regex.IsMatch(appId, "^[a-z][a-z0-9.-]{2,63}$")) throw new ArgumentException("更新应用 ID 无效");
            SemVersion.Parse(version);
            if (repository == null || !Regex.IsMatch(repository, "^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")) throw new ArgumentException("GitHub 仓库无效");
            if (path == null || !Regex.IsMatch(path, "^updates/[a-z0-9.-]+\\.json$")) throw new ArgumentException("更新清单路径无效");
            if (executable == null || !Regex.IsMatch(executable, "^[A-Za-z0-9._/-]+\\.exe$") || executable.StartsWith("/") || Array.IndexOf(executable.Split('/'), "..") >= 0) throw new ArgumentException("更新入口无效");
            AppId = appId; CurrentVersion = version; Repository = repository; ManifestPath = path; Executable = executable;
        }
        public string ManifestUrl { get { return "https://raw.githubusercontent.com/" + Repository + "/main/" + ManifestPath; } }
    }
    public sealed class SemVersion : IComparable<SemVersion>
    {
        private readonly int major, minor, patch;
        private SemVersion(int a, int b, int c) { major = a; minor = b; patch = c; }
        public static SemVersion Parse(string value)
        {
            if (value == null || !Regex.IsMatch(value, "^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)$")) throw new ArgumentException("版本必须为 major.minor.patch 稳定版");
            var parts = value.Split('.'); return new SemVersion(Int32.Parse(parts[0]), Int32.Parse(parts[1]), Int32.Parse(parts[2]));
        }
        public int CompareTo(SemVersion other) { int n = major.CompareTo(other.major); if (n != 0) return n; n = minor.CompareTo(other.minor); return n != 0 ? n : patch.CompareTo(other.patch); }
    }
    public sealed class UpdateRelease
    {
        public string Version { get; private set; }
        public string DownloadUrl { get; private set; }
        public string ReleaseUrl { get; private set; }
        public string Sha256 { get; private set; }
        public long Size { get; private set; }
        public string Notes { get; private set; }
        public UpdateRelease(UpdateIdentity identity, string appId, string version, string download, string release, string sha256, long size, string notes)
        {
            if (identity.AppId != appId) throw new ArgumentException("更新清单属于其他应用"); SemVersion.Parse(version);
            string root = "https://github.com/" + identity.Repository + "/releases/";
            if (!ValidUrl(download, root + "download/") || !download.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || !ValidUrl(release, root + "tag/")) throw new ArgumentException("下载源必须为指定 GitHub 仓库的 Releases");
            if (sha256 == null || !Regex.IsMatch(sha256, "^[a-fA-F0-9]{64}$") || size <= 0 || size > 256L * 1024 * 1024) throw new ArgumentException("更新大小或 SHA-256 无效");
            Version = version; DownloadUrl = download; ReleaseUrl = release; Sha256 = sha256.ToLowerInvariant(); Size = size; Notes = notes ?? "";
        }
        private static bool ValidUrl(string url, string prefix) { Uri uri; return Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == "https" && uri.UserInfo == "" && uri.Query == "" && uri.Fragment == "" && url.StartsWith(prefix, StringComparison.Ordinal); }
        public bool IsNewerThan(UpdateIdentity identity) { return SemVersion.Parse(Version).CompareTo(SemVersion.Parse(identity.CurrentVersion)) > 0; }
    }
    public sealed class UpdatePreferences
    {
        public bool AutoCheck = true;
        public bool AutoUpdate;
        public DateTime LastAttemptUtc = DateTime.MinValue;
        public bool Due(DateTime now) { return AutoCheck && (now - LastAttemptUtc).TotalHours >= 24; }
    }
}
