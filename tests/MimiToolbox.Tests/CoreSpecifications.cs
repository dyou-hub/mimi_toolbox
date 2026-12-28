using MimiToolbox.ToolCatalog.Domain;
using MimiToolbox.ToolCatalog.Infrastructure;
using MimiToolbox.ToolContracts;
using MimiToolbox.ToolExecution.Application;
using MimiToolbox.ToolExecution.Domain;
using MimiToolbox.ToolExecution.Infrastructure;
using MimiToolbox.Workspace.Application;
using static MimiToolbox.Tests.SpecRunner;

namespace MimiToolbox.Tests;

internal static class CoreSpecifications
{
    public static async Task RunAsync(SpecRunner runner)
    {
        await runner.TestAsync("ToolId rejects invalid IDs and compares by value", () =>
        {
            foreach (var value in new[] { "", " ", "../tool", "Tool", "a_b", "工具", new string('a', 81) }) Throws<ArgumentException>(() => new ToolId(value));
            Equal(new ToolId("lan-control"), new ToolId("lan-control"));
            return Task.CompletedTask;
        });
        await runner.TestAsync("Typed entry points validate declarations without OS access", () =>
        {
            Throws<ArgumentException>(() => new EmbeddedEntryPoint(" "));
            Throws<ArgumentException>(() => new ExternalEntryPoint(""));
            Throws<ArgumentException>(() => new LocalServiceEntryPoint(new Uri("https://example.com/")));
            Throws<ArgumentException>(() => new LocalServiceEntryPoint(new Uri("file:///C:/app")));
            _ = new LocalServiceEntryPoint(new Uri("http://127.0.0.1:9000/"));
            return Task.CompletedTask;
        });
        await runner.TestAsync("Catalog aggregate enforces registration and enable/disable lifecycle", () =>
        {
            var tool = Fixtures.Definition();
            Equal(CatalogStatus.Planned, tool.Status);
            Throws<InvalidOperationException>(tool.Disable);
            tool.Register(new EmbeddedEntryPoint("test"));
            Throws<InvalidOperationException>(() => tool.Register(new EmbeddedEntryPoint("again")));
            tool.Disable(); Equal(CatalogStatus.Disabled, tool.Status);
            tool.Enable(); Equal(CatalogStatus.Registered, tool.Status);
            return Task.CompletedTask;
        });
        await runner.TestAsync("Repository refuses duplicate tool IDs", async () =>
        {
            var repository = new InMemoryToolDefinitionRepository([Fixtures.Definition()]);
            await ThrowsAsync<InvalidOperationException>(() => repository.AddAsync(Fixtures.Definition()));
            Equal(1, (await repository.ListAsync()).Count);
        });
        await runner.TestAsync("Session transitions reject terminal reuse and time reversal", () =>
        {
            var now = DateTimeOffset.UtcNow;
            var session = new ToolSession(Guid.NewGuid(), new("test-tool"), now);
            Throws<InvalidOperationException>(() => session.MarkStopped(now));
            Throws<ArgumentOutOfRangeException>(() => session.MarkRunning(now.AddSeconds(-1)));
            Equal(SessionStatus.Starting, session.Status);
            session.MarkRunning(now); session.RequestStop(now); session.MarkStopped(now);
            Throws<InvalidOperationException>(() => session.MarkRunning(now));
            Throws<InvalidOperationException>(() => session.Fail("late", now));
            return Task.CompletedTask;
        });
        await runner.TestAsync("Placeholder open never calls launcher or creates a session", async () =>
        {
            var launcher = new SpyLauncher(); var sessions = new InMemorySessionRepository();
            var execution = new ToolExecutionService(Fixtures.Catalog(), sessions, launcher, TimeProvider.System);
            Equal(OpenToolStatus.Planned, (await execution.OpenAsync(new("lan-control"))).Status);
            Equal(0, launcher.Calls); Equal(0, (await sessions.ListAsync()).Count);
        });
        await runner.TestAsync("Unknown and disabled tools cannot launch", async () =>
        {
            var definition = Fixtures.Definition(); definition.Register(new EmbeddedEntryPoint("test")); definition.Disable();
            var catalog = new ToolCatalog.Application.ToolCatalogService(new InMemoryToolDefinitionRepository([definition]));
            var launcher = new SpyLauncher();
            var execution = new ToolExecutionService(catalog, new InMemorySessionRepository(), launcher, TimeProvider.System);
            Equal(OpenToolStatus.Unavailable, (await execution.OpenAsync(definition.Id)).Status);
            Equal(OpenToolStatus.NotFound, (await execution.OpenAsync(new("missing"))).Status);
            Equal(0, launcher.Calls);
        });
        await runner.TestAsync("Concurrent single-instance requests launch once", async () =>
        {
            var launcher = new SpyLauncher { Handler = async token => { await Task.Delay(20, token); return new(true); } };
            var execution = new ToolExecutionService(Fixtures.RegisteredCatalog(), new InMemorySessionRepository(), launcher, TimeProvider.System);
            var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => execution.OpenAsync(new("test-tool"))));
            Equal(1, launcher.Calls); Equal(1, results.Count(r => r.Status == OpenToolStatus.Opened));
            Equal(7, results.Count(r => r.Status == OpenToolStatus.AlreadyRunning));
            Equal(1, results.Select(r => r.SessionId).Distinct().Count());
        });
        await runner.TestAsync("Multi-instance declarations create separate sessions", async () =>
        {
            var execution = new ToolExecutionService(Fixtures.RegisteredCatalog(false), new InMemorySessionRepository(), new SpyLauncher(), TimeProvider.System);
            var first = await execution.OpenAsync(new("test-tool")); var second = await execution.OpenAsync(new("test-tool"));
            True(first.SessionId != second.SessionId); Equal(2, (await execution.ListAsync()).Count);
        });
        await runner.TestAsync("Failure and retry keep failed session separate", async () =>
        {
            var launcher = new SpyLauncher { Handler = _ => Task.FromResult(new ToolLaunchResult(false, "Not configured")) };
            var execution = new ToolExecutionService(Fixtures.RegisteredCatalog(), new InMemorySessionRepository(), launcher, TimeProvider.System);
            var first = await execution.OpenAsync(new("test-tool")); var second = await execution.OpenAsync(new("test-tool"));
            Equal(OpenToolStatus.Failed, first.Status); True(first.SessionId != second.SessionId);
            True((await execution.ListAsync()).All(s => s.Status == SessionStatus.Failed));
        });
        await runner.TestAsync("Cancelled launch leaves no phantom running session and releases gate", async () =>
        {
            var launcher = new SpyLauncher { Handler = _ => throw new OperationCanceledException() };
            var execution = new ToolExecutionService(Fixtures.RegisteredCatalog(), new InMemorySessionRepository(), launcher, TimeProvider.System);
            await ThrowsAsync<OperationCanceledException>(() => execution.OpenAsync(new("test-tool")));
            await ThrowsAsync<OperationCanceledException>(() => execution.OpenAsync(new("test-tool")));
            Equal(2, launcher.Calls); True((await execution.ListAsync()).All(s => s.Status == SessionStatus.Failed));
        });
        await runner.TestAsync("Favorites ignore stale IDs, de-duplicate and toggle", async () =>
        {
            var store = new MemoryWorkspaceStore { Current = new() { Favorites = ["lan-control", "removed", "lan-control"] } };
            var workspace = new WorkspaceService(store, Fixtures.Catalog());
            Equal(1, (await workspace.LoadAsync()).Preferences.Favorites.Length);
            Equal(0, (await workspace.ToggleFavoriteAsync(new("lan-control"))).Favorites.Length);
            Equal(1, (await workspace.ToggleFavoriteAsync(new("environment"))).Favorites.Length);
            await ThrowsAsync<InvalidOperationException>(() => workspace.ToggleFavoriteAsync(new("missing")));
        });
        await runner.TestAsync("Save failure does not commit in-memory preference changes", async () =>
        {
            var store = new MemoryWorkspaceStore { FailSave = true };
            var workspace = new WorkspaceService(store, Fixtures.Catalog());
            await ThrowsAsync<IOException>(() => workspace.ToggleFavoriteAsync(new("environment")));
            Equal(0, (await workspace.LoadAsync()).Preferences.Favorites.Length);
            store.FailSave = false;
            Equal(1, (await workspace.ToggleFavoriteAsync(new("environment"))).Favorites.Length);
        });
        await runner.TestAsync("Concurrent favorite updates are serialized without lost updates", async () =>
        {
            var workspace = new WorkspaceService(new MemoryWorkspaceStore(), Fixtures.Catalog());
            await Task.WhenAll(workspace.ToggleFavoriteAsync(new("lan-control")), workspace.ToggleFavoriteAsync(new("environment")));
            Equal(2, (await workspace.LoadAsync()).Preferences.Favorites.Length);
        });
        await runner.TestAsync("Reset clears favorites, density and startup view", async () =>
        {
            var workspace = new WorkspaceService(new MemoryWorkspaceStore(), Fixtures.Catalog());
            await workspace.ToggleFavoriteAsync(new("environment")); await workspace.SetCompactAsync(true); await workspace.SetStartPageAsync(StartPage.Favorites);
            var reset = await workspace.ResetAsync();
            Equal(0, reset.Favorites.Length); True(!reset.CompactCards); Equal(StartPage.Home, reset.StartPage);
        });
    }
}
