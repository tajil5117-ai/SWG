using System.Globalization;

namespace Swg.Infrastructure.Steam;

/// <summary>一个 AppID 的本地游玩记录。</summary>
public sealed record PlayRecord(long? PlaytimeMinutes, DateTimeOffset? LastPlayed);

/// <summary>
/// 读 userdata/&lt;账号&gt;/config/localconfig.vdf 里的 Playtime / LastPlayed。
/// 这类数据只在本机有，读不到就返回空表 —— 空表不等于"没玩过"，只是"不知道"。
/// </summary>
public static class SteamPlaytimeReader
{
    public static IReadOnlyDictionary<long, PlayRecord> Read(string steamRoot)
    {
        var result = new Dictionary<long, PlayRecord>();
        var userdata = Path.Combine(steamRoot, "userdata");
        if (!Directory.Exists(userdata))
        {
            return result;
        }

        var config = NewestLocalConfig(userdata);
        if (config is null)
        {
            return result;
        }

        VdfNode root;
        try
        {
            root = VdfParser.ParseFile(config);
        }
        catch (VdfParseException)
        {
            return result;
        }
        catch (IOException)
        {
            return result;
        }

        var apps = root
            .GetChild("UserLocalConfigStore")?
            .GetChild("Software")?
            .GetChild("Valve")?
            .GetChild("Steam")?
            .GetChild("apps");

        if (apps is null)
        {
            return result;
        }

        foreach (var (key, child) in apps.Children)
        {
            if (!long.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var appId) || appId <= 0)
            {
                continue;
            }

            var minutes = long.TryParse(child.GetValue("Playtime"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var play)
                ? play
                : (long?)null;

            DateTimeOffset? lastPlayed = long.TryParse(child.GetValue("LastPlayed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var epoch)
                && epoch > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(epoch)
                    : null;

            if (minutes is not null || lastPlayed is not null)
            {
                result[appId] = new PlayRecord(minutes, lastPlayed);
            }
        }

        return result;
    }

    private static string? NewestLocalConfig(string userdata)
    {
        string? newest = null;
        var newestStamp = DateTime.MinValue;
        foreach (var directory in Directory.EnumerateDirectories(userdata))
        {
            var candidate = Path.Combine(directory, "config", "localconfig.vdf");
            if (!File.Exists(candidate))
            {
                continue;
            }

            var stamp = File.GetLastWriteTimeUtc(candidate);
            if (stamp > newestStamp)
            {
                newestStamp = stamp;
                newest = candidate;
            }
        }

        return newest;
    }
}
