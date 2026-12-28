using MimiToolbox.Workspace.Application;
using MimiToolbox.Workspace.Infrastructure;
using static MimiToolbox.Tests.SpecRunner;

namespace MimiToolbox.Tests;

internal static class PersistenceSpecifications
{
    public static async Task RunAsync(SpecRunner runner)
    {
        await runner.TestAsync("Missing preference file loads defaults without touching disk", async () =>
        {
            var path = Path.Combine(runner.NewDataDirectory(), "workspace.json");
            var loaded = await new JsonWorkspaceStore(path).LoadAsync();
            Equal(0, loaded.Preferences.Favorites.Length); True(!File.Exists(path)); True(loaded.Warning is null);
        });
        await runner.TestAsync("Preferences survive new store instance in paths containing spaces and Chinese", async () =>
        {
            var path = Path.Combine(runner.NewDataDirectory(), "workspace.json");
            var store = new JsonWorkspaceStore(path);
            await store.SaveAsync(new() { Favorites = ["environment", "lan-control"], CompactCards = true, StartPage = StartPage.Favorites });
            var loaded = await new JsonWorkspaceStore(path).LoadAsync();
            Equal(2, loaded.Preferences.Favorites.Length); True(loaded.Preferences.CompactCards); Equal(StartPage.Favorites, loaded.Preferences.StartPage);
            Equal(0, Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp").Length);
        });
        await runner.TestAsync("Corrupt file is backed up byte-for-byte before defaults are saved", async () =>
        {
            var directory = runner.NewDataDirectory(); var path = Path.Combine(directory, "workspace.json");
            const string corrupt = "{ broken json"; await File.WriteAllTextAsync(path, corrupt);
            var store = new JsonWorkspaceStore(path); var loaded = await store.LoadAsync();
            True(loaded.Warning is not null); Equal(0, loaded.Preferences.Favorites.Length);
            var backup = Directory.GetFiles(directory, "workspace.corrupt-*.json").Single();
            Equal(corrupt, await File.ReadAllTextAsync(backup));
            await store.SaveAsync(new() { CompactCards = true });
            True((await new JsonWorkspaceStore(path).LoadAsync()).Preferences.CompactCards);
            Equal(corrupt, await File.ReadAllTextAsync(backup));
        });
        await runner.TestAsync("Newer schema remains intact and blocks writes", async () =>
        {
            var path = Path.Combine(runner.NewDataDirectory(), "workspace.json");
            const string future = "{\"schemaVersion\":99,\"favorites\":[],\"compactCards\":true,\"startPage\":\"Home\"}";
            await File.WriteAllTextAsync(path, future);
            var store = new JsonWorkspaceStore(path); True((await store.LoadAsync()).Warning is not null);
            await ThrowsAsync<IOException>(() => store.SaveAsync(WorkspacePreferences.Default));
            Equal(future, await File.ReadAllTextAsync(path));
        });
        await runner.TestAsync("Invalid preference enum recovers as corrupt rather than silently applying", async () =>
        {
            var path = Path.Combine(runner.NewDataDirectory(), "workspace.json");
            await File.WriteAllTextAsync(path, "{\"schemaVersion\":1,\"favorites\":[],\"startPage\":\"999\"}");
            var loaded = await new JsonWorkspaceStore(path).LoadAsync();
            True(loaded.Warning is not null); Equal(StartPage.Home, loaded.Preferences.StartPage);
        });
        await runner.TestAsync("Cancelled save preserves previous valid document", async () =>
        {
            var path = Path.Combine(runner.NewDataDirectory(), "workspace.json"); var store = new JsonWorkspaceStore(path);
            await store.SaveAsync(new() { Favorites = ["environment"] });
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
            await ThrowsAsync<OperationCanceledException>(() => store.SaveAsync(new() { CompactCards = true }, cancellation.Token));
            var loaded = await new JsonWorkspaceStore(path).LoadAsync();
            True(!loaded.Preferences.CompactCards); Equal("environment", loaded.Preferences.Favorites.Single());
        });
    }
}
