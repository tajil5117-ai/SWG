namespace Swg.Domain.Model;

/// <summary>
/// 本机 Steam 库里已经装上的游戏。名字来自 appmanifest_&lt;appid&gt;.acf 的 name；
/// 游玩时长与最近游玩来自 userdata/&lt;账号&gt;/config/localconfig.vdf —— 都是本机文件，
/// 读不到就是 null，不猜、不联网查、不用 AppID 冒充名字。
/// </summary>
public sealed record InstalledGame(
    long AppId,
    string Name,
    string LibraryPath,
    string? InstallDir,
    long? SizeOnDisk,
    DateTimeOffset? LastUpdated,
    DateTimeOffset LastSeenAt,
    long? PlaytimeMinutes = null,
    DateTimeOffset? LastPlayed = null,
    string? CoverPath = null);
