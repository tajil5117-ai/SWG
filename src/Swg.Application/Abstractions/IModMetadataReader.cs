namespace Swg.Application.Abstractions;

/// <summary>从创意工坊内容目录里读“模组自己说的名字”和图标；读不到返回 null，不猜。</summary>
public interface IModMetadataReader
{
    ModPresentation Read(string contentDirectory);
}

/// <param name="DisplayName">模组元数据里的名字（可能是中文，取决于作者）；无则 null。</param>
/// <param name="IconPath">内容目录里可用的缩略图绝对路径；无则 null。</param>
public sealed record ModPresentation(string? DisplayName, string? IconPath);
