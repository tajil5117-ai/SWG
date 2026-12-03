using System.Collections.ObjectModel;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class StatsViewModel : ObservableObject, IPageLoadable
{
    private readonly ILibraryQuery _query;

    public StatsViewModel(ILibraryQuery query)
    {
        _query = query;
        Subscription = new ObservableCollection<DistributionRow>();
        Files = new ObservableCollection<DistributionRow>();
        Protection = new ObservableCollection<DistributionRow>();
        Integrity = new ObservableCollection<DistributionRow>();
        Games = new ObservableCollection<DistributionRow>();
        Issues = new ObservableCollection<DistributionRow>();
    }

    public ObservableCollection<DistributionRow> Integrity { get; }

    public ObservableCollection<DistributionRow> Games { get; }

    public ObservableCollection<DistributionRow> Issues { get; }

    public ObservableCollection<DistributionRow> Subscription { get; }

    public ObservableCollection<DistributionRow> Files { get; }

    public ObservableCollection<DistributionRow> Protection { get; }

    public string Summary { get; private set; } = "正在统计…";

    public DimensionCard SubscriptionCard => new("订阅状态", Subscription);

    public DimensionCard FileCard => new("文件状态", Files);

    public DimensionCard IntegrityCard => new("完整性", Integrity);

    public DimensionCard ProtectionCard => new("保护状态", Protection);

    public DimensionCard IssueCard => new("需要处理的问题", Issues);

    public DimensionCard GameCard => new("模组最多的游戏（前 8）", Games);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _query.ListModsAsync(5000, 0, cancellationToken).ConfigureAwait(true);
        Fill(Subscription, Group(rows, r => r.Subscription switch
        {
            Swg.Domain.Model.SubscriptionState.Subscribed => "已订阅",
            Swg.Domain.Model.SubscriptionState.NotApplicable => "外部导入（无订阅概念）",
            Swg.Domain.Model.SubscriptionState.Unsubscribed => "已取消/未订阅",
            _ => "订阅未知",
        }));

        Fill(Files, Group(rows, r => r.File switch
        {
            Swg.Domain.Model.FileState.Present => "文件存在",
            Swg.Domain.Model.FileState.Partial => "文件不完整",
            Swg.Domain.Model.FileState.Missing => "文件缺失",
            _ => "文件未知",
        }));

        Fill(Protection, Group(rows, r => r.Protection switch
        {
            Swg.Domain.Model.ProtectionState.ProtectedLink => "硬链接保护",
            Swg.Domain.Model.ProtectionState.BackupOnly => "仅独立备份",
            Swg.Domain.Model.ProtectionState.Failed => "保护失败",
            _ => "未保护",
        }));

        Fill(Integrity, Group(rows, r => r.Integrity switch
        {
            Swg.Domain.Model.IntegrityState.Verified => "校验通过",
            Swg.Domain.Model.IntegrityState.Modified => "内容已变",
            Swg.Domain.Model.IntegrityState.Unverified => "未校验",
            _ => "完整性未知",
        }));

        // 问题分布：四类会让用户“必须处理”的情况，分开数，不合并成一个健康分。
        var issues = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["文件缺失"] = rows.Count(r => r.File == Swg.Domain.Model.FileState.Missing),
            ["内容已变"] = rows.Count(r => r.Integrity == Swg.Domain.Model.IntegrityState.Modified),
            ["平台下架/疑似"] = rows.Count(r => r.Platform is Swg.Domain.Model.PlatformState.Delisted or Swg.Domain.Model.PlatformState.DelistedSuspected),
            ["保护失败"] = rows.Count(r => r.Protection == Swg.Domain.Model.ProtectionState.Failed),
        };
        Fill(Issues, issues);

        var games = await _query.ListGamesAsync(cancellationToken).ConfigureAwait(true);
        var top = games.Where(g => g.ModCount > 0)
            .OrderByDescending(g => g.ModCount)
            .Take(8)
            .ToDictionary(
                g => string.IsNullOrWhiteSpace(g.Name) ? $"App {g.AppId}" : g.Name,
                g => (int)Math.Min(g.ModCount, int.MaxValue),
                StringComparer.CurrentCulture);
        Fill(Games, top);

        var issueTotal = issues.Values.Sum();
        Summary = $"共 {rows.Count} 个模组、{games.Count(g => g.ModCount > 0)} 个游戏带模组；需要处理的问题 {issueTotal} 条。统计只做描述，不给总体健康分。";
        OnPropertyChanged(nameof(Summary));
    }

    private static Dictionary<string, int> Group(IReadOnlyList<ModRow> rows, Func<ModRow, string> key)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var k = key(row);
            map[k] = map.TryGetValue(k, out var n) ? n + 1 : 1;
        }

        return map;
    }

    private static void Fill(ObservableCollection<DistributionRow> target, Dictionary<string, int> map)
    {
        target.Clear();
        var total = map.Values.Sum();
        foreach (var pair in map.OrderByDescending(p => p.Value))
        {
            target.Add(new DistributionRow(pair.Key, pair.Value, total == 0 ? 0 : pair.Value * 100.0 / total));
        }
    }
}

public sealed class DistributionRow(string label, int count, double percent)
{
    public string Label => label;

    public string Count => count.ToString();

    public string Percent => $"{percent:0.0}%";

    public double BarWidth => Math.Max(2, percent * 4);
}

/// <summary>一张维度卡：标题 + 一组分布行。宽度固定，条长按百分比换算。</summary>
public sealed class DimensionCard(string title, IReadOnlyCollection<DistributionRow> rows)
{
    public string Title { get; } = title;

    public IReadOnlyCollection<DistributionRow> Rows { get; } = rows;
}
