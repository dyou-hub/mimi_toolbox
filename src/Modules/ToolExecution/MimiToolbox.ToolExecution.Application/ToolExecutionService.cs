using System.Collections.Concurrent;
using MimiToolbox.ToolCatalog.Contracts;
using MimiToolbox.ToolContracts;
using MimiToolbox.ToolExecution.Domain;

namespace MimiToolbox.ToolExecution.Application;

public enum OpenToolStatus { Opened, AlreadyRunning, Planned, Unavailable, NotFound, Failed }
public sealed record OpenToolResult(OpenToolStatus Status, string Message, Guid? SessionId = null);
public sealed record SessionSnapshot(Guid Id, ToolId ToolId, SessionStatus Status, DateTimeOffset CreatedAt, string? FailureReason);

public sealed class ToolExecutionService(IToolCatalog catalog, ISessionRepository sessions, IToolLauncher launcher, TimeProvider clock)
{
    private readonly ConcurrentDictionary<ToolId, SemaphoreSlim> _gates = new();

    public async Task<OpenToolResult> OpenAsync(ToolId toolId, CancellationToken cancellationToken = default)
    {
        var gate = _gates.GetOrAdd(toolId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var tool = await catalog.FindAsync(toolId, cancellationToken);
            if (tool is null) return new(OpenToolStatus.NotFound, "没有找到这个工具。");
            if (tool.Availability == ToolAvailability.Planned)
                return new(OpenToolStatus.Planned, "该工具仍为规划占位，尚未接入实际功能。");
            if (tool.Availability != ToolAvailability.Registered || tool.EntryPoint is null)
                return new(OpenToolStatus.Unavailable, "当前工具不可用，请检查注册状态。");
            if (tool.SingleInstance && await sessions.FindActiveAsync(toolId, cancellationToken) is { } existing)
                return new(OpenToolStatus.AlreadyRunning, "工具已有活动会话。", existing.Id);

            var session = new ToolSession(Guid.NewGuid(), toolId, clock.GetUtcNow());
            await sessions.SaveAsync(session, cancellationToken);
            try
            {
                var launched = await launcher.LaunchAsync(tool, cancellationToken);
                // 即便取消信号恰好到达，启动器若已报告成功，也必须保存真实状态。
                if (launched.Succeeded) session.MarkRunning(clock.GetUtcNow());
                else session.Fail(launched.FailureReason ?? "工具未能启动。", clock.GetUtcNow());
                await sessions.SaveAsync(session, CancellationToken.None);
                return launched.Succeeded
                    ? new(OpenToolStatus.Opened, "工具已打开。", session.Id)
                    : new(OpenToolStatus.Failed, session.FailureReason!, session.Id);
            }
            catch (Exception exception)
            {
                if (session.Status == SessionStatus.Starting)
                {
                    session.Fail(exception is OperationCanceledException ? "工具启动已取消。" : "工具启动异常。", clock.GetUtcNow());
                    await sessions.SaveAsync(session, CancellationToken.None);
                }
                throw;
            }
        }
        finally { gate.Release(); }
    }

    public async Task<IReadOnlyList<SessionSnapshot>> ListAsync(CancellationToken cancellationToken = default) =>
        (await sessions.ListAsync(cancellationToken)).Select(s => new SessionSnapshot(s.Id, s.ToolId, s.Status, s.CreatedAt, s.FailureReason)).ToArray();
}
