using Swg.Infrastructure.Steam;

namespace Swg.Infrastructure.Tests;

public sealed class SteamLibraryArtTests : IDisposable
{
    private readonly string _root = TestPaths.NewDirectory("steam-art");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string Steam(string sub = "Steam")
    {
        var root = Path.Combine(_root, sub);
        Directory.CreateDirectory(Path.Combine(root, "steamapps"));
        return root;
    }

    private static string WriteImage(string path, int bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    [Fact]
    public void 新版哈希子目录里的库图能找到()
    {
        var steam = Steam();
        var cache = Path.Combine(steam, "appcache", "librarycache", "281990");
        WriteImage(Path.Combine(cache, "9fb67f41aa", "library_600x900.jpg"), 8192);
        WriteImage(Path.Combine(cache, "cb4a03deab.jpg"), 658);

        var cover = SteamLibraryArt.FindCover(steam, steam, 281990);

        Assert.NotNull(cover);
        Assert.EndsWith("library_600x900.jpg", cover);
    }

    [Fact]
    public void 游戏装在别的库时回主Steam目录找图()
    {
        var steam = Steam();
        var library = Steam("SteamLibrary");
        WriteImage(Path.Combine(steam, "appcache", "librarycache", "1623730", "ff", "library_600x900.jpg"), 8192);

        var cover = SteamLibraryArt.FindCover(steam, library, 1623730);

        Assert.NotNull(cover);
        Assert.Contains("1623730", cover);
    }

    [Fact]
    public void 有竖版库图时不拿头图顶替()
    {
        var steam = Steam();
        var cache = Path.Combine(steam, "appcache", "librarycache", "241100", "aa");
        WriteImage(Path.Combine(cache, "library_hero.jpg"), 300_000);
        WriteImage(Path.Combine(cache, "library_600x900.jpg"), 8192);

        var cover = SteamLibraryArt.FindCover(steam, steam, 241100);

        Assert.NotNull(cover);
        Assert.EndsWith("library_600x900.jpg", cover);
    }

    [Fact]
    public void 只有模糊小图时返回空由界面画占位()
    {
        var steam = Steam();
        var cache = Path.Combine(steam, "appcache", "librarycache", "367520", "aa");
        WriteImage(Path.Combine(cache, "library_hero.jpg"), 2048);
        WriteImage(Path.Combine(cache, "library_hero_blur.jpg"), 9000);

        var cover = SteamLibraryArt.FindCover(steam, steam, 367520);

        Assert.Null(cover);
    }

    [Fact]
    public void 没有缓存目录时返回空()
    {
        var steam = Steam();

        Assert.Null(SteamLibraryArt.FindCover(steam, steam, 999999));
    }
}
