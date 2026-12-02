namespace Swg.Application.Abstractions;

/// <summary>
/// 结构化日志条目。字段口径依据《09 AI 开发规则》§8：时间、级别、事件、消息、上下文、异常，
/// 且不得写入模组内容、文件内容、Cookie、密钥等敏感信息。
/// </summary>
public sealed record LogEntry(
    DateTimeOffset Timestamp,
    LogLevel Level,
    string Event,
    string Message,
    IReadOnlyDictionary<string, object?>? Fields = null,
    string? Exception = null);
