namespace Swg.Infrastructure.Steam;

/// <summary>
/// Valve KeyValues（VDF / ACF 共用）的解析结果。键名大小写不敏感，这是 Steam 文件的实际行为。
/// </summary>
public sealed class VdfNode
{
    public static VdfNode Empty { get; } = new();

    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, VdfNode> _children = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> Values => _values;

    public IReadOnlyDictionary<string, VdfNode> Children => _children;

    public string? GetValue(string key) => _values.TryGetValue(key, out var value) ? value : null;

    public VdfNode? GetChild(string key) => _children.TryGetValue(key, out var node) ? node : null;

    internal void SetValue(string key, string value) => _values[key] = value;

    internal void SetChild(string key, VdfNode node) => _children[key] = node;

    public override string ToString() => $"VdfNode(values={_values.Count}, children={_children.Count})";
}

/// <summary>VDF 文本结构错误。调用方必须把它当成"未知"，不得据此推断订阅状态。</summary>
public sealed class VdfParseException : Exception
{
    public VdfParseException(string message, int line)
        : base($"VDF 解析失败（第 {line} 行）：{message}")
    {
        Line = line;
    }

    public int Line { get; }
}
