using System;
using System.IO;
using MiniToolbox.Updates.Infrastructure;

internal static class UpdateHost
{
    [STAThread] private static int Main(string[] args)
    {
        if (args.Length != 1) return 2;
        try { UpdateInstaller.ApplyPlan(Path.GetFullPath(args[0]), true); return 0; }
        catch (Exception error)
        {
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0])), "result.txt"), "更新失败：" + error.Message); } catch { }
            return 1;
        }
    }
}
