using Swg.Domain.Model;

namespace Swg.Application.Abstractions;

/// <summary>Steam 库的一层抽象：测试里换成假实现，生产里换成真目录读取。</summary>
public sealed record WorkshopLibrary(string Path, int AppCount);

public sealed record WorkshopSourceResult(
    long AppId,
    IReadOnlyList<WorkshopItemSnapshot> Items,
    IReadOnlyList<string> Issues);

public interface IWorkshopSource
{
    /// <summary>找不到 Steam 时返回 null —— 这叫"未检测到"，不是"没有订阅"。</summary>
    SteamLocation? Locate();

    IReadOnlyList<WorkshopLibrary> ListLibraries(string steamRoot);

    /// <summary>库所在卷是否可访问。掉线 ≠ 模组被删，只是"不知道"。</summary>
    bool IsLibraryOnline(string libraryPath);

    IReadOnlyList<long> ListAppIds(string steamRoot);

    WorkshopSourceResult ReadApp(string steamRoot, long appId);

    /// <summary>本机已安装的游戏（steamapps/appmanifest_*.acf）。读不到名字就退回 App ID，不编。</summary>
    IReadOnlyList<InstalledGame> ListInstalledGames(string steamRoot);
}

public sealed record SteamLocation(string RootPath, string Source);
