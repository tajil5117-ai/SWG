using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Steam;

/// <summary>
/// 用 <see cref="SteamLibraryArt"/> 在 Steam 库缓存里找封面。
/// Steam 根目录只探测一次，探测不到就一律返回 null（不猜路径）。
/// </summary>
public sealed class GameCoverResolver(SteamWorkshopSource source) : IGameCoverResolver
{
    private string? _steamRoot;
    private bool _located;

    public string? Resolve(long appId, string? libraryPath)
    {
        var root = Locate();
        if (root is null)
        {
            return null;
        }

        return SteamLibraryArt.FindCover(root, libraryPath, appId);
    }

    private string? Locate()
    {
        if (!_located)
        {
            _located = true;
            _steamRoot = source.Locate()?.RootPath;
        }

        return _steamRoot;
    }
}
