using System.Collections.Immutable;

namespace MimiToolbox.Workspace.Application;

public enum StartPage { Home, Favorites }

/// <summary>薄工作空间模型：仅偏好数据，当前不为 CRUD 人为引入聚合层。</summary>
public sealed record WorkspacePreferences
{
    public ImmutableArray<string> Favorites { get; init; } = [];
    public bool CompactCards { get; init; }
    public StartPage StartPage { get; init; } = StartPage.Home;
    public static WorkspacePreferences Default => new();
}

public sealed record WorkspaceLoadResult(WorkspacePreferences Preferences, string? Warning = null);

public interface IWorkspaceStore
{
    Task<WorkspaceLoadResult> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(WorkspacePreferences preferences, CancellationToken cancellationToken = default);
}
