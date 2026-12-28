using System.Collections.Immutable;
using System.Text.Json;
using MimiToolbox.Workspace.Application;

namespace MimiToolbox.Workspace.Infrastructure;

/// <summary>版本化 JSON 偏好适配器：同卷临时文件替换，损坏保留副本，新格式只读。</summary>
public sealed class JsonWorkspaceStore(string filePath) : IWorkspaceStore
{
    private readonly string _filePath = Path.GetFullPath(filePath);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _readOnly;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public async Task<WorkspaceLoadResult> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_filePath)) return new(WorkspacePreferences.Default);
            try
            {
                if (new FileInfo(_filePath).Length > 1_048_576) throw new InvalidDataException("偏好文件过大。");
                await using var stream = File.OpenRead(_filePath);
                var document = await JsonSerializer.DeserializeAsync<PreferencesDocument>(stream, JsonOptions, cancellationToken)
                    ?? throw new JsonException("偏好文件为空。");
                if (document.SchemaVersion > 1)
                {
                    _readOnly = true;
                    return new(WorkspacePreferences.Default, "偏好来自较新版本，已使用默认设置；当前版本不会覆盖该文件。");
                }
                if (document.SchemaVersion != 1 || document.Favorites is null || document.Favorites.Length > 10000 ||
                    document.Favorites.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 80) ||
                    !Enum.TryParse<StartPage>(document.StartPage, out var startPage) || !Enum.IsDefined(startPage))
                    throw new InvalidDataException("偏好格式无效。");
                return new(new WorkspacePreferences { Favorites = document.Favorites.Distinct(StringComparer.Ordinal).ToImmutableArray(),
                    CompactCards = document.CompactCards, StartPage = startPage });
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                var backup = Path.Combine(Path.GetDirectoryName(_filePath)!, $"workspace.corrupt-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
                try { File.Copy(_filePath, backup); }
                catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException)
                {
                    _readOnly = true;
                    return new(WorkspacePreferences.Default, "偏好文件损坏且无法备份，已回退默认值；为保留原文件，暂不允许保存。");
                }
                return new(WorkspacePreferences.Default, "偏好文件损坏，已保留备份并恢复默认设置。");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _readOnly = true;
                return new(WorkspacePreferences.Default, "无法读取偏好文件，已回退默认值；请检查数据目录的访问权限。");
            }
        }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(WorkspacePreferences preferences, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        string? temporary = null;
        try
        {
            if (_readOnly) throw new IOException("当前偏好文件处于只读保护状态，请检查启动提示和数据目录。");
            if (preferences.Favorites.IsDefault || !Enum.IsDefined(preferences.StartPage))
                throw new ArgumentException("偏好数据无效。", nameof(preferences));
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            temporary = _filePath + $".{Guid.NewGuid():N}.tmp";
            var document = new PreferencesDocument { SchemaVersion = 1, Favorites = [.. preferences.Favorites],
                CompactCards = preferences.CompactCards, StartPage = preferences.StartPage.ToString() };
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, document, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, _filePath, overwrite: true);
            temporary = null;
        }
        finally
        {
            if (temporary is not null)
            {
                try { File.Delete(temporary); }
                catch (IOException) { /* 遗留临时文件不会被当成配置读取。 */ }
                catch (UnauthorizedAccessException) { }
            }
            _gate.Release();
        }
    }

    private sealed class PreferencesDocument
    {
        public int SchemaVersion { get; set; }
        public string[]? Favorites { get; set; }
        public bool CompactCards { get; set; }
        public string? StartPage { get; set; }
    }
}
