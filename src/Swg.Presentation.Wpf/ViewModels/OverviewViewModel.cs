using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Application.Library;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>
/// 总览。一屏之内要回答四个问题：装了几个游戏、发现几个模组、保护了多少、有没有要处理的。
/// 扫描入口放在首屏，并且第一次打开（一条档案都没有）时直接把话说清楚。
/// </summary>
public sealed class OverviewViewModel : ObservableObject
{
    private readonly ILibraryQuery _query;
    private readonly IClock _clock;
    private readonly LibraryScanService? _scan;
    private readonly IScanSessionStore? _sessions;
    private readonly Action<string>? _navigate;

    private bool _loaded;
    private bool _busy;
    private string _gameCount = "—";
    private string _modCount = "—";
    private string _protectedCount = "—";
    private string _attentionCount = "—";
    private string _summary = "正在读取资料库…";
    private string _attentionHint = string.Empty;
    private string _lastScanTime = "还没有扫描记录";
    private string _lastScanDetail = "点右上角「立即扫描」，程序只读取 Steam 目录，不改任何文件。";
    private string _lastScanStatus = "未扫描";
    private string _lastScanKind = "neutral";
    private double _lastScanProgress;
    private bool _needsFirstScan;
    private bool _hasAttention;
    private bool _hasTopGames;
    private string _scanButtonText = "立即扫描";

    public OverviewViewModel(
        ILibraryQuery query,
        IClock clock,
        LibraryScanService? scan = null,
        IScanSessionStore? sessions = null,
        Action<string>? navigate = null)
    {
        _query = query;
        _clock = clock;
        _scan = scan;
        _sessions = sessions;
        _navigate = navigate;
        ScanCommand = new RelayCommand(() => _ = ScanAsync(), () => !_busy);
        ProtectCommand = new RelayCommand(() => _ = ScanAsync(true), () => !_busy);
        OpenModsCommand = new RelayCommand(() => _navigate?.Invoke("mods"));
        OpenProtectionCommand = new RelayCommand(() => _navigate?.Invoke("protection"));
        OpenRestoreCommand = new RelayCommand(() => _navigate?.Invoke("restore"));
        OpenGamesCommand = new RelayCommand(() => _navigate?.Invoke("games"));
        OpenScansCommand = new RelayCommand(() => _navigate?.Invoke("scan"));
    }

/// <summary>总览里的一行“某个游戏有多少模组”。</summary>
public sealed class TopGameRow(long appId, string name, long modCount, Action open)
{
    public long AppId { get; } = appId;

    public string Name { get; } = name;

    public string ModCountText { get; } = $"{modCount} 个模组";

    public ICommand OpenCommand { get; } = new RelayCommand(open);
}

    public ObservableCollection<ModRowViewModel> Attention { get; } = [];

    public ObservableCollection<string> RecentOperations { get; } = [];

    /// <summary>模组最多的五个游戏；点一行就去模组页只看它。</summary>
    public ObservableCollection<TopGameRow> TopGames { get; } = [];

    public ICommand ScanCommand { get; }

    /// <summary>首页单独的“建立硬链接保护”：本质是带自动保护的一次快速扫描，但结果直接说清建了几个。</summary>
    public ICommand ProtectCommand { get; }

    private string _protectButtonText = "建立硬链接保护";
    public string ProtectButtonText { get => _protectButtonText; private set => SetProperty(ref _protectButtonText, value); }

    private string _protectResult = string.Empty;
    public string ProtectResult { get => _protectResult; private set => SetProperty(ref _protectResult, value); }

    public bool HasProtectResult => !string.IsNullOrEmpty(ProtectResult);

    public ICommand OpenModsCommand { get; }

    public ICommand OpenProtectionCommand { get; }

    public ICommand OpenRestoreCommand { get; }

    public ICommand OpenGamesCommand { get; }

    public ICommand OpenScansCommand { get; }

