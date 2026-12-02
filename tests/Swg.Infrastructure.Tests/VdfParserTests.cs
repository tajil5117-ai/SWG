using Swg.Infrastructure.Steam;
using Xunit;

namespace Swg.Infrastructure.Tests;

public sealed class VdfParserTests
{
    [Fact]
    public void 解析基本键值对()
    {
        var node = VdfParser.Parse("""
            "AppWorkshop"
            {
                "appid"    "730"
                "SizeOnDisk" "123456"
            }
            """);

        var app = node.GetChild("AppWorkshop");
        Assert.NotNull(app);
        Assert.Equal("730", app.GetValue("appid"));
        Assert.Equal("123456", app.GetValue("SizeOnDisk"));
    }

    [Fact]
    public void 键名大小写不敏感()
    {
        var node = VdfParser.Parse("""
            "libraryfolders"
            {
                "0" { "path" "D:\\SteamLibrary" }
            }
            """);

        Assert.NotNull(node.GetChild("LibraryFolders"));
        Assert.Equal("D:\\SteamLibrary", node.GetChild("libraryfolders")!.GetChild("0")!.GetValue("PATH"));
    }

    [Fact]
    public void 还原反斜杠与转义引号()
    {
        var node = VdfParser.Parse("""
            "root" { "winpath" "C:\\Program Files (x86)\\Steam" "quoted" "a\"b" }
            """);

        var root = node.GetChild("root")!;
        Assert.Equal("C:\\Program Files (x86)\\Steam", root.GetValue("winpath"));
        Assert.Equal("a\"b", root.GetValue("quoted"));
    }

    [Fact]
    public void 忽略行注释()
    {
        var node = VdfParser.Parse("""
            // 顶部注释
            "a" "1" // 行尾注释
            "b" "2"
            """);

        Assert.Equal("1", node.GetValue("a"));
        Assert.Equal("2", node.GetValue("b"));
    }

    [Fact]
    public void 支持不带引号的裸值()
    {
        var node = VdfParser.Parse("""
            "appid" 730
            """);

        Assert.Equal("730", node.GetValue("appid"));
    }

    [Theory]
    [InlineData("""
        "a" { "b" "1"
        """)]
    [InlineData("""
        "a" "1" }
        """)]
    [InlineData("""
        "a
        """)]
    public void 结构错误抛解析异常(string text)
    {
        Assert.Throws<VdfParseException>(() => VdfParser.Parse(text));
    }

    [Fact]
    public void 空文本得到空节点()
    {
        var node = VdfParser.Parse(string.Empty);
        Assert.Empty(node.Values);
        Assert.Empty(node.Children);
    }
}
