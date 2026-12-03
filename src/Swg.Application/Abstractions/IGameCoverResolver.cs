namespace Swg.Application.Abstractions;

/// <summary>
/// 给游戏找一个封面文件。抽成接口是为了让查询层不必知道 Steam 缓存目录长什么样，
/// 也方便测试用一个固定路径顶替。
/// </summary>
public interface IGameCoverResolver
{
    /// <summary>返回封面绝对路径；找不到返回 null，绝不编一个不存在的路径。</summary>
    string? Resolve(long appId, string? libraryPath);
}
