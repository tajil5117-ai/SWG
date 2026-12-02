namespace Swg.Application.Abstractions;

/// <summary>结构化日志。实现必须线程安全，写入失败不得影响业务流程。</summary>
public interface IAppLogger
{
    void Write(LogEntry entry);

    void Info(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null);

    void Warn(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null);

    void Error(string eventName, string message, Exception? exception = null,
        IReadOnlyDictionary<string, object?>? fields = null);
}
