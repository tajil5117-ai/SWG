using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Swg.Desktop.Infrastructure;
using Swg.Desktop.Models;
using Swg.Desktop.Services;

namespace Swg.Desktop.ViewModels;

public sealed class DistributionRow
{
    public string Label { get; init; } = "";
    public string CountText { get; init; } = "";
    public double Percent { get; init; }
    public string KindKey { get; init; } = "neutral";
}

public sealed class KpiCard
{
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
    public string Unit { get; init; } = "";
    public string Trend { get; init; } = "";
    public string TrendKey { get; init; } = "neutral";
    public string Glyph { get; init; } = "";
    public string Hint { get; init; } = "";
}

public sealed class VaultRow
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public string Mods { get; init; } = "";
    public string Size { get; init; } = "";
    public string Health { get; init; } = "";
    public string HealthKey { get; init; } = "neutral";
}

public sealed class OverviewViewModel : ObservableObject
{
    public OverviewViewModel()
    {
        var mods = MockData.BuildMods();
        Activities = new ObservableCollection<ActivityItem>(MockData.BuildActivities());
        Issues = new ObservableCollection<ScanIssue>(MockData.BuildIssues().Take(4));
        Vaults = new ObservableCollection<VaultRow>
        {
            new() { Name = "Stellar Frontier", Path = "D:\\Vaults\\stellar-frontier", Mods = "2,148", Size = "742 GB", Health = "同步", HealthKey = "success" },
            new() { Name = "Iron Meridian", Path = "E:\\Vaults\\iron-meridian", Mods = "1,402", Size = "596 GB", Health = "同步", HealthKey = "success" },
            new() { Name = "Ashen Vale", Path = "E:\\Vaults\\ashen-vale", Mods = "1,236", Size = "438 GB", Health = "3 项待处理", HealthKey = "warning" },
            new() { Name = "共享备份库", Path = "\\\\NAS-01\\workshop\\swg", Mods = "214", Size = "84 GB", Health = "同步", HealthKey = "success" }
        };

        var total = mods.Count;
        var protectedCount = mods.Count(m => m.State == ModState.Protected);
        var pending = mods.Count(m => m.State == ModState.Pending);
        var issueMods = mods.Count(m => m.State is ModState.Conflict or ModState.Missing or ModState.Modified);
        var copies = mods.Sum(m => m.CopyCount);

        TotalMods = total;
        ProtectedCount = protectedCount;
        PendingCount = pending;
        IssueMods = issueMods;
        TotalCopies = copies;
        CoveragePercent = Math.Round(protectedCount * 100.0 / total, 1);

        Kpis = new ObservableCollection<KpiCard>
        {
            new() { Label = "受管模组", Value = total.ToString("N0"), Unit = "个", Trend = "+128 本周", TrendKey = "success", Glyph = "\uE7B8", Hint = "3 个游戏 · 4 个资料库" },
            new() { Label = "已建立基线", Value = protectedCount.ToString("N0"), Unit = "个", Trend = $"{CoveragePercent}% 覆盖", TrendKey = "accent", Glyph = "\uE72E", Hint = "最近基线 10:31 写入" },
            new() { Label = "待处理异常", Value = issueMods.ToString("N0"), Unit = "项", Trend = "-14 较昨日", TrendKey = "success", Glyph = "\uE7BA", Hint = "其中 2 项需人工确认" },
            new() { Label = "资料库占用", Value = "1.86", Unit = "TB", Trend = $"{copies:N0} 份副本", TrendKey = "neutral", Glyph = "\uE7F1", Hint = "冗余占用 214 GB" }
        };

        var rows = new List<DistributionRow>
        {
            new() { Label = "已保护", CountText = $"{protectedCount:N0}", Percent = protectedCount * 100.0 / total, KindKey = "success" },
            new() { Label = "待验证", CountText = $"{pending:N0}", Percent = pending * 100.0 / total, KindKey = "neutral" },
            new() { Label = "被改动", CountText = $"{mods.Count(m => m.State == ModState.Modified):N0}", Percent = mods.Count(m => m.State == ModState.Modified) * 100.0 / total, KindKey = "warning" },
            new() { Label = "缺失", CountText = $"{mods.Count(m => m.State == ModState.Missing):N0}", Percent = mods.Count(m => m.State == ModState.Missing) * 100.0 / total, KindKey = "danger" }
        };
        Distribution = new ObservableCollection<DistributionRow>(rows);

        ProtectTrend = BuildTrend(new[] { 34, 41, 38, 52, 47, 63, 58, 71, 66, 82, 78, 96 }, 320, 76);
        ChangeTrend = BuildTrend(new[] { 18, 22, 15, 27, 31, 24, 19, 23, 17, 21, 14, 12 }, 320, 76);
    }

    public ObservableCollection<KpiCard> Kpis { get; }
    public ObservableCollection<DistributionRow> Distribution { get; }
    public ObservableCollection<ActivityItem> Activities { get; }
    public ObservableCollection<ScanIssue> Issues { get; }
    public ObservableCollection<VaultRow> Vaults { get; }

    public int TotalMods { get; }
    public int ProtectedCount { get; }
    public int PendingCount { get; }
    public int IssueMods { get; }
    public int TotalCopies { get; }
    public double CoveragePercent { get; }

    public PointCollection ProtectTrend { get; }
    public PointCollection ChangeTrend { get; }

    public string LastScanText => "今天 10:44 · 用时 2 分 41 秒";
    public string BaselineText => "v2026.12.02-01";

    private static PointCollection BuildTrend(int[] values, double width, double height)
    {
        var points = new PointCollection();
        var max = values.Max();
        var step = width / (values.Length - 1);
        for (var i = 0; i < values.Length; i++)
        {
            var x = i * step;
            var y = height - (values[i] / (double)max * (height - 8)) - 4;
            points.Add(new Point(Math.Round(x, 2), Math.Round(y, 2)));
        }
        return points;
    }
}
