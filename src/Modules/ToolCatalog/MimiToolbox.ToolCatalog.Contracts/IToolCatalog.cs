using MimiToolbox.ToolContracts;

namespace MimiToolbox.ToolCatalog.Contracts;

public enum ToolAvailability { Planned, Registered, Disabled }
public sealed record CapabilitySummary(string Title, string Description);
public sealed record ToolSummary(ToolId Id, string DisplayName, string Description, string Category,
    string CategoryKey, IReadOnlyList<string> Tags, IReadOnlyList<CapabilitySummary> Capabilities,
    string IntegrationHint, ToolAvailability Availability, ToolEntryPoint? EntryPoint, bool SingleInstance);

/// <summary>目录对其他上下文发布的只读契约；不暴露目录聚合或仓储。</summary>
public interface IToolCatalog
{
    Task<IReadOnlyList<ToolSummary>> ListAsync(CancellationToken cancellationToken = default);
    Task<ToolSummary?> FindAsync(ToolId id, CancellationToken cancellationToken = default);
}
