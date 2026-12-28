using System.IO;
using MimiToolbox.Desktop.Diagnostics;
using MimiToolbox.Desktop.Services;
using MimiToolbox.Desktop.ViewModels;
using MimiToolbox.ToolCatalog.Application;
using MimiToolbox.ToolCatalog.Infrastructure;
using MimiToolbox.ToolExecution.Application;
using MimiToolbox.ToolExecution.Infrastructure;
using MimiToolbox.Workspace.Application;
using MimiToolbox.Workspace.Infrastructure;

namespace MimiToolbox.Desktop.CompositionRoot;

/// <summary>唯一的具体依赖装配位置。View / ViewModel 只使用用例和端口。</summary>
public static class DesktopComposition
{
    public static ShellViewModel Create(string dataDirectory, FileDiagnostics diagnostics)
    {
        var catalog = new ToolCatalogService(new InMemoryToolDefinitionRepository(PlaceholderCatalog.Create()));
        var workspace = new WorkspaceService(new JsonWorkspaceStore(Path.Combine(dataDirectory, "workspace.json")), catalog);
        var execution = new ToolExecutionService(catalog, new InMemorySessionRepository(), new UnconfiguredToolLauncher(), TimeProvider.System);
        return new(catalog, workspace, execution, new WpfUserDialogService(), dataDirectory, diagnostics.Write);
    }
}
