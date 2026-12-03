using Swg.Domain.Model;

namespace Swg.Application.Abstractions;

/// <summary>缺图模组的候选项：工坊接口已经拿到预览图地址，本地还没有缩略图。</summary>
public sealed record MissingIconRow(long ModId, long AppId, long WorkshopId, string PreviewUrl);

/// <summary>
/// 只读查询：哪些模组缺缩略图、且工坊缓存里有预览图地址。
/// 单独成接口是为了让缩略图补全逻辑不依赖整个库查询面，也方便测试替身。
/// </summary>
public interface IMissingIconSource
{
    Task<IReadOnlyList<MissingIconRow>> ListMissingIconAsync(int limit, CancellationToken cancellationToken = default);
}
