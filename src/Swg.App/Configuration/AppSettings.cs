using System.IO;
using System.Text.Json;

namespace Swg.App.Configuration;

/// <summary>
/// 配置只读自 appsettings.json；运行期可变配置在 P2 迁入数据库并与 JSON 二选一作为权威，
/// 当前阶段 JSON 是唯一来源，不写回。
/// </summary>
public sealed record AppSettings(
    string DataRoot,
    string LogDirectory,
    bool DarkTheme,
    int ProbeMinIntervalSeconds = 2,
    int MaxProbesPerScan = 200,
    int EvidenceIntervalHours = 6)
{
    public static AppSettings Load(string baseDirectory)
    {
        var path = Path.Combine(baseDirectory, "appsettings.json");
        var fallbackRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SWG");

        if (!File.Exists(path))
        {
            return new AppSettings(fallbackRoot, Path.Combine(fallbackRoot, "logs"), true);
        }

        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream);
        var app = document.RootElement.TryGetProperty("app", out var a) ? a : default;

        // SWG_DATA_ROOT 优先级最高：便携运行与本机排障用，也用于把日志落到隔离目录。
        var overridden = Environment.GetEnvironmentVariable("SWG_DATA_ROOT");
        var dataRoot = string.IsNullOrWhiteSpace(overridden)
            ? Expand(Read(app, "dataRoot", fallbackRoot))
            : Path.GetFullPath(overridden);
        var logSub = Read(app, "logSubdirectory", "logs");
        var theme = Read(app, "theme", "dark");
        var network = document.RootElement.TryGetProperty("network", out var n) ? n : default;
        var probe = document.RootElement.TryGetProperty("probe", out var pr) ? pr : default;

        return new AppSettings(
            dataRoot,
            Path.Combine(dataRoot, logSub),
            !string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase),
            ReadInt(network, "probeMinIntervalSeconds", 2),
            ReadInt(network, "maxProbesPerScan", 200),
            ReadInt(probe, "evidenceIntervalHours", 6));
    }

    private static string Read(JsonElement element, string name, string fallback)
        => element.ValueKind == JsonValueKind.Object
           && element.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? fallback
            : fallback;

    private static int ReadInt(JsonElement element, string name, int fallback)
        => element.ValueKind == JsonValueKind.Object
           && element.TryGetProperty(name, out var value)
           && value.TryGetInt32(out var number)
            ? number
            : fallback;

    private static string Expand(string value)
        => Environment.ExpandEnvironmentVariables(value);
}
