using System.IO;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Services;

namespace Swg.App.Configuration;

/// <summary>设置页展示的运行时事实：全部取自真实配置与真实数据目录，不写死。</summary>
public sealed class RuntimeInfoProvider(AppSettings settings, ThemeService theme) : IRuntimeInfoProvider
{
    public RuntimeInfo Get() => new(
        Version: typeof(RuntimeInfoProvider).Assembly.GetName().Version?.ToString(3) ?? "0.1.0",
        DataRoot: settings.DataRoot,
        DatabasePath: Path.Combine(settings.DataRoot, "swg.db"),
        LogDirectory: settings.LogDirectory,
        ProbeMinIntervalSeconds: settings.ProbeMinIntervalSeconds,
        MaxProbesPerScan: settings.MaxProbesPerScan,
        EvidenceIntervalHours: settings.EvidenceIntervalHours,
        Theme: theme.IsDark ? "深色" : "浅色");
}
