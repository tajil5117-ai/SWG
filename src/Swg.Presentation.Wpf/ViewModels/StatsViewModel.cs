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
    }

    public ObservableCollection<DistributionRow> Subscription { get; }

    public ObservableCollection<DistributionRow> Files { get; }

    public ObservableCollection<DistributionRow> Protection { get; }

    public string Summary { get; private set; } = "正在统计…";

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

        Summary = $"共 {rows.Count} 个模组。统计只做描述，不给总体健康分。";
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
