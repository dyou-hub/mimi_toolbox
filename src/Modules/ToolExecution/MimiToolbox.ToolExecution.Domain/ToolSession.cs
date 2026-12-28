using MimiToolbox.ToolContracts;

namespace MimiToolbox.ToolExecution.Domain;

public enum SessionStatus { Starting, Running, Stopping, Stopped, Failed }

public sealed class ToolSession
{
    public Guid Id { get; }
    public ToolId ToolId { get; }
    public SessionStatus Status { get; private set; } = SessionStatus.Starting;
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string? FailureReason { get; private set; }

    public ToolSession(Guid id, ToolId toolId, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty) throw new ArgumentException("会话标识不能为空。", nameof(id));
        ArgumentNullException.ThrowIfNull(toolId);
        Id = id;
        ToolId = toolId;
        CreatedAt = UpdatedAt = createdAt;
    }

    public void MarkRunning(DateTimeOffset now) => Transition(SessionStatus.Running, now, SessionStatus.Starting);
    public void RequestStop(DateTimeOffset now) => Transition(SessionStatus.Stopping, now, SessionStatus.Running);
    public void MarkStopped(DateTimeOffset now) => Transition(SessionStatus.Stopped, now, SessionStatus.Running, SessionStatus.Stopping);

    public void Fail(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Transition(SessionStatus.Failed, now, SessionStatus.Starting, SessionStatus.Running, SessionStatus.Stopping);
        FailureReason = reason;
    }

    private void Transition(SessionStatus next, DateTimeOffset now, params SessionStatus[] allowed)
    {
        if (!allowed.Contains(Status)) throw new InvalidOperationException($"不允许的会话状态迁移：{Status} → {next}");
        if (now < UpdatedAt) throw new ArgumentOutOfRangeException(nameof(now), "会话更新时间不能倒退。");
        Status = next;
        UpdatedAt = now;
    }
}
