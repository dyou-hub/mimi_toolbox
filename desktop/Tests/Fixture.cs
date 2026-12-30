using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using MiniToolbox.Infrastructure;

internal static class Fixture
{
    public static void Main(string[] args)
    {
        if (args.Length == 0) { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ordinary-started.txt"), "started"); return; }
        Console.InputEncoding = new UTF8Encoding(false); Console.OutputEncoding = new UTF8Encoding(false);
        var serializer = new BoundedJson();
        var request = (Dictionary<string, object>)serializer.DeserializeObject(Console.ReadLine());
        string run = (string)request["runId"], mode = args[0];
        if (mode == "sleep") { Thread.Sleep(10000); return; }
        if (mode == "malformed") { Console.WriteLine("not-json"); return; }
        if (mode == "oversized") { Console.Write(new string('x', 1048580)); return; }
        if (mode == "missing") return;
        if (mode == "wrong-run") run = "wrong";
        if (mode == "error") { Console.WriteLine(serializer.Serialize(new { type = "error", runId = run, code = "TEST", message = "expected" })); return; }
        Console.WriteLine(serializer.Serialize(new { type = "ready", runId = run, protocolVersion = "1.0" }));
        Console.WriteLine(serializer.Serialize(new { type = "log", runId = run, level = "info", message = "中文与空格参数 ✓" }));
        Console.WriteLine(serializer.Serialize(new { type = "progress", runId = run, value = 1.0 }));
        Console.WriteLine(serializer.Serialize(new { type = "result", runId = run, data = new { received = request["parameters"], arguments = args } }));
        if (mode == "duplicate") Console.WriteLine(serializer.Serialize(new { type = "result", runId = run }));
        if (mode == "nonzero") Environment.Exit(7);
    }
}
