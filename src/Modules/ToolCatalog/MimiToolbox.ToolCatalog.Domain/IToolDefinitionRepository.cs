using MimiToolbox.ToolContracts;

namespace MimiToolbox.ToolCatalog.Domain;

public interface IToolDefinitionRepository
{
    Task<IReadOnlyList<ToolDefinition>> ListAsync(CancellationToken cancellationToken = default);
    Task<ToolDefinition?> FindAsync(ToolId id, CancellationToken cancellationToken = default);
    Task AddAsync(ToolDefinition definition, CancellationToken cancellationToken = default);
}
