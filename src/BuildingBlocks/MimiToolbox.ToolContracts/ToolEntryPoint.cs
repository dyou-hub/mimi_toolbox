namespace MimiToolbox.ToolContracts;

/// <summary>有类型的入口声明；解析文件、连接服务和执行程序由适配器负责。</summary>
public abstract record ToolEntryPoint
{
    private protected ToolEntryPoint() { }
}

public sealed record EmbeddedEntryPoint : ToolEntryPoint
{
    public string ViewKey { get; }
    public EmbeddedEntryPoint(string viewKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(viewKey);
        ViewKey = viewKey;
    }
}

public sealed record ExternalEntryPoint : ToolEntryPoint
{
    public string ExecutablePath { get; }
    public IReadOnlyList<string> Arguments { get; }

    public ExternalEntryPoint(string executablePath, IEnumerable<string>? arguments = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ExecutablePath = executablePath;
        Arguments = Array.AsReadOnly((arguments ?? []).ToArray());
    }
}

public sealed record LocalServiceEntryPoint : ToolEntryPoint
{
    public Uri Endpoint { get; }
    public LocalServiceEntryPoint(Uri endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!endpoint.IsAbsoluteUri || (endpoint.Scheme != "http" && endpoint.Scheme != "https") ||
            !endpoint.IsLoopback || !string.IsNullOrEmpty(endpoint.UserInfo))
            throw new ArgumentException("本地服务入口须为不含凭据的 HTTP/HTTPS 回环地址。", nameof(endpoint));
        Endpoint = endpoint;
    }
}
