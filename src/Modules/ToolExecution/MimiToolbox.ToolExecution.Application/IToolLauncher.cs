using MimiToolbox.ToolCatalog.Contracts;

namespace MimiToolbox.ToolExecution.Application;

public sealed record ToolLaunchResult(bool Succeeded, string? FailureReason = null);

/// <summary>启动端口。真实工具接入时由对应适配器实现；领域不依赖进程与 WPF。</summary>
public interface IToolLauncher
{
    Task<ToolLaunchResult> LaunchAsync(ToolSummary tool, CancellationToken cancellationToken = default);
}
