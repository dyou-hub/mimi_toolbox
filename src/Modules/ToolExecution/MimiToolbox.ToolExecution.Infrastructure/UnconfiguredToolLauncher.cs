using MimiToolbox.ToolCatalog.Contracts;
using MimiToolbox.ToolExecution.Application;

namespace MimiToolbox.ToolExecution.Infrastructure;

/// <summary>外壳阶段故意不执行任何入口。接入真实工具时替换为明确的启动适配器。</summary>
public sealed class UnconfiguredToolLauncher : IToolLauncher
{
    public Task<ToolLaunchResult> LaunchAsync(ToolSummary tool, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new ToolLaunchResult(false, "这个工具尚未配置实际启动适配器。"));
    }
}
