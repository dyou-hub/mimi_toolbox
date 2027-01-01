using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using MiniToolbox.Updates;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        string folder = AppDomain.CurrentDomain.BaseDirectory;
        try
        {
            if (Array.IndexOf(args, "--update") >= 0)
                UpdateController.RunStandalone(Path.Combine(folder, "update.json"), folder, 0, false);
            else
                Process.Start(new ProcessStartInfo(Path.Combine(folder, "index.html")) { UseShellExecute = true });
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "拾日");
        }
    }
}
