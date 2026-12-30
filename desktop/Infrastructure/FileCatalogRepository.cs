using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MiniToolbox.Application;
using MiniToolbox.Domain;

namespace MiniToolbox.Infrastructure
{
    public sealed class FileCatalogRepository : ICatalogRepository
    {
        private readonly string path;
        private readonly IManifestReader manifests;
        public FileCatalogRepository(string path, IManifestReader manifests) { this.path = path; this.manifests = manifests; }
        public ToolCatalog Load()
        {
            if (!File.Exists(path)) return new ToolCatalog(new ToolRegistration[0]);
            if (new FileInfo(path).Length > 8 * 1024 * 1024) throw new IOException("登记文件过大，无法加载");
            var serializer = JsonManifestReader.Serializer(); serializer.MaxJsonLength = 8 * 1024 * 1024;
            var obj = JsonManifestReader.Object(serializer.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)));
            if (!obj.ContainsKey("version") || Convert.ToInt32(obj["version"]) != 1) throw new IOException("不支持的登记版本");
            var items = new List<ToolRegistration>();
            foreach (var row in JsonManifestReader.Array(obj, "tools"))
            {
                var record = JsonManifestReader.Object(row);
                string snapshot = JsonManifestReader.Text(record, "manifest", "");
                var spec = snapshot == "" ? null : manifests.Parse(snapshot);
                items.Add(new ToolRegistration(JsonManifestReader.Text(record, "id", null), JsonManifestReader.Text(record, "name", null), JsonManifestReader.Text(record, "location", null), JsonManifestReader.Text(record, "manifestPath", ""), snapshot, spec));
            }
            return new ToolCatalog(items);
        }
        public void Save(ToolCatalog catalog)
        {
            var tools = new List<object>();
            foreach (var t in catalog.Items) tools.Add(new { id = t.Id, name = t.Name, location = t.Location, manifestPath = t.ManifestPath ?? "", manifest = t.ManifestSnapshot ?? "" });
            var serializer = JsonManifestReader.Serializer(); serializer.MaxJsonLength = 8 * 1024 * 1024;
            string json = serializer.Serialize(new { version = 1, tools = tools });
            if (Encoding.UTF8.GetByteCount(json) > 8 * 1024 * 1024) throw new IOException("登记数据超过 8 MiB 限制");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                { byte[] bytes = new UTF8Encoding(false).GetBytes(json); stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                if (File.Exists(path)) File.Replace(temporary, path, path + ".bak"); else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
