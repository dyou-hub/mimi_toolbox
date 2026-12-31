using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniToolbox.Domain;

namespace MiniToolbox.Application
{
    public sealed class ToolboxService
    {
        private readonly ICatalogRepository repository;
        private readonly IManifestReader manifests;
        private readonly ILocalFiles files;
        private readonly IToolExecutor executor;
        private ToolCatalog catalog;
        public ToolboxService(ICatalogRepository repository, IManifestReader manifests, ILocalFiles files, IToolExecutor executor)
        { this.repository = repository; this.manifests = manifests; this.files = files; this.executor = executor; catalog = repository.Load(); }
        public IList<ToolRegistration> List() { return catalog.Items; }
        public ToolRegistration Get(string id) { return catalog.Get(id); }
        public ToolSpec PreviewManifest(string path) { return manifests.Parse(files.ReadManifest(files.FullPath(path))); }
        private void Change(Action<ToolCatalog> change)
        {
            // Persist a candidate before publishing it, so failed writes do not mutate live state.
            var candidate = new ToolCatalog(catalog.Items); change(candidate); repository.Save(candidate); catalog = candidate;
        }
        public ToolRegistration ImportExecutable(string name, string path)
        {
            string full = files.FullPath(path); files.RequireExecutable(full);
            var tool = new ToolRegistration(Guid.NewGuid().ToString("N"), name, full, null, null, null);
            Change(c => c.Add(tool)); return tool;
        }
        public ToolRegistration ImportManifest(string path)
        {
            path = files.FullPath(path);
            string text = files.ReadManifest(path); var spec = manifests.Parse(text); string root = files.Parent(path);
            files.Resolve(root, spec.Command, false); files.Resolve(root, spec.WorkingDirectory, true);
            var tool = new ToolRegistration(spec.Id, spec.Name, root, path, text, spec);
            Change(c => c.Add(tool)); return tool;
        }
        public void Move(string id, int direction) { Change(c => c.Move(id, direction)); }
        public void Remove(string id) { Change(c => c.Remove(id)); }
        public ToolRegistration ReloadManifest(string id)
        {
            var tool = catalog.Get(id);
            if (!tool.Enhanced) throw new InvalidOperationException("普通工具无需重新读取协议");
            string text = files.ReadManifest(tool.ManifestPath); var spec = manifests.Parse(text);
            if (spec.Id != tool.Id) throw new InvalidOperationException("工具 ID 已变化，请重新导入");
            files.Resolve(tool.Location,spec.Command,false); files.Resolve(tool.Location,spec.WorkingDirectory,true);
            var updated = new ToolRegistration(spec.Id,spec.Name,tool.Location,tool.ManifestPath,text,spec);
            Change(c => c.Replace(updated)); return updated;
        }
        public ToolUpdateTarget PrepareUpdate(string id)
        {
            var tool = catalog.Get(id);
            string executable = tool.Location;
            if (tool.Enhanced)
            {
                if (files.ReadManifest(tool.ManifestPath) != tool.ManifestSnapshot) throw new InvalidOperationException("协议已变化，请重新导入后检查更新");
                executable = files.Resolve(tool.Location, tool.Spec.Command, false);
            }
            files.RequireExecutable(executable);
            return new ToolUpdateTarget { Executable = executable, ManifestPath = tool.ManifestPath };
        }
        public Task<LaunchResult> Launch(string id, IDictionary<string, object> values, IProgress<RunUpdate> progress, CancellationToken cancellation)
        {
            var tool = catalog.Get(id);
            string executable = tool.Location, cwd = files.Parent(tool.Location);
            var normalized = new Dictionary<string, object>();
            if (tool.Enhanced)
            {
                if (files.ReadManifest(tool.ManifestPath) != tool.ManifestSnapshot) throw new InvalidOperationException("协议文件已变化，请移除登记后重新导入");
                foreach (var p in tool.Spec.Parameters)
                {
                    object value; values.TryGetValue(p.Key, out value); p.Validate(value);
                    if (value != null && (!(value is string) || (string)value != "")) normalized.Add(p.Key, value);
                }
                executable = files.Resolve(tool.Location, tool.Spec.Command, false);
                cwd = files.Resolve(tool.Location, tool.Spec.WorkingDirectory, true);
            }
            files.RequireExecutable(executable);
            return executor.Execute(new LaunchRequest { Tool = tool, Executable = executable, WorkingDirectory = cwd, Values = normalized }, progress, cancellation);
        }
    }
}
