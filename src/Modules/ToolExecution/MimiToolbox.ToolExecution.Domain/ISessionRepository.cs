using MimiToolbox.ToolContracts;

namespace MimiToolbox.ToolExecution.Domain;

public interface ISessionRepository
{
    Task<ToolSession?> FindActiveAsync(ToolId toolId, CancellationToken cancellationToken = default);
    Task SaveAsync(ToolSession session, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ToolSession>> ListAsync(CancellationToken cancellationToken = default);
}
