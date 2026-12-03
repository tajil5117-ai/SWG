using System.Globalization;
using System.IO;

namespace Swg.Infrastructure.Steam;

/// <summary>
/// 库封面查找：Steam 把库图缓存在 <c>appcache/librarycache/&lt;appid&gt;/</c> 下，
/// 新版还会再套一层哈希目录（<c>.../&lt;appid&gt;/&lt;sha1&gt;/library_600x900.jpg</c>）。
/// 缓存只落在主 Steam 目录，装在其它库（F:\SteamLibrary 之类）的游戏自己目录里没有 appcache，
/// 所以这里按「游戏所在库 → Steam 根」的顺序找，找到第一张能用的就返回。
/// 找不到返回 null，界面画占位块，不假装有图。
/// </summary>
public static class SteamLibraryArt
{
    /// <summary>按优先级排：竖版库图最贴合 1:1 裁切，其次头图，最后胶囊图。</summary>
    private static readonly string[] PreferredNames =
    [
        "library_600x900.jpg",
        "library_600x900_2x.jpg",
        "header.jpg",
        "library_header.jpg",
        "library_capsule.jpg",
    ];

    /// <summary>小于这个体积的多半是占位/模糊小图，不当封面用。</summary>
    private const long MinimumBytes = 4 * 1024;

    public static string? FindCover(string? steamRoot, string? libraryPath, long appId)
    {
        var id = appId.ToString(CultureInfo.InvariantCulture);
        var roots = new List<string>();

        void AddRoot(string? basePath)
        {
            if (string.IsNullOrWhiteSpace(basePath))
            {
                return;
            }

            var directory = Path.Combine(basePath, "appcache", "librarycache", id);
            if (Directory.Exists(directory) &&
                !roots.Contains(directory, StringComparer.OrdinalIgnoreCase))
            {
                roots.Add(directory);
            }
        }

        AddRoot(libraryPath);
        AddRoot(steamRoot);

        foreach (var root in roots)
        {
            foreach (var name in PreferredNames)
            {
                var hit = FindByName(root, name);
                if (hit is not null)
                {
                    return hit;
                }
            }

            var fallback = LargestUsableJpg(root);
            if (fallback is not null)
            {
                return fallback;
            }
        }

        return null;
    }

    private static string? FindByName(string root, string fileName)
    {
        try
        {
            // 先看顶层：老格式直接把 <名字>.jpg 放在 appid 目录；
            // 再往下找一层哈希目录：新格式的真实位置。
            var top = Path.Combine(root, fileName);
            if (File.Exists(top) && new FileInfo(top).Length >= MinimumBytes)
            {
                return top;
            }

            return Directory
                .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(path => string.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase))
                .Select(path => new FileInfo(path))
                .Where(info => info.Length >= MinimumBytes)
                .OrderBy(info => info.FullName.Length)
                .Select(info => info.FullName)
                .FirstOrDefault();
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? LargestUsableJpg(string root)
    {
        try
        {
            return Directory
                .EnumerateFiles(root, "*.jpg", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .Where(info => info.Length >= MinimumBytes)
                .Where(info => !info.Name.Contains("blur", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(info => info.Length)
                .Select(info => info.FullName)
                .FirstOrDefault();
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
