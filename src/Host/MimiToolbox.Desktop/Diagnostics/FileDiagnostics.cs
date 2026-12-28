using System.IO;

namespace MimiToolbox.Desktop.Diagnostics;

public sealed class FileDiagnostics(string dataDirectory)
{
    private readonly object _gate = new();
    public void Write(Exception exception)
    {
        try
        {
            lock (_gate)
            {
                var directory = Path.Combine(dataDirectory, "logs");
                Directory.CreateDirectory(directory);
                File.AppendAllText(Path.Combine(directory, $"desktop-{DateTime.Today:yyyy-MM-dd}.log"), $"[{DateTimeOffset.Now:O}] {exception}\n\n");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
