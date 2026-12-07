using System.Text;
using Swg.Infrastructure.Steam;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// 模组展示信息（名字与图标）读的是模组自己带的文件；读不到必须返回 null，退回“工坊物品 id”，不能编。
/// </summary>
public sealed class WorkshopMetadataTests : IDisposable
{
    private readonly string _root = TestPaths.NewDirectory("mod-meta");

    public WorkshopMetadataTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void 读_descriptor_mod_里的名字()
    {
        File.WriteAllText(Path.Combine(_root, "descriptor.mod"), "version=\"1.0\"\nname=\"UI Overhaul Dynamic 中文\"\n", Encoding.UTF8);

        var result = new WorkshopMetadataReader().Read(_root);

        Assert.Equal("UI Overhaul Dynamic 中文", result.DisplayName);
    }

    [Fact]
    public void JSON_根节点是数组时不抛异常_当作没有名字()
    {
        File.WriteAllText(Path.Combine(_root, "mod.json"), "[{\"name\":\"不该被当成名字\"}]", Encoding.UTF8);

        var result = new WorkshopMetadataReader().Read(_root);

        Assert.Null(result.DisplayName);
    }

    [Fact]
    public void JSON_根节点是字符串时不抛异常_当作没有名字()
    {
        File.WriteAllText(Path.Combine(_root, "manifest.json"), "\"just-a-string\"", Encoding.UTF8);

        Assert.Null(new WorkshopMetadataReader().Read(_root).DisplayName);
    }

    [Fact]
    public void 读_project_xml_的_Title()
    {
        File.WriteAllText(Path.Combine(_root, "project.xml"), "<project><Title>Chinese Localization</Title></project>", Encoding.UTF8);

        Assert.Equal("Chinese Localization", new WorkshopMetadataReader().Read(_root).DisplayName);
    }

    [Fact]
    public void 读_Info_json_的_Name()
    {
        File.WriteAllText(Path.Combine(_root, "Info.json"), """{ "ModName": "UE4SS 辅助工具" }""", Encoding.UTF8);

        Assert.Equal("UE4SS 辅助工具", new WorkshopMetadataReader().Read(_root).DisplayName);
    }

    [Fact]
    public void 名字文件缺失时返回_null_交给界面显示工坊id()
    {
        File.WriteAllText(Path.Combine(_root, "readme.txt"), "no metadata here");

        Assert.Null(new WorkshopMetadataReader().Read(_root).DisplayName);
    }

    [Fact]
    public void 读_metadata_xml_里的名字_Isaac()
    {
        File.WriteAllText(
            Path.Combine(_root, "metadata.xml"),
            "<metadata><name>External Item Descriptions</name><directory>externaldesc</directory></metadata>",
            Encoding.UTF8);

        Assert.Equal("External Item Descriptions", new WorkshopMetadataReader().Read(_root).DisplayName);
    }

    [Fact]
    public void 子目录里的_Info_json_也能读到名字_Palworld()
    {
        var sub = Path.Combine(_root, "QuickRestart");
        Directory.CreateDirectory(sub);
        File.WriteAllText(Path.Combine(sub, "QuickRestart.json"), """{ "id": "QuickRestart", "name": "Quick Restart" }""", Encoding.UTF8);

        Assert.Equal("Quick Restart", new WorkshopMetadataReader().Read(_root).DisplayName);
    }

    [Fact]
    public void 两个以上二进制文件时不拿文件名当名字()
    {
        File.WriteAllBytes(Path.Combine(_root, "FirstMod.dll"), [0]);
        File.WriteAllBytes(Path.Combine(_root, "SecondMod.dll"), [0]);

        Assert.Null(new WorkshopMetadataReader().Read(_root).DisplayName);
    }

    [Fact]
    public void 只有一个_jar_时退回文件名_StS()
    {
        File.WriteAllBytes(Path.Combine(_root, "BaseMod.jar"), [0]);

        Assert.Equal("BaseMod", new WorkshopMetadataReader().Read(_root).DisplayName);
    }

    [Fact]
    public void 缩略图优先取_thumbnail_而不是随便一张图()
    {
        WriteImage("other.png", 4000);
        WriteImage("thumbnail.png", 2000);

        var icon = new WorkshopMetadataReader().Read(_root).IconPath;

        Assert.NotNull(icon);
        Assert.Equal("thumbnail.png", Path.GetFileName(icon));
    }

    [Fact]
    public void 空占位图_与过小文件不算图标()
    {
        WriteImage("empty thumbnail.png", 4000);
        WriteImage("tiny.png", 100);

        Assert.Null(new WorkshopMetadataReader().Read(_root).IconPath);
    }

    [Fact]
    public void 子目录里的预览图也能用()
    {
        var sub = Path.Combine(_root, "Mods", "Preview");
        Directory.CreateDirectory(sub);
        WriteImage(Path.Combine("Mods", "Preview", "preview_icon.png"), 3000);

        var icon = new WorkshopMetadataReader().Read(_root).IconPath;

        Assert.NotNull(icon);
        Assert.Equal("preview_icon.png", Path.GetFileName(icon));
    }

    private void WriteImage(string relative, int bytes)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }
}
