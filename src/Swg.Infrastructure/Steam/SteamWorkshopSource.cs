using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Steam;

/// <summary>
/// <see cref="IWorkshopSource"/> 的实现：把 P3 的只读读取器包装成应用层端口。
/// 这一层只做"翻译"，不加任何业务判断 —— 判断留在应用层，证据留在读取器。
/// </summary>
public sealed class SteamWorkshopSource(SteamWorkshopReader reader) : IWorkshopSource
{
    public SteamLocation? Locate()
    {
        var installation = SteamInstallLocator.Locate(explicitRoot: null, extraCandidates: null);
        return installation is null ? null : new SteamLocation(installation.RootPath, installation.Source);
    }

    public IReadOnlyList<WorkshopLibrary> ListLibraries(string steamRoot)
        => reader.ListLibraries(steamRoot)
            .Select(library => new WorkshopLibrary(library.Path, library.AppIds.Count))
            .ToList();

    public bool IsLibraryOnline(string libraryPath) => Directory.Exists(Path.Combine(libraryPath, "steamapps"));

    public IReadOnlyList<long> ListAppIds(string steamRoot) => reader.ListAppIds(steamRoot);

    public IReadOnlyList<InstalledGame> ListInstalledGames(string steamRoot)
    {
        var seenAt = DateTimeOffset.UtcNow;
        var play = SteamPlaytimeReader.Read(steamRoot);
        var games = new List<InstalledGame>();
        foreach (var library in reader.ListLibraries(steamRoot))
        {
            var steamapps = Path.Combine(library.Path, "steamapps");
            if (!Directory.Exists(steamapps))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf", SearchOption.TopDirectoryOnly))
            {
                var game = AppManifestFile.ParseFile(file, library.Path, seenAt);
                if (game is null)
                {
                    continue;
                }

                play.TryGetValue(game.AppId, out var record);
                games.Add(game with
                {
                    PlaytimeMinutes = record?.PlaytimeMinutes,
                    LastPlayed = record?.LastPlayed,
                    CoverPath = FindCover(library.Path, game.AppId),
                });
            }
        }

        return games;
    }

    /// <summary>封面用 1:1 裁切，取竖版库图（library_600x900）；没有就返回 null，界面画占位。</summary>
    private static string? FindCover(string libraryPath, long appId)
    {
        var directory = Path.Combine(libraryPath, "appcache", "librarycache", appId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (!Directory.Exists(directory))
        {
            return null;
        }

        string[] candidates = ["library_600x900.jpg", "library_600x900_2x.jpg", "header.jpg", "library_capsule.jpg"];
        foreach (var name in candidates)
        {
            var path = Path.Combine(directory, name);
            if (File.Exists(path))
            {
                return path;
            }
        }

        // 老库/未浏览过的游戏没有固定文件名，只有 <hash>.jpg；取其中最大的一张当封面。
        try
        {
            return Directory.EnumerateFiles(directory, "*.jpg", SearchOption.TopDirectoryOnly)
                .Select(path => new FileInfo(path))
                .Where(info => info.Length > 4 * 1024)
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

    public WorkshopSourceResult ReadApp(string steamRoot, long appId)
    {
        var result = reader.ReadApp(steamRoot, appId);
        return new WorkshopSourceResult(result.AppId, result.Items, result.Issues);
    }
}
