using Swg.Application.Abstractions;
using Swg.Application.Rules;

namespace Swg.Application.Abstractions;

/// <summary>一次操作日志（《06 技术架构》§11：意图、结果、原因、是否需要处理都要能看出）。</summary>
public sealed record OperationLogEntry(
    DateTimeOffset At,
    string Category,
    string Action,
    string? Target,
    string Result,
    OperationLevel RiskLevel,
    string? DetailJson = null,
    int? DurationMs = null);

public interface IOperationLogRepository
{
    Task AppendAsync(OperationLogEntry entry, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OperationLogEntry>> RecentAsync(int limit, CancellationToken cancellationToken = default);
}
