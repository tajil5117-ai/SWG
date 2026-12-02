namespace Swg.Application.Abstractions;

/// <summary>
/// 时间来源。禁止在业务代码里直接取 <see cref="DateTimeOffset.Now"/>，
/// 统一走此接口，便于测试与"两次检查间隔 ≥ 6 小时"这类规则的确定性验证。
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }

    DateTimeOffset LocalNow { get; }
}
