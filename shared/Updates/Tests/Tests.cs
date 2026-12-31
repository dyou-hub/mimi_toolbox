using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MiniToolbox.Updates.Application;
using MiniToolbox.Updates.Domain;
using MiniToolbox.Updates.Infrastructure;
using MiniToolbox.Updates;

internal static class UpdateTests
{
    static int count;
    static string root;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    static void Reject(Action action) { try { action(); } catch { return; } throw new Exception("Expected rejection"); }
    static void Test(string name, Action body) { body(); count++; Console.WriteLine("PASS " + name); }
    static UpdateIdentity Identity() { return new UpdateIdentity("test.app", "1.0.0", "dyou-hub/mimi_toolbox", "updates/test.app.json", "app.exe"); }
    static UpdateRelease Release() { return new UpdateRelease(Identity(), "test.app", "1.1.0", "https://github.com/dyou-hub/mimi_toolbox/releases/download/v1/test.zip", "https://github.com/dyou-hub/mimi_toolbox/releases/tag/v1", new string('a', 64), 100, "notes"); }
    sealed class Settings : IUpdateSettings { public UpdatePreferences Value = new UpdatePreferences(); public UpdatePreferences Load() { return Value; } public void Save(UpdatePreferences value) { Value = value; } }
    sealed class Feed : IUpdateFeed { public int Calls; public bool Fail; public Task<UpdateRelease> Read(UpdateIdentity identity, CancellationToken token) { Calls++; if (Fail) throw new IOException("offline"); return Task.FromResult(Release()); } }
    sealed class Installer : IUpdateInstaller { public Task<string> Stage(UpdateIdentity i, UpdateRelease r, IProgress<int> p, CancellationToken c) { return Task.FromResult("plan.json"); } }
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--owner-probe") { Thread.Sleep(1000); return 0; }
        root = Path.Combine(Path.GetTempPath(), "MiniToolbox-UpdateTests-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            if (args.Length == 1 && args[0] == "--github-smoke")
            {
                string[] ids={"mini-toolbox","neardesk","disk-monitor","blackshark-cooler"};
                string[] executables={"Mini_toolbox.exe","NearDesk.exe","DiskMonitor.exe","bin/BlackSharkCooler.exe"};
                for(int i=0;i<ids.Length;i++)
                {
                    var identity=new UpdateIdentity(ids[i],"0.0.0","dyou-hub/mimi_toolbox","updates/"+ids[i]+".json",executables[i]);
                    var release=new GitHubFeed().Read(identity,CancellationToken.None).GetAwaiter().GetResult();
                    Check(release.IsNewerThan(identity),"version check failed");
                    string target=NewDir(),state=NewDir();
                    var installer=new UpdateInstaller(target,AppDomain.CurrentDomain.BaseDirectory,state,Process.GetCurrentProcess().Id);
                    string plan=installer.Stage(identity,release,null,CancellationToken.None).GetAwaiter().GetResult();
                    UpdateInstaller.ApplyPlan(plan,false);
                    Check(File.Exists(Path.Combine(target,executables[i])),"missing installed executable");
                    Console.WriteLine("LIVE PASS "+ids[i]+" "+release.Version+": public GitHub check, download, SHA-256, extraction and isolated install");
                }
                return 0;
            }
            Test("strict semantic versions compare numerically", () => { Check(SemVersion.Parse("1.10.0").CompareTo(SemVersion.Parse("1.9.9")) > 0, "lexical ordering bug"); Reject(() => SemVersion.Parse("01.0.0")); Reject(() => SemVersion.Parse("1.0.0-beta")); });
            Test("release identity, hash and repository constrained", () => {
                Check(Release().IsNewerThan(Identity()), "new version missing");
                Reject(() => new UpdateRelease(Identity(), "other.app", "1.1.0", Release().DownloadUrl, Release().ReleaseUrl, new string('a',64), 100, ""));
                Reject(() => new UpdateRelease(Identity(), "test.app", "1.1.0", "https://evil.example/file.zip", Release().ReleaseUrl, new string('a',64),100,""));
                Reject(() => new UpdateRelease(Identity(), "test.app", "1.1.0", Release().DownloadUrl, Release().ReleaseUrl,"bad",100,""));
            });
            Test("unknown or invalid feed cannot report latest", () => { Reject(() => GitHubFeed.Parse(Identity(),"{}")); Reject(() => GitHubFeed.Parse(Identity(),"{\"schemaVersion\":2}")); });
            Test("automatic checking is due once daily and install is opt-in", () => {
                var settings = new Settings(); var feed = new Feed(); var app = new UpdateService(Identity(),feed,settings,new Installer());
                Check(!app.Preferences.AutoUpdate && app.Preferences.AutoCheck,"defaults");
                app.Check(true,CancellationToken.None).GetAwaiter().GetResult(); Check(feed.Calls==1,"first automatic check");
                Check(app.Check(true,CancellationToken.None).GetAwaiter().GetResult()==null && feed.Calls==1,"unnecessary polling");
                app.Check(false,CancellationToken.None).GetAwaiter().GetResult(); Check(feed.Calls==2,"manual check should bypass interval");
                feed.Fail=true; Reject(()=>app.Check(false,CancellationToken.None).GetAwaiter().GetResult());
            });
            Test("preferences persist and remain independent per application", () => {
                var first=new FileUpdateSettings(Path.Combine(root,"first/settings.json")); first.Save(new UpdatePreferences { AutoCheck=false, AutoUpdate=true, LastAttemptUtc=DateTime.UtcNow });
                Check(!first.Load().AutoCheck && first.Load().AutoUpdate,"saved preferences"); Check(!new FileUpdateSettings(Path.Combine(root,"second/settings.json")).Load().AutoUpdate,"cross-app preference leak");
                File.WriteAllText(Path.Combine(root,"first/settings.json"),"{corrupted");Check(!first.Load().AutoCheck && !first.Load().AutoUpdate,"corrupted prefs should disable automatic updates without blocking app");
            });
            Test("toolbox resolves declared sidecar updates and rejects other executables",()=>{
                string dir=NewDir();string exe=Path.Combine(dir,"app.exe");File.WriteAllText(exe,"fixture");
                File.WriteAllText(Path.Combine(dir,"update.json"),new BoundedJson().Serialize(new{provider="github",appId="test.app",version="1.0.0",repository="dyou-hub/mimi_toolbox",manifestPath="updates/test.app.json",executable="app.exe"}));
                Check(UpdateController.ForTool(exe,null)!=null,"valid tool updater missing");
                Reject(()=>UpdateController.ForTool(Path.Combine(dir,"other.exe"),null));
            });
            Test("toolbox supports shared manifest metadata without a sidecar",()=>{
                string dir=NewDir();string exe=Path.Combine(dir,"app.exe");File.WriteAllText(exe,"fixture");string manifest=Path.Combine(dir,"mini-tool.json");
                File.WriteAllText(manifest,new BoundedJson().Serialize(new{updates=new{provider="github",appId="test.app",currentVersion="1.0.0",repository="dyou-hub/mimi_toolbox",manifestPath="updates/test.app.json",mode="shared"}}));
                Check(UpdateController.ForTool(exe,manifest)!=null,"shared declaration not supported");
                Reject(()=>UpdateController.ForTool(Path.Combine(root,"outside.exe"),manifest));
            });
            Test("safe extraction rejects traversal, user data and ambiguous paths",()=>{
                foreach(string value in new[]{"../evil.exe","/evil.exe","C:/evil.exe","dir\\evil.exe","dir/../evil.exe","dir/file.","dir//file"}) Reject(()=>UpdateInstaller.SafePath(root,value));
                Check(UpdateInstaller.Protected("data/password.dat") && UpdateInstaller.Protected("tools/mytool.exe") && UpdateInstaller.Protected("runtime.json") && UpdateInstaller.Protected("bin/sensors/reader.exe"),"user data not protected");
            });
            Test("verified package applies only declared files and preserves user data",()=>{
                string target=NewDir(),stage=NewDir(); File.WriteAllText(Path.Combine(target,"app.exe"),"old"); Directory.CreateDirectory(Path.Combine(target,"data")); File.WriteAllText(Path.Combine(target,"data/settings.json"),"keep");
                string plan=Package(stage,target,new Dictionary<string,string>{{"app.exe","new"},{"info.txt","release"}});
                UpdateInstaller.ApplyPlan(plan,false); Check(File.ReadAllText(Path.Combine(target,"app.exe"))=="new","not updated"); Check(File.ReadAllText(Path.Combine(target,"data/settings.json"))=="keep","settings overwritten");
            });
            Test("tampered archive fails before modifying install",()=>{
                string target=NewDir(),stage=NewDir();File.WriteAllText(Path.Combine(target,"app.exe"),"old");string plan=Package(stage,target,new Dictionary<string,string>{{"app.exe","new"}});
                using(var file=new FileStream(Path.Combine(stage,"update.zip"),FileMode.Append))file.WriteByte(1);
                Reject(()=>UpdateInstaller.ApplyPlan(plan,false));Check(File.ReadAllText(Path.Combine(target,"app.exe"))=="old","tampering changed target");
            });
            Test("locked destination causes rollback of earlier replacements",()=>{
                string target=NewDir(),stage=NewDir();File.WriteAllText(Path.Combine(target,"app.exe"),"old");File.WriteAllText(Path.Combine(target,"blocked.txt"),"locked");string plan=Package(stage,target,new Dictionary<string,string>{{"app.exe","new"},{"blocked.txt","new"}});
                using(var locked=new FileStream(Path.Combine(target,"blocked.txt"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))Reject(()=>UpdateInstaller.ApplyPlan(plan,false));
                Check(File.ReadAllText(Path.Combine(target,"app.exe"))=="old","rollback failed");
            });
            Test("update helper waits for owner exit before replacing files",()=>{
                string target=NewDir(),stage=NewDir();File.WriteAllText(Path.Combine(target,"app.exe"),"old");string plan=Package(stage,target,new Dictionary<string,string>{{"app.exe","new"}});
                using(var owner=Process.Start(new ProcessStartInfo(typeof(UpdateTests).Assembly.Location,"--owner-probe"){UseShellExecute=false,CreateNoWindow=true}))
                {
                    var json=new BoundedJson();var data=GitHubFeed.JsonObject(json.DeserializeObject(File.ReadAllText(plan)));data["ownerPid"]=owner.Id;data["ownerStartUtc"]=owner.StartTime.ToUniversalTime().ToString("o");File.WriteAllText(plan,json.Serialize(data));
                    string helper=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MiniToolbox.UpdateHost.exe");
                    using(var updater=Process.Start(new ProcessStartInfo(helper,"\""+plan+"\""){UseShellExecute=false,CreateNoWindow=true}))
                    { Thread.Sleep(150);Check(File.ReadAllText(Path.Combine(target,"app.exe"))=="old","updated live owner");Check(updater.WaitForExit(10000),"helper timed out");Check(updater.ExitCode==0,"helper failure"); }
                }
                Check(File.ReadAllText(Path.Combine(target,"app.exe"))=="new","helper did not apply");
            });
            Test("host-managed updates wait for a Python-style GUI PID record",()=>{
                string target=NewDir(),stage=NewDir();Directory.CreateDirectory(Path.Combine(target,"data"));File.WriteAllText(Path.Combine(target,"app.exe"),"old");string plan=Package(stage,target,new Dictionary<string,string>{{"app.exe","new"}});
                using(var owner=Process.Start(new ProcessStartInfo(typeof(UpdateTests).Assembly.Location,"--owner-probe"){UseShellExecute=false,CreateNoWindow=true}))
                {
                    var json=new BoundedJson();File.WriteAllText(Path.Combine(target,"data/gui-process.json"),json.Serialize(new{pid=owner.Id,createdFileTime=owner.StartTime.ToUniversalTime().ToFileTimeUtc().ToString()}));
                    var data=GitHubFeed.JsonObject(json.DeserializeObject(File.ReadAllText(plan)));data["ownerPidFile"]="data/gui-process.json";File.WriteAllText(plan,json.Serialize(data));
                    using(var updater=Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MiniToolbox.UpdateHost.exe"),"\""+plan+"\""){UseShellExecute=false,CreateNoWindow=true}))
                    {Thread.Sleep(150);Check(File.ReadAllText(Path.Combine(target,"app.exe"))=="old","live GUI updated");Check(updater.WaitForExit(10000) && updater.ExitCode==0,"GUI wait failed");}
                }
                Check(File.ReadAllText(Path.Combine(target,"app.exe"))=="new","host update did not apply");
            });
            Console.WriteLine("Update tests passed: "+count); return 0;
        }
        catch(Exception error){Console.Error.WriteLine(error);return 1;}
        finally{try{Directory.Delete(root,true);}catch{}}
    }
    static string NewDir(){string dir=Path.Combine(root,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);return dir;}
    static string Package(string stage,string target,Dictionary<string,string> content)
    {
        var hashes=new Dictionary<string,string>();string zipPath=Path.Combine(stage,"update.zip");
        using(var zip=ZipFile.Open(zipPath,ZipArchiveMode.Create))
        {
            foreach(var pair in content)
            {
                string temporary=Path.Combine(stage,Guid.NewGuid().ToString("N"));File.WriteAllText(temporary,pair.Value,new UTF8Encoding(false));hashes.Add(pair.Key,UpdateInstaller.Hash(temporary));
                zip.CreateEntryFromFile(temporary,pair.Key);File.Delete(temporary);
            }
            using(var writer=new StreamWriter(zip.CreateEntry("update-package.json").Open(),new UTF8Encoding(false))) writer.Write(new BoundedJson().Serialize(new{schemaVersion=1,appId="test.app",version="1.1.0",executable="app.exe",files=hashes}));
        }
        string plan=Path.Combine(stage,"plan.json");File.WriteAllText(plan,new BoundedJson().Serialize(new{schemaVersion=1,appId="test.app",version="1.1.0",executable="app.exe",target=target,archive=zipPath,sha256=UpdateInstaller.Hash(zipPath),ownerPid=0,ownerStartUtc=""}));return plan;
    }
}
