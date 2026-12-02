using Swg.Infrastructure.Steam;
using Xunit;

namespace Swg.Infrastructure.Tests;

public sealed class LibraryFoldersTests
{
    [Fact]
    public void 解析v2格式并读出apps()
    {
        const string text = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"C:\\Program Files (x86)\\Steam"
                    "label"		""
                    "contentid"		"123"
                    "totalsize"		"0"
                    "apps"
                    {
                        "730"		"30000000000"
                        "570"		"1000"
                    }
                }
                "1"
                {
                    "path"		"E:\\SteamLibrary"
                    "apps" { "4000" "500" }
                }
            }
            """;

        var libraries = LibraryFoldersParser.Parse(text);

        Assert.Equal(2, libraries.Count);
        Assert.Equal("C:\\Program Files (x86)\\Steam", libraries[0].Path);
        Assert.Equal(new long[] { 730, 570 }, libraries[0].AppIds);
        Assert.Equal("E:\\SteamLibrary", libraries[1].Path);
    }

    [Fact]
    public void 兼容v1的数字键路径格式()
    {
        const string text = """
            "LibraryFolders"
            {
                "TimeNextStatsReport"		"1700000000"
                "ContentStatsID"		"123456789"
                "1"		"D:\\SteamLibrary"
                "2"		"E:\\Games\\SteamLibrary"
            }
            """;

        var libraries = LibraryFoldersParser.Parse(text);

        Assert.Equal(2, libraries.Count);
        Assert.Contains(libraries, library => library.Path == "D:\\SteamLibrary");
        Assert.Contains(libraries, library => library.Path == "E:\\Games\\SteamLibrary");
    }

    [Fact]
    public void 去掉路径尾部反斜杠并去重()
    {
        const string text = """
            "libraryfolders"
            {
                "0" { "path" "D:\\SteamLibrary\\" }
                "1" { "path" "d:\\steamlibrary" }
            }
            """;

        var libraries = LibraryFoldersParser.Parse(text);

        Assert.Single(libraries);
        Assert.Equal("D:\\SteamLibrary", libraries[0].Path);
    }

    [Fact]
    public void 没有库时返回空集合()
    {
        Assert.Empty(LibraryFoldersParser.Parse("""
            "libraryfolders" { }
            """));
    }
}
