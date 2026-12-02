using System.Globalization;
using System.IO;

namespace Swg.Application.Protection;

/// <summary>
/// 保护目录按卷就近放置：硬链接不能跨卷，所以保护件必须和原件在同一个卷上。
/// 规则（2026-12-02 交接审查 一.3 / N-02）：
/// <c>&lt;卷根&gt;\SWG-Protection\&lt;appid&gt;\&lt;workshopId&gt;\</c>，且不得落在 steamapps 内。
/// </summary>
public static class ProtectionRootResolver
{
    public const string FolderName = "SWG-Protection";

    public static bool IsInsideSteamApps(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var normalized = path.Replace('\\', '/');
        return normalized.Contains("/steamapps/", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith("/steamapps", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 候选保护目录，按优先级排列：
    /// 1) <c>&lt;卷根&gt;\SWG-Protection\...</c>（最直观，便于用户自己去看）；
    /// 2) <c>&lt;数据目录&gt;\Protection\&lt;卷&gt;\...</c>——仅当数据目录与原件同卷时才有意义。
    /// 卷根通常只有管理员可写（实测本机 D:\ 根目录写入被拒），所以必须有 2 兜底，
    /// 而"同卷"这条不放松：跨卷就没有硬链接可言。
    /// </summary>
    public static string? Resolve(string? volumeRoot, long appId, long workshopId)
    {
        if (string.IsNullOrWhiteSpace(volumeRoot) || appId <= 0 || workshopId <= 0)
        {
            return null;
        }

        if (IsInsideSteamApps(volumeRoot))
        {
            return null;
        }

        return Path.Combine(
            volumeRoot,
            FolderName,
            appId.ToString(CultureInfo.InvariantCulture),
            workshopId.ToString(CultureInfo.InvariantCulture));
    }

    public static IReadOnlyList<string> ResolveCandidates(string? volumeRoot, string? dataRoot, long appId, long workshopId)
    {
        var candidates = new List<string>();
        var primary = Resolve(volumeRoot, appId, workshopId);
        if (primary is null)
        {
            return candidates;
        }

        candidates.Add(primary);

        if (string.IsNullOrWhiteSpace(dataRoot))
        {
            return candidates;
        }

        var dataVolume = SafeVolumeRoot(dataRoot);
        if (dataVolume is null
            || !string.Equals(dataVolume, volumeRoot, StringComparison.OrdinalIgnoreCase))
        {
            return candidates;
        }

        var volumeToken = volumeRoot!.TrimEnd('\\', ':').Replace(":", string.Empty, StringComparison.Ordinal);
        candidates.Add(Path.Combine(
            dataRoot,
            "Protection",
            volumeToken.Length == 0 ? "root" : volumeToken,
            appId.ToString(CultureInfo.InvariantCulture),
            workshopId.ToString(CultureInfo.InvariantCulture)));

        return candidates;
    }

    private static string? SafeVolumeRoot(string path)
    {
        try
        {
            return Path.GetPathRoot(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
