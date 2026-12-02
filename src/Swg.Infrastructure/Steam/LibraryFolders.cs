using System.Globalization;

namespace Swg.Infrastructure.Steam;

/// <summary>一个 Steam 库根目录，以及它自报拥有的 AppId（仅作参考，不作为订阅证据）。</summary>
public sealed record SteamLibrary(string Path, IReadOnlyList<long> AppIds);

/// <summary>
/// steamapps\libraryfolders.vdf 解析器。
/// 兼容 v2（数字键 → { path, apps, contentid ... }）与 v1（数字键 → 路径字符串）两种历史格式。
/// </summary>
public static class LibraryFoldersParser
{
    public static IReadOnlyList<SteamLibrary> Parse(string text) => FromNode(VdfParser.Parse(text));

    public static IReadOnlyList<SteamLibrary> ParseFile(string path) => FromNode(VdfParser.ParseFile(path));

    public static IReadOnlyList<SteamLibrary> FromNode(VdfNode root)
    {
        var container = root.GetChild("libraryfolders") ?? root.GetChild("LibraryFolders") ?? root;
        var result = new List<SteamLibrary>();

        // v2：每个库是一个对象，路径在 path 字段
        foreach (var child in container.Children.Values)
        {
            var path = child.GetValue("path");
            if (path is null)
            {
                continue;
            }

            var appIds = new List<long>();
            var apps = child.GetChild("apps");
            if (apps is not null)
            {
                foreach (var appKey in apps.Values.Keys)
                {
                    if (long.TryParse(appKey, NumberStyles.Integer, CultureInfo.InvariantCulture, out var appId))
                    {
                        appIds.Add(appId);
                    }
                }
            }

            result.Add(new SteamLibrary(NormalizePath(path), appIds));
        }

        // v1：数字键直接映射到路径字符串
        foreach (var (key, value) in container.Values)
        {
            if (!long.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                continue;
            }

            if (!LooksLikePath(value))
            {
                continue;
            }

            result.Add(new SteamLibrary(NormalizePath(value), Array.Empty<long>()));
        }

        return result
            .Where(library => library.Path.Length > 0)
            .DistinctBy(library => library.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool LooksLikePath(string value)
        => value.Contains(":\\", StringComparison.Ordinal)
           || value.Contains(":/", StringComparison.Ordinal)
           || value.StartsWith("\\\\", StringComparison.Ordinal);

    private static string NormalizePath(string path)
        => path.Trim().TrimEnd('\\', '/');
}
