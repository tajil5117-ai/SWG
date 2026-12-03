namespace Swg.Domain.Model;

/// <summary>
/// 本机 Steam 库里已经装上的游戏。名字来自 appmanifest_&lt;appid&gt;.acf 的 name 字段，
/// 不猜、不联网查——查不到名字就显示 AppID，不编一个像样的标题。
/// </summary>
public sealed record InstalledGame(
    long AppId,
    string Name,
    string LibraryPath,
    string? InstallDir,
    long? SizeOnDisk,
    DateTimeOffset? LastUpdated,
    DateTimeOffset LastSeenAt);
