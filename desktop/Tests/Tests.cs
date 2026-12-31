using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MiniToolbox.Application;
using MiniToolbox.Domain;
using MiniToolbox.Infrastructure;

internal static class Tests
{
    private static int passed;
    private static string root, fixture;
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Throws(Action action) { try { action(); } catch { return; } throw new Exception("Expected validation failure"); }
    private static void Test(string name, Action body) { body(); passed++; Console.WriteLine("PASS " + name); }
    private static ToolRegistration Ordinary(string id) { return new ToolRegistration(id, id, fixture + id, null, null, null); }
    private sealed class MemoryRepository : ICatalogRepository
    {
        public ToolCatalog Catalog = new ToolCatalog(new ToolRegistration[0]); public bool Fail;
        public ToolCatalog Load() { return Catalog; }
        public void Save(ToolCatalog catalog) { if (Fail) throw new IOException("disk failure"); Catalog = catalog; }
    }
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--prepare-update-ui")
        {
            string profile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"update-ui-profile"); Directory.CreateDirectory(profile);
            string project = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..",".."));
            var reader = new JsonManifestReader(); var svc = new ToolboxService(new FileCatalogRepository(Path.Combine(profile,"catalog.json"),reader),reader,new LocalFiles(),new ProcessExecutor(profile));
            if (svc.List().Count == 0)
            {
                svc.ImportExecutable("近桌 NearDesk",Path.Combine(project,"tools/lan-desk/bin/NearDesk.exe"));
                svc.ImportExecutable("磁盘监控",Path.Combine(project,"tools/disk-monitor/bin/DiskMonitor.exe"));
                svc.ImportExecutable("黑鲨散热控制",Path.Combine(project,"tools/blackshark-cooler/bin/BlackSharkCooler.exe"));
            }
            Console.WriteLine(profile); return 0;
        }
        if (args.Length == 1 && args[0] == "--prepare-ui")
        {
            string profile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui-test-profile"); Directory.CreateDirectory(profile);
            string manifest = Path.Combine(profile, "mini-tool.json");
            var data = new { protocolVersion = "1.0", id = "test.desktop-ui", name = "协议测试工具", version = "1.0.0", description = "仅用于桌面验收，不包含在发布包中。", entry = new { type = "executable", command = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixture.exe"), args = new[] { "ok" }, cwd = "." }, parameters = new object[] { new { key = "message", label = "文本参数", type = "string", @default = "中文测试", required = true }, new { key = "quality", label = "数值参数", type = "number", @default = 85 }, new { key = "flag", label = "开关参数", type = "boolean", @default = false } } };
            File.WriteAllText(manifest, new BoundedJson().Serialize(data), new System.Text.UTF8Encoding(false));
            var reader = new JsonManifestReader(); var svc = new ToolboxService(new FileCatalogRepository(Path.Combine(profile, "catalog.json"), reader), reader, new LocalFiles(), new ProcessExecutor(profile));
            if (svc.List().Count == 0) svc.ImportManifest(manifest);
            Console.WriteLine(profile); return 0;
        }
        root = Path.Combine(Path.GetTempPath(), "MiniToolbox-Tests-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        fixture = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixture.exe");
        try
        {
            Test("bounded JSON codec roundtrips and rejects invalid grammar", () => {
                var json = new BoundedJson();
                var value = (Dictionary<string, object>)json.DeserializeObject("{\"a\":[true,false,null,0,1.25,-2e3],\"text\":\"中文\\n\\uD83D\\uDE00\"}");
                Check(json.Serialize(json.DeserializeObject(json.Serialize(value))) == json.Serialize(value), "JSON roundtrip");
                foreach (string invalid in new[] { "{\"x\":1,\"x\":2}", "[1,]", "01", "1.", "--1", "true false", "\"\\q\"", "[", "1e9999" }) Throws(() => json.DeserializeObject(invalid));
                json.RecursionLimit = 2; Throws(() => json.DeserializeObject("[[[[]]]]"));
                json.MaxJsonLength = 3; Throws(() => json.DeserializeObject("false"));
            });
            Test("catalog ordering, duplicate IDs and boundaries", () => {
                var c = new ToolCatalog(new[] { Ordinary("a"), Ordinary("b"), Ordinary("c") });
                c.Move("b", -1); Check(c.Items[0].Id == "b", "move up"); c.Move("b", -1); Check(c.Items[0].Id == "b", "boundary");
                c.Move("a", 1); Check(c.Items[2].Id == "a", "move down"); Throws(() => c.Add(Ordinary("a"))); Throws(() => c.Move("x", 1));
            });
            Test("parameter types, false/zero and duplicate keys", () => {
                new ParameterSpec("n", "number", "number", true, 0, null).Validate(0);
                new ParameterSpec("b", "boolean", "boolean", true, false, null).Validate(false);
                Throws(() => new ParameterSpec("n", "n", "number", true, "bad", null));
                Throws(() => new ParameterSpec("n", "n", "number", false, Double.NaN, null));
                Throws(() => new ParameterSpec("f", "f", "select", false, "jpg", new[] { "png" }));
            });
            Test("manifest version, defaults and malformed arrays rejected", () => {
                var r = new JsonManifestReader();
                Throws(() => r.Parse("{}"));
                Throws(() => r.Parse("{\"protocolVersion\":\"2.0\"}"));
                Throws(() => r.Parse("{\"protocolVersion\":\"1.0\",\"entry\":{\"type\":\"executable\",\"command\":\"tool.exe\"},\"id\":\"abc\",\"name\":\"x\",\"version\":\"1\",\"parameters\":[{\"key\":\"a\",\"label\":\"a\",\"type\":\"number\",\"default\":null}]}"));
            });
            Test("relative paths cannot escape, executable and working directory checked", () => {
                var files = new LocalFiles(); Throws(() => files.Resolve(root, "../tool.exe", false));
                Throws(() => files.Resolve(root, "missing", true)); Throws(() => files.RequireExecutable(Path.Combine(root, "text.txt")));
                Check(files.Resolve(root, fixture, false) == fixture, "external absolute exe allowed");
            });
            Test("atomic catalog persistence and backup", () => {
                var repo = new FileCatalogRepository(Path.Combine(root, "catalog.json"), new JsonManifestReader());
                var catalog = new ToolCatalog(new[] { Ordinary("a"), Ordinary("b") }); repo.Save(catalog);
                catalog.Move("b", -1); repo.Save(catalog);
                Check(repo.Load().Items[0].Id == "b", "reload preserves order"); Check(File.Exists(Path.Combine(root, "catalog.json.bak")), "backup missing");
            });
            Test("failed persistence does not publish mutations", () => {
                var repo = new MemoryRepository(); var service = new ToolboxService(repo, new JsonManifestReader(), new LocalFiles(), new ProcessExecutor(root));
                service.ImportExecutable("fixture", fixture); repo.Fail = true;
                Throws(() => service.Remove(service.List()[0].Id)); Check(service.List().Count == 1, "mutation leaked");
            });
            Test("toolbox update preparation validates executable and manifest snapshot",()=>{
                var reader=new JsonManifestReader();var svc=new ToolboxService(new MemoryRepository(),reader,new LocalFiles(),new ProcessExecutor(root));
                var plain=svc.ImportExecutable("updatable fixture",fixture);Check(svc.PrepareUpdate(plain.Id).Executable==fixture,"wrong update target");
                string manifest=Path.Combine(root,"update-test.json");
                File.WriteAllText(manifest,new BoundedJson().Serialize(new{protocolVersion="1.0",id="test.update-target",name="Target",version="1.0.0",entry=new{type="executable",command=fixture,cwd="."}}));
                var enhanced=svc.ImportManifest(manifest);Check(svc.PrepareUpdate(enhanced.Id).ManifestPath==manifest,"manifest path missing");
                File.AppendAllText(manifest," ");Throws(()=>svc.PrepareUpdate(enhanced.Id));
                svc.ReloadManifest(enhanced.Id);Check(svc.PrepareUpdate(enhanced.Id).ManifestPath==manifest,"updated manifest was not reloaded");
                Check(svc.List()[1].Id==enhanced.Id,"reload changed tool order");
            });
            Test("real protocol process receives Unicode and safely quoted arguments", () => {
                var result = Run("ok", new[] { "with space", "quote\"inside", "ends\\", "中文" }, CancellationToken.None, TimeSpan.FromSeconds(10));
                Check(result.Status == "succeeded", result.Output); Check(result.Output.Contains("中文") && result.Output.Contains("with space") && result.Output.Contains("quote\\\"inside"), "roundtrip mismatch");
            });
            foreach (string kind in new[] { "malformed", "missing", "error", "wrong-run", "duplicate", "nonzero", "oversized" })
            {
                string captured = kind;
                Test("real protocol failure: " + kind, () => Check(Run(captured, new string[0], CancellationToken.None, TimeSpan.FromSeconds(10)).Status == "failed", captured));
            }
            Test("timeout kills managed process", () => Check(Run("sleep", new string[0], CancellationToken.None, TimeSpan.FromMilliseconds(250)).Status == "timed_out", "timeout"));
            Test("cancellation kills managed process", () => { using (var c = new CancellationTokenSource(250)) Check(Run("sleep", new string[0], c.Token, TimeSpan.FromSeconds(10)).Status == "cancelled", "cancel"); });
            Test("artifact traversal and duplicate terminals rejected", () => {
                var session = new ProtocolSession("r", root);
                Throws(() => session.Accept("{\"type\":\"result\",\"runId\":\"r\",\"artifacts\":[{\"path\":\"../escape.txt\"}]}"));
                var second = new ProtocolSession("r", root); second.Accept("{\"type\":\"result\",\"runId\":\"r\"}"); Throws(() => second.Accept("{\"type\":\"error\",\"runId\":\"r\",\"code\":\"E\",\"message\":\"bad\"}"));
            });
            Test("ordinary exe starts without protocol and returns immediately", () => {
                string marker = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ordinary-started.txt"); if (File.Exists(marker)) File.Delete(marker);
                var tool = new ToolRegistration("plain", "plain", fixture, null, null, null);
                var result = new ProcessExecutor(root).Execute(new LaunchRequest { Tool = tool, Executable = fixture, WorkingDirectory = root, Values = new Dictionary<string, object>() }, null, CancellationToken.None).GetAwaiter().GetResult();
                Check(result.Status == "started", "ordinary status");
                for (int i = 0; i < 50 && !File.Exists(marker); i++) Thread.Sleep(20);
                Check(File.Exists(marker), "ordinary executable did not run"); File.Delete(marker);
            });
            Console.WriteLine("Desktop tests passed: " + passed); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
    private static LaunchResult Run(string mode, string[] args, CancellationToken cancellation, TimeSpan timeout)
    {
        var spec = new ToolSpec("test.fixture", "Fixture", "1.0", "", fixture, ".", new[] { mode }.Concat(args), new ParameterSpec[0], new string[0]);
        var tool = new ToolRegistration(spec.Id, spec.Name, root, "", "", spec);
        return new ProcessExecutor(root, timeout).Execute(new LaunchRequest { Tool = tool, Executable = fixture, WorkingDirectory = root, Values = new Dictionary<string, object> { { "message", "中文" } } }, null, cancellation).GetAwaiter().GetResult();
    }
}
