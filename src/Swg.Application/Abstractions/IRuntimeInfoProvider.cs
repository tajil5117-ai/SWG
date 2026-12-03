namespace Swg.Application.Abstractions;

/// <summary>设置页展示的运行时事实。由入口层实现，取的是真实配置而不是猜测值。</summary>
public interface IRuntimeInfoProvider
{
    RuntimeInfo Get();
}
