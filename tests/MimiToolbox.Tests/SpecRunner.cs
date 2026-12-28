namespace MimiToolbox.Tests;

internal sealed class SpecRunner(string root)
{
    public string Root { get; } = root;
    private int _passed;
    private int _failed;

    public async Task TestAsync(string name, Func<Task> body)
    {
        try { await body(); _passed++; Console.WriteLine($"PASS  {name}"); }
        catch (Exception exception) { _failed++; Console.WriteLine($"FAIL  {name}\n      {exception}"); }
    }

    public string NewDataDirectory()
    {
        var directory = Path.Combine(Root, "artifacts", "verification", $"测试 data {Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    public int Complete()
    {
        Console.WriteLine($"\n{_passed} passed; {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected <{expected}>; actual <{actual}>.");
    }
    public static void True(bool condition, string message = "Expected true.") { if (!condition) throw new InvalidOperationException(message); }
    public static void Throws<T>(Action body) where T : Exception
    {
        try { body(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    public static async Task ThrowsAsync<T>(Func<Task> body) where T : Exception
    {
        try { await body(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
