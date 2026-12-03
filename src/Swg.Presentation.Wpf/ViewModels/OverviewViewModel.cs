using System.Collections.ObjectModel;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class OverviewViewModel(ILibraryQuery query, IClock clock) : ObservableObject
{
    private bool _loaded;
    private bool _busy;
    private string _modCount = "—";
    private string _attentionCount = "—";
    private string _protectedCount = "—";
    private string _backupCount = "—";
    private string _summary = "正在读取资料库…";
    private string _attentionHint = string.Empty;

    public ObservableCollection<ModRowViewModel> Attention { get; } = [];

    public ObservableCollection<string> RecentOperations { get; } = [];

    public string ModCount { get => _modCount; private set => SetProperty(ref _modCount, value); }

    public string AttentionCount { get => _attentionCount; private set => SetProperty(ref _attentionCount, value); }

    public string ProtectedCount { get => _protectedCount; private set => SetProperty(ref _protectedCount, value); }

    public string BackupCount { get => _backupCount; private set => SetProperty(ref _backupCount, value); }

    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }

    public string AttentionHint { get => _attentionHint; private set => SetProperty(ref _attentionHint, value); }

    public bool IsBusy { get => _busy; private set => SetProperty(ref _busy, value); }

    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_loaded)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var stats = await query.GetStatsAsync(cancellationToken).ConfigureAwait(true);
            ModCount = stats.ModCount.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            AttentionCount = stats.NeedsAttention.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            ProtectedCount = stats.Protected.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            BackupCount = stats.VerifiedBackups.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);

            Attention.Clear();
            foreach (var row in await query.ListAttentionAsync(6, cancellationToken).ConfigureAwait(true))
            {
                Attention.Add(new ModRowViewModel(row));
            }

            AttentionHint = Attention.Count == 0 ? "没有需要处理的问题项。" : $"共 {stats.NeedsAttention} 项需要处理，下面列出前 {Attention.Count} 项。";

            RecentOperations.Clear();
            var operations = await query.ListRecentOperationsAsync(6, cancellationToken).ConfigureAwait(true);
            foreach (var operation in operations)
            {
                var local = operation.At.ToLocalTime().ToString("MM-dd HH:mm", System.Globalization.CultureInfo.CurrentCulture);
                RecentOperations.Add($"{local}　{operation.Action}　{operation.Result}");
            }

            if (operations.Count == 0)
            {
                RecentOperations.Add("还没有操作记录");
            }

            Summary = stats.Subscribed == 0 && stats.ModCount == 0
                ? "资料库是空的，先做一次扫描"
                : $"共 {stats.ModCount} 个模组，订阅 {stats.Subscribed}，订阅待确认 {stats.UnknownSubscription}，已验证独立备份 {stats.VerifiedBackups} 份";

            _loaded = true;
        }
        finally
        {
            IsBusy = false;
        }

        _ = clock;
    }
}
