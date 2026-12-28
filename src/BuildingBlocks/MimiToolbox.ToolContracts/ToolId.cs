namespace MimiToolbox.ToolContracts;

/// <summary>跨上下文的稳定标识，不承载工具业务模型。</summary>
public sealed record ToolId
{
    public string Value { get; }

    public ToolId(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 80 ||
            !char.IsAsciiLetterLower(value[0]) ||
            value.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-'))
            throw new ArgumentException("工具标识须以小写英文字母开头，仅含小写字母、数字、短横线，最长 80 字符。", nameof(value));
        Value = value;
    }

    public override string ToString() => Value;
}
