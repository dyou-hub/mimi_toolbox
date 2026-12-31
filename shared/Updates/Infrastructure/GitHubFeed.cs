using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MiniToolbox.Updates.Application;
using MiniToolbox.Updates.Domain;

namespace MiniToolbox.Updates.Infrastructure
{
    public sealed class GitHubFeed : IUpdateFeed
    {
        public async Task<UpdateRelease> Read(UpdateIdentity identity, CancellationToken cancellation)
        {
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, deadline.Token))
            using (var memory = new MemoryStream())
            {
                await Download(identity.ManifestUrl, memory, 65536, null, linked.Token).ConfigureAwait(false);
                return Parse(identity, new UTF8Encoding(false, true).GetString(memory.ToArray()));
            }
        }
        public static UpdateRelease Parse(UpdateIdentity identity, string json)
        {
            var obj = JsonObject(new BoundedJson { MaxJsonLength = 65536 }.DeserializeObject(json));
            if (!obj.ContainsKey("schemaVersion") || !(obj["schemaVersion"] is int) || (int)obj["schemaVersion"] != 1) throw new InvalidDataException("不支持的更新清单");
            object size; if (!obj.TryGetValue("sizeBytes", out size) || !(size is int || size is long)) throw new InvalidDataException("更新大小无效");
            return new UpdateRelease(identity, Text(obj, "appId"), Text(obj, "version"), Text(obj, "downloadUrl"), Text(obj, "releaseUrl"), Text(obj, "sha256"), Convert.ToInt64(size), obj.ContainsKey("notes") ? Text(obj, "notes") : "");
        }
        public static IDictionary<string, object> JsonObject(object value) { var obj = value as IDictionary<string, object>; if (obj == null) throw new InvalidDataException("需要 JSON 对象"); return obj; }
        public static string Text(IDictionary<string, object> obj, string key) { object value; if (!obj.TryGetValue(key, out value) || !(value is string)) throw new InvalidDataException("缺少文本字段：" + key); return (string)value; }
        public static async Task Download(string url, Stream destination, long limit, IProgress<int> progress, CancellationToken cancellation)
        {
            using (var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, deadline.Token))
            {
            cancellation = linked.Token;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            for (int redirects = 0; redirects <= 5; redirects++)
            {
                var uri = new Uri(url);
                string host = uri.DnsSafeHost;
                if (uri.Scheme != "https" || uri.UserInfo != "" || (host != "github.com" && host != "raw.githubusercontent.com" && host != "release-assets.githubusercontent.com" && host != "objects.githubusercontent.com")) throw new InvalidDataException("只允许 GitHub HTTPS 更新源");
                var request = (HttpWebRequest)WebRequest.Create(uri); request.AllowAutoRedirect = false; request.Timeout = 15000; request.ReadWriteTimeout = 15000; request.UserAgent = "MiniToolbox-Updater/1.0"; request.AutomaticDecompression = DecompressionMethods.None;
                using (cancellation.Register(request.Abort))
                using (var response = (HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false))
                {
                    if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400) { url = new Uri(uri, response.Headers["Location"]).AbsoluteUri; continue; }
                    if (response.ContentLength > limit) throw new InvalidDataException("更新响应超过大小限制");
                    using (var source = response.GetResponseStream())
                    {
                        var buffer = new byte[32768]; long total = 0; int count, previous = -1;
                        while ((count = await source.ReadAsync(buffer, 0, buffer.Length, cancellation).ConfigureAwait(false)) > 0)
                        {
                            total += count; if (total > limit) throw new InvalidDataException("下载超过大小限制");
                            await destination.WriteAsync(buffer, 0, count, cancellation).ConfigureAwait(false);
                            if (progress != null && response.ContentLength > 0) { int percent = (int)(total * 100 / response.ContentLength); if (percent != previous) { previous = percent; progress.Report(percent); } }
                        }
                    }
                    return;
                }
            }
            throw new InvalidDataException("GitHub 重定向次数过多");
            }
        }
    }
    public sealed class FileUpdateSettings : IUpdateSettings
    {
        private readonly string path;
        public FileUpdateSettings(string path) { this.path = path; }
        public UpdatePreferences Load()
        {
            if (!File.Exists(path)) return new UpdatePreferences();
            try
            {
            if (new FileInfo(path).Length > 16384) throw new InvalidDataException("更新设置过大");
            var obj = GitHubFeed.JsonObject(new BoundedJson().DeserializeObject(File.ReadAllText(path, Encoding.UTF8)));
            var value = new UpdatePreferences(); object raw;
            if (obj.TryGetValue("autoCheck", out raw) && raw is bool) value.AutoCheck = (bool)raw;
            if (obj.TryGetValue("autoUpdate", out raw) && raw is bool) value.AutoUpdate = (bool)raw;
            if (obj.TryGetValue("lastAttemptUtc", out raw) && raw is string) { DateTime date; if (DateTime.TryParse((string)raw, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out date)) value.LastAttemptUtc = date.ToUniversalTime(); }
            return value;
            }
            catch { return new UpdatePreferences { AutoCheck = false, AutoUpdate = false }; }
        }
        public void Save(UpdatePreferences value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, new BoundedJson().Serialize(new { autoCheck = value.AutoCheck, autoUpdate = value.AutoUpdate, lastAttemptUtc = value.LastAttemptUtc.ToString("o") }), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
        }
    }
}
