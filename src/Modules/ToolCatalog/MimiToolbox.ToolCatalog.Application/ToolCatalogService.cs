using MimiToolbox.ToolCatalog.Contracts;
using MimiToolbox.ToolCatalog.Domain;
using MimiToolbox.ToolContracts;

namespace MimiToolbox.ToolCatalog.Application;

public sealed class ToolCatalogService(IToolDefinitionRepository repository) : IToolCatalog
{
    public async Task<IReadOnlyList<ToolSummary>> ListAsync(CancellationToken cancellationToken = default) =>
        (await repository.ListAsync(cancellationToken)).Select(Map).ToArray();

    public async Task<ToolSummary?> FindAsync(ToolId id, CancellationToken cancellationToken = default)
    {
        var definition = await repository.FindAsync(id, cancellationToken);
        return definition is null ? null : Map(definition);
    }

    private static ToolSummary Map(ToolDefinition definition) => new(definition.Id,
        definition.DisplayName, definition.Description,
        definition.Category switch { ToolCategory.Network => "网络工具", ToolCategory.Device => "设备控制", _ => "开发工具" },
        definition.Category.ToString(), definition.Tags,
        definition.Capabilities.Select(c => new CapabilitySummary(c.Title, c.Description)).ToArray(),
        definition.IntegrationHint,
        definition.Status switch { CatalogStatus.Planned => ToolAvailability.Planned, CatalogStatus.Registered => ToolAvailability.Registered, _ => ToolAvailability.Disabled },
        definition.EntryPoint, definition.SingleInstance);
}
