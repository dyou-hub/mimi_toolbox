using System.Collections.Immutable;
using MimiToolbox.ToolCatalog.Contracts;
using MimiToolbox.ToolContracts;

namespace MimiToolbox.Workspace.Application;

public sealed class WorkspaceService(IWorkspaceStore store, IToolCatalog catalog)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WorkspaceLoadResult? _current;

    public async Task<WorkspaceLoadResult> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try { return await LoadCoreAsync(cancellationToken); }
        finally { _gate.Release(); }
    }

    public Task<WorkspacePreferences> ToggleFavoriteAsync(ToolId id, CancellationToken cancellationToken = default) =>
        UpdateAsync(async preferences =>
        {
            if (await catalog.FindAsync(id, cancellationToken) is null)
                throw new InvalidOperationException("无法收藏不在目录中的工具。");
            return preferences with { Favorites = preferences.Favorites.Contains(id.Value)
                ? preferences.Favorites.Remove(id.Value) : preferences.Favorites.Add(id.Value) };
        }, cancellationToken);

    public Task<WorkspacePreferences> SetCompactAsync(bool compact, CancellationToken cancellationToken = default) =>
        UpdateAsync(p => Task.FromResult(p with { CompactCards = compact }), cancellationToken);

    public Task<WorkspacePreferences> SetStartPageAsync(StartPage startPage, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(startPage)) throw new ArgumentOutOfRangeException(nameof(startPage));
        return UpdateAsync(p => Task.FromResult(p with { StartPage = startPage }), cancellationToken);
    }

    public Task<WorkspacePreferences> ResetAsync(CancellationToken cancellationToken = default) =>
        UpdateAsync(_ => Task.FromResult(WorkspacePreferences.Default), cancellationToken);

    private async Task<WorkspaceLoadResult> LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (_current is not null) return _current;
        var loaded = await store.LoadAsync(cancellationToken);
        var known = (await catalog.ListAsync(cancellationToken)).Select(t => t.Id.Value).ToHashSet(StringComparer.Ordinal);
        var favorites = loaded.Preferences.Favorites.IsDefault ? [] : loaded.Preferences.Favorites;
        _current = loaded with { Preferences = loaded.Preferences with {
            Favorites = favorites.Where(known.Contains).Distinct(StringComparer.Ordinal).ToImmutableArray() } };
        return _current;
    }

    private async Task<WorkspacePreferences> UpdateAsync(Func<WorkspacePreferences, Task<WorkspacePreferences>> update, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var previous = await LoadCoreAsync(cancellationToken);
            var next = await update(previous.Preferences);
            await store.SaveAsync(next, cancellationToken);
            // 磁盘写入成功后才提交内存状态，保存失败时 UI 不显示虚假的成功。
            _current = new(next);
            return next;
        }
        finally { _gate.Release(); }
    }
}
