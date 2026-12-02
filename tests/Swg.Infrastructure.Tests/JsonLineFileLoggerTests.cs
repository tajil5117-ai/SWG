using System.Text.Json;
using Swg.Infrastructure.Logging;
using Swg.Infrastructure.Time;

namespace Swg.Infrastructure.Tests;

public sealed class JsonLineFileLoggerTests : IDisposable
{
    private readonly string _directory = TestPaths.NewDirectory("logs");

    [Fact]
    public void 写入一条日志_落成单行JSON且字段齐全()
    {
        using var logger = new JsonLineFileLogger(_directory, new SystemClock());

        logger.Info("scan.finished", "扫描完成", new Dictionary<string, object?>
        {
            ["total"] = 42,
            ["failed"] = 0,
        });

        var file = Assert.Single(Directory.GetFiles(_directory, "*.jsonl"));
        var line = Assert.Single(File.ReadAllLines(file));

        using var doc = JsonDocument.Parse(line);
        Assert.Equal("Info", doc.RootElement.GetProperty("level").GetString());
        Assert.Equal("scan.finished", doc.RootElement.GetProperty("evt").GetString());
        Assert.Equal("扫描完成", doc.RootElement.GetProperty("msg").GetString());
        Assert.Equal(42, doc.RootElement.GetProperty("fields").GetProperty("total").GetInt32());
    }

    [Fact]
    public void 多条日志追加不覆盖()
    {
        using var logger = new JsonLineFileLogger(_directory, new SystemClock());

        logger.Warn("a", "一");
        logger.Warn("b", "二");

        var file = Assert.Single(Directory.GetFiles(_directory, "*.jsonl"));
        Assert.Equal(2, File.ReadAllLines(file).Length);
    }

    [Fact]
    public void 日志目录不可写时不抛异常_业务不受影响()
    {
        var blocked = Path.Combine(_directory, "blocked");
        File.WriteAllText(blocked, "占位：让同名目录无法创建");
        using var logger = new JsonLineFileLogger(blocked, new SystemClock());

        logger.Error("boom", "不应冒泡");
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
