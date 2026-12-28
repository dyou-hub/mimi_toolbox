using MimiToolbox.ToolCatalog.Domain;
using MimiToolbox.ToolContracts;

namespace MimiToolbox.ToolCatalog.Infrastructure;

/// <summary>随宿主发布的内存目录。未来持久目录可替换此适配器。</summary>
public sealed class InMemoryToolDefinitionRepository : IToolDefinitionRepository
{
    private readonly Dictionary<ToolId, ToolDefinition> _definitions = [];
    private readonly object _gate = new();

    public InMemoryToolDefinitionRepository(IEnumerable<ToolDefinition> definitions)
    {
        foreach (var definition in definitions)
            if (!_definitions.TryAdd(definition.Id, definition))
                throw new InvalidOperationException($"工具标识重复：{definition.Id}");
    }

    public Task<IReadOnlyList<ToolDefinition>> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult<IReadOnlyList<ToolDefinition>>(_definitions.Values.ToArray());
    }

    public Task<ToolDefinition?> FindAsync(ToolId id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult(_definitions.GetValueOrDefault(id));
    }

    public Task AddAsync(ToolDefinition definition, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            if (!_definitions.TryAdd(definition.Id, definition))
                throw new InvalidOperationException($"工具标识重复：{definition.Id}");
        return Task.CompletedTask;
    }
}
