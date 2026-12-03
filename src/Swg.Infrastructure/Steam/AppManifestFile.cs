using System.Globalization;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Steam;

/// <summary>
/// steamapps/appmanifest_&lt;appid&gt;.acf：装没装、叫什么、装在哪、多大。
/// 解析失败不猜——返回 null，由调用方报“名字未知”，绝不用 AppID 冒充游戏名。
/// </summary>
public static class AppManifestFile
{
    public static InstalledGame? ParseFile(string path, string libraryPath, DateTimeOffset seenAt)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        VdfNode root;
        try
        {
            root = VdfParser.ParseFile(path);
        }
        catch (VdfParseException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }

        var appState = root.GetChild("AppState");
        if (appState is null)
        {
            return null;
        }

        var appIdText = appState.GetValue("appid");
        if (!long.TryParse(appIdText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var appId) || appId <= 0)
        {
            return null;
        }

        var name = appState.GetValue("name");
        if (string.IsNullOrWhiteSpace(name))
        {
            name = $"App {appId}";
        }

        long? size = long.TryParse(appState.GetValue("SizeOnDisk"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes)
            ? bytes
            : null;

        DateTimeOffset? updated = long.TryParse(appState.GetValue("LastUpdated"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var epoch)
            && epoch > 0
                ? DateTimeOffset.FromUnixTimeSeconds(epoch)
                : null;

        return new InstalledGame(
            appId,
            name.Trim(),
            libraryPath,
            appState.GetValue("installdir"),
            size,
            updated,
            seenAt);
    }
}
