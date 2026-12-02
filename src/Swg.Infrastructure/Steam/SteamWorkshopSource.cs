using Swg.Application.Abstractions;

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

    public WorkshopSourceResult ReadApp(string steamRoot, long appId)
    {
        var result = reader.ReadApp(steamRoot, appId);
        return new WorkshopSourceResult(result.AppId, result.Items, result.Issues);
    }
}
