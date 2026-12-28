using MimiToolbox.ToolContracts;

namespace MimiToolbox.ToolCatalog.Domain;

public enum CatalogStatus { Planned, Registered, Disabled }
public enum ToolCategory { Network, Device, Development }
public sealed record PlannedCapability(string Title, string Description);

/// <summary>工具目录聚合根。仅描述工具和可打开条件，不持有任何设备连接。</summary>
public sealed class ToolDefinition
{
    public ToolId Id { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public ToolCategory Category { get; }
    public IReadOnlyList<string> Tags { get; }
    public IReadOnlyList<PlannedCapability> Capabilities { get; }
    public string IntegrationHint { get; }
    public CatalogStatus Status { get; private set; } = CatalogStatus.Planned;
    public ToolEntryPoint? EntryPoint { get; private set; }
    public bool SingleInstance { get; }

    public ToolDefinition(ToolId id, string displayName, string description, ToolCategory category,
        IEnumerable<string>? tags = null, IEnumerable<PlannedCapability>? capabilities = null,
        string integrationHint = "待接入时确定", bool singleInstance = true)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (!Enum.IsDefined(category)) throw new ArgumentOutOfRangeException(nameof(category));
        Id = id;
        DisplayName = displayName.Trim();
        Description = description.Trim();
        Category = category;
        Tags = Array.AsReadOnly((tags ?? []).ToArray());
        Capabilities = Array.AsReadOnly((capabilities ?? []).ToArray());
        IntegrationHint = integrationHint;
        SingleInstance = singleInstance;
    }

    public void Register(ToolEntryPoint entryPoint)
    {
        ArgumentNullException.ThrowIfNull(entryPoint);
        if (Status != CatalogStatus.Planned)
            throw new InvalidOperationException("只有规划中的定义可以首次注册。禁用的工具须显式重新启用。");
        EntryPoint = entryPoint;
        Status = CatalogStatus.Registered;
    }

    public void Disable()
    {
        if (Status != CatalogStatus.Registered) throw new InvalidOperationException("只有已注册工具可以禁用。");
        Status = CatalogStatus.Disabled;
    }

    public void Enable()
    {
        if (Status != CatalogStatus.Disabled || EntryPoint is null)
            throw new InvalidOperationException("工具没有可恢复的注册入口。");
        Status = CatalogStatus.Registered;
    }
}