    public string GameCount { get => _gameCount; private set => SetProperty(ref _gameCount, value); }

    public string ModCount { get => _modCount; private set => SetProperty(ref _modCount, value); }

    public string ProtectedCount { get => _protectedCount; private set => SetProperty(ref _protectedCount, value); }

    public string AttentionCount { get => _attentionCount; private set => SetProperty(ref _attentionCount, value); }

    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }

    public string AttentionHint { get => _attentionHint; private set => SetProperty(ref _attentionHint, value); }

    public string LastScanTime { get => _lastScanTime; private set => SetProperty(ref _lastScanTime, value); }

    public string LastScanDetail { get => _lastScanDetail; private set => SetProperty(ref _lastScanDetail, value); }

    public string LastScanStatus { get => _lastScanStatus; private set => SetProperty(ref _lastScanStatus, value); }

    public string LastScanKind { get => _lastScanKind; private set => SetProperty(ref _lastScanKind, value); }

    public double LastScanProgress { get => _lastScanProgress; private set => SetProperty(ref _lastScanProgress, value); }

    public bool NeedsFirstScan { get => _needsFirstScan; private set => SetProperty(ref _needsFirstScan, value); }

    public bool HasAttention { get => _hasAttention; private set => SetProperty(ref _hasAttention, value); }

    public bool HasTopGames { get => _hasTopGames; private set => SetProperty(ref _hasTopGames, value); }

    public string ScanButtonText { get => _scanButtonText; private set => SetProperty(ref _scanButtonText, value); }

    public bool IsBusy { get => _busy; private set { if (SetProperty(ref _busy, value)) { CommandManager.InvalidateRequerySuggested(); } } }

    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_loaded)
        {
            return;
        }

        await LoadAsync(cancellationToken).ConfigureAwait(true);
        _loaded = true;
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            var stats = await _query.GetStatsAsync(cancellationToken).ConfigureAwait(true);
            GameCount = stats.GameCount.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            ModCount = stats.ModCount.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            ProtectedCount = stats.Protected.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            AttentionCount = stats.NeedsAttention.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);

            Attention.Clear();
            foreach (var row in await _query.ListAttentionAsync(6, cancellationToken).ConfigureAwait(true))
            {
                Attention.Add(new ModRowViewModel(row));
            }

            HasAttention = Attention.Count > 0;
            AttentionHint = stats.NeedsAttention == 0
                ? "没有需要处理的问题项。"
                : $"共 {stats.NeedsAttention} 项需要处理，下面列出前 {Attention.Count} 项。";

            await LoadLastScanAsync(cancellationToken).ConfigureAwait(true);

            RecentOperations.Clear();
            var operations = await _query.ListRecentOperationsAsync(6, cancellationToken).ConfigureAwait(true);
            foreach (var operation in operations)
            {
                var local = operation.At.ToLocalTime().ToString("MM-dd HH:mm", System.Globalization.CultureInfo.CurrentCulture);
                RecentOperations.Add($"{local}　{operation.Action}　{operation.Result}");
            }

            if (operations.Count == 0)
            {
                RecentOperations.Add("还没有操作记录");
            }

            TopGames.Clear();
            var games = await _query.ListGamesAsync(cancellationToken).ConfigureAwait(true);
            foreach (var game in games.Where(g => g.ModCount > 0).OrderByDescending(g => g.ModCount).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).Take(5))
            {
                TopGames.Add(new TopGameRow(game.AppId, game.Name, game.ModCount, () => _navigate?.Invoke($"mods:{game.AppId}|{Uri.EscapeDataString(game.Name)}")));
            }

            HasTopGames = TopGames.Count > 0;
            NeedsFirstScan = stats.ModCount == 0 && stats.GameCount == 0;
            Summary = stats.GameCount == 0 && stats.ModCount == 0
                ? "资料库还是空的——先扫一次，才能看到你的游戏和工坊模组。"
                : $"{stats.GameCount} 个已安装游戏 · {stats.ModCount} 个模组 · 订阅 {stats.Subscribed} · 订阅待确认 {stats.UnknownSubscription}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadLastScanAsync(CancellationToken cancellationToken)
    {
        var rows = await _query.ListScanSessionsAsync(1, cancellationToken).ConfigureAwait(true);
        var last = rows.Count > 0 ? rows[0] : null;
        if (last is null)
        {
            LastScanTime = "还没有扫描记录";
            LastScanDetail = "第一次扫描会用 1 秒左右读取 Steam 的库清单与工坊目录。";
            LastScanStatus = "未扫描";
            LastScanKind = "neutral";
            LastScanProgress = 0;
            return;
        }

        LastScanTime = last.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.CurrentCulture);
        LastScanStatus = last.Status switch
        {
            "succeeded" => "已完成",
            "failed" => "失败",
            "interrupted" => "中断",
            _ => last.Status,
        };
        LastScanKind = last.Status switch
        {
            "succeeded" => "success",
            "failed" => "danger",
            "interrupted" => "warning",
            _ => "neutral",
        };
        LastScanProgress = last.Status == "succeeded" ? 100 : 0;
        LastScanDetail = last.Status == "succeeded"
            ? $"扫了 {last.FilesScanned} 个模组条目 · 发现 {last.IssuesFound} 个问题"
            : last.Error ?? "这次扫描没有正常结束，可以再跑一次。";
    }

    private async Task ScanAsync(bool explicitProtect = false)
    {
        if (_scan is null)
        {
            return;
        }

        IsBusy = true;
        ScanButtonText = "扫描中…";
        ProtectButtonText = explicitProtect ? "保护中…" : "建立硬链接保护";
        var startedAt = _clock.UtcNow;
        long? sessionId = null;
        try
        {
            sessionId = _sessions is null ? null : await _sessions.StartAsync("quick", startedAt).ConfigureAwait(true);
            // 扫描里大量同步文件 IO 与哈希，放线程池，界面继续响应。
            var summary = await Task.Run(() => _scan.ScanAsync(true)).ConfigureAwait(true);

            if (sessionId is not null && _sessions is not null)
            {
                await _sessions.FinishAsync(
                    sessionId.Value,
                    _clock.UtcNow,
                    "succeeded",
                    summary.ItemCount,
                    summary.Issues.Count,
                    null).ConfigureAwait(true);
            }

            ProtectResult = explicitProtect
                ? summary.Protected == 0 && summary.ProtectFailed == 0 && summary.ProtectSkippedByPolicy == 0
                    ? "这次没有需要新建硬链接的模组（已保护的会跳过）。"
                    : $"已建立 {summary.Protected} 个硬链接，跳过 {summary.ProtectSkippedByPolicy} 个（策略关掉），失败 {summary.ProtectFailed} 个。"
                : string.Empty;
            OnPropertyChanged(nameof(HasProtectResult));

            _loaded = false;
            await LoadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            if (sessionId is not null && _sessions is not null)
            {
                await _sessions.FinishAsync(sessionId.Value, _clock.UtcNow, "failed", 0, 0, ex.Message).ConfigureAwait(true);
            }

            LastScanStatus = "失败";
            LastScanKind = "danger";
            LastScanDetail = ex.Message;
        }
        finally
        {
            ScanButtonText = "立即扫描";
            ProtectButtonText = "建立硬链接保护";
            IsBusy = false;
        }
    }
}

/// <summary>总览里的一行“某个游戏有多少模组”；点它跳到模组页并只看这个游戏。</summary>
public sealed class TopGameRow(long appId, string name, long modCount, Action open)
{
    public long AppId { get; } = appId;

    public string Name { get; } = name;

    public string ModCountText { get; } = $"{modCount} 个模组";

    public ICommand OpenCommand { get; } = new RelayCommand(open);
}
