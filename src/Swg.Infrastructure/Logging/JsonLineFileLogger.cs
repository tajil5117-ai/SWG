using System.Text.Json;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Logging;

/// <summary>
/// 一行一条 JSON 的结构化日志。按天切文件；写入失败只吞掉自身异常，
/// 绝不让日志问题影响业务流程（《06 技术架构》§13）。
/// </summary>
public sealed class JsonLineFileLogger : IAppLogger, IDisposable
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly object _gate = new();
    private readonly string _directory;
    private readonly IClock _clock;
    private bool _disposed;

    public JsonLineFileLogger(string directory, IClock clock)
    {
        _directory = directory;
        _clock = clock;
    }

    public void Write(LogEntry entry)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(_directory);
                var path = Path.Combine(_directory, $"{entry.Timestamp.LocalDateTime:yyyy-MM-dd}.jsonl");
                File.AppendAllText(path, Serialize(entry) + Environment.NewLine);
            }
        }
        catch
        {
            // 日志失败不得冒泡：这是"不虚报成功"的边界，日志不是业务前置条件。
        }
    }

    public void Info(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
        => Write(New(LogLevel.Info, eventName, message, fields));

    public void Warn(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
        => Write(New(LogLevel.Warn, eventName, message, fields));

    public void Error(string eventName, string message, Exception? exception = null,
        IReadOnlyDictionary<string, object?>? fields = null)
        => Write(New(LogLevel.Error, eventName, message, fields) with
        {
            Exception = exception?.ToString(),
        });

    public void Dispose() => _disposed = true;

    private LogEntry New(LogLevel level, string eventName, string message,
        IReadOnlyDictionary<string, object?>? fields)
        => new(_clock.LocalNow, level, eventName, message, fields);

    private static string Serialize(LogEntry entry)
        => JsonSerializer.Serialize(new
        {
            ts = entry.Timestamp.ToString("O"),
            level = entry.Level.ToString(),
            evt = entry.Event,
            msg = entry.Message,
            fields = entry.Fields,
            ex = entry.Exception,
        }, Options);
}
