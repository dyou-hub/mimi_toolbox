using MimiToolbox.ToolContracts;
using MimiToolbox.ToolExecution.Domain;

namespace MimiToolbox.ToolExecution.Infrastructure;

public sealed class InMemorySessionRepository : ISessionRepository
{
    private readonly Dictionary<Guid, ToolSession> _sessions = [];
    private readonly object _gate = new();

    public Task<ToolSession?> FindActiveAsync(ToolId toolId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult(_sessions.Values.FirstOrDefault(s => s.ToolId == toolId &&
            s.Status is SessionStatus.Starting or SessionStatus.Running or SessionStatus.Stopping));
    }

    public Task SaveAsync(ToolSession session, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate) _sessions[session.Id] = session;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ToolSession>> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult<IReadOnlyList<ToolSession>>(_sessions.Values.ToArray());
    }
}
