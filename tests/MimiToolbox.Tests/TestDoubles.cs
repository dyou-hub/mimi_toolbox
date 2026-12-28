using MimiToolbox.ToolCatalog.Application;
using MimiToolbox.ToolCatalog.Contracts;
using MimiToolbox.ToolCatalog.Domain;
using MimiToolbox.ToolCatalog.Infrastructure;
using MimiToolbox.ToolContracts;
using MimiToolbox.ToolExecution.Application;
using MimiToolbox.Workspace.Application;

namespace MimiToolbox.Tests;

internal static class Fixtures
{
    public static ToolCatalogService Catalog() => new(new InMemoryToolDefinitionRepository(PlaceholderCatalog.Create()));
    public static ToolDefinition Definition(string id = "test-tool") => new(new ToolId(id), "Test tool", "Test description", ToolCategory.Development);
    public static ToolCatalogService RegisteredCatalog(bool singleInstance = true)
    {
        var definition = new ToolDefinition(new("test-tool"), "Test", "Description", ToolCategory.Development, singleInstance: singleInstance);
        definition.Register(new EmbeddedEntryPoint("tests-only"));
        return new(new InMemoryToolDefinitionRepository([definition]));
    }
}

internal sealed class SpyLauncher : IToolLauncher
{
    public int Calls;
    public Func<CancellationToken, Task<ToolLaunchResult>> Handler { get; init; } = _ => Task.FromResult(new ToolLaunchResult(true));
    public Task<ToolLaunchResult> LaunchAsync(ToolSummary tool, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref Calls);
        return Handler(cancellationToken);
    }
}

internal sealed class MemoryWorkspaceStore : IWorkspaceStore
{
    public WorkspacePreferences Current { get; set; } = WorkspacePreferences.Default;
    public bool FailSave { get; set; }
    public Task<WorkspaceLoadResult> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(new WorkspaceLoadResult(Current));
    public Task SaveAsync(WorkspacePreferences preferences, CancellationToken cancellationToken = default)
    {
        if (FailSave) throw new IOException("Simulated write failure.");
        Current = preferences;
        return Task.CompletedTask;
    }
}
