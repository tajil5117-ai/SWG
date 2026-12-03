using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Application.Library;
using Swg.Application.Scanning;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class ScansViewModel : ObservableObject, IPageLoadable
{
    private readonly ILibraryQuery _query;
    private readonly LibraryScanService _scan;
    private readonly IScanSessionStore _sessions;
    private readonly IClock _clock;
    private bool _busy;
    private string _status = "扫描只读取文件系统与 ACF，不改任何模组文件。";

    private readonly IProtectionTimingStore? _timing;
    private readonly FullScanService? _fullScan;
    private CancellationTokenSource? _fullCancel;

    public ICommand FullScanCommand { get; private set; } = null!;

    public ICommand CancelFullScanCommand { get; private set; } = null!;

    private bool _isFullScanning;
    public bool IsFullScanning
    {
        get => _isFullScanning;
        private set
        {
            if (SetProperty(ref _isFullScanning, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private string _fullScanText = "完整扫描会重算每个文件的 SHA-256、对比基线、校验每份独立备份，比快速扫描慢很多。";
    public string FullScanText { get => _fullScanText; private set => SetProperty(ref _fullScanText, value); }

    private double _fullScanPercent;
    public double FullScanPercent { get => _fullScanPercent; private set => SetProperty(ref _fullScanPercent, value); }

    public ScansViewModel(
        ILibraryQuery query,
        LibraryScanService scan,
        IScanSessionStore sessions,
        IClock clock,
        IProtectionTimingStore? timing = null,
        FullScanService? fullScan = null)
    {
        _query = query;
        _scan = scan;
        _sessions = sessions;
        _timing = timing;
        _fullScan = fullScan;
        _clock = clock;
        FullScanCommand = new RelayCommand(_ => _ = RunFullScanAsync(), _ => !_isFullScanning && _fullScan is not null);
        CancelFullScanCommand = new RelayCommand(_ => _fullCancel?.Cancel(), _ => _isFullScanning);
        Sessions = new ObservableCollection<ScanSessionRowView>();
        Issues = new ObservableCollection<ScanIssueRow>();
        StartQuickCommand = new RelayCommand(_ => _ = StartQuickAsync(), _ => !_busy);
        RefreshCommand = new RelayCommand(_ => _ = LoadAsync());
    }

    public ObservableCollection<ScanSessionRowView> Sessions { get; }

    public ObservableCollection<ScanIssueRow> Issues { get; }

    public bool HasSessions => Sessions.Count > 0;

    public bool HasIssues => Issues.Count > 0;

    private async Task RunFullScanAsync()
    {
        if (_fullScan is null)
        {
            return;
        }

        _fullCancel = new CancellationTokenSource();
        IsFullScanning = true;
        FullScanPercent = 0;
        FullScanText = "完整扫描开始…";
        try
        {
            var progress = new Progress<FullScanProgress>(p =>
            {
                FullScanPercent = p.Percent;
                FullScanText = p.Text;
            });

            var startedAt = _clock.UtcNow;
            var sessionId = await _sessions.StartAsync("full", startedAt).ConfigureAwait(true);
            var summary = await _fullScan.RunAsync(progress, _fullCancel.Token).ConfigureAwait(true);
            await _sessions.FinishAsync(
                    sessionId,
                    _clock.UtcNow,
                    "succeeded",
                    summary.FilesScanned,
                    summary.Issues.Count,
                    null,
                    summary.Issues)
                .ConfigureAwait(true);

            FullScanPercent = 100;
            FullScanText = summary.OneLine;
            await LoadAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            FullScanText = "已取消。已扫的部分不作结论，文件一个没动。";
        }
        catch (Exception ex)
        {
            FullScanText = $"完整扫描失败：{ex.Message}";
        }
        finally
        {
            IsFullScanning = false;
            _fullCancel?.Dispose();
            _fullCancel = null;
        }
    }

    public string OverviewText { get; private set; } = "还没跑过扫描。";

    public string IssueSummary => Issues.Count == 0 ? "这次扫描没有记录问题。" : $"这次扫描记录了 {Issues.Count} 条问题：";

    public ICommand StartQuickCommand { get; }

    public ICommand RefreshCommand { get; }

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    /// <summary>本次扫描最多自动保护几个模组（预授权 L1，限额防止一次扫描把整块盘写爆）。</summary>
    public int AutoProtectLimit { get; set; } = 20;

    /// <summary>扫描时是否自动建硬链接保护。默认开：这是设计里的预授权动作，但界面上必须让人能关。</summary>
    public bool AutoProtect
    {
        get => _autoProtect;
        set => SetProperty(ref _autoProtect, value);
    }

    private bool _autoProtect = true;

    /// <summary>按上次实测速度给的预估；没有历史数据就明说"还没测过"，不编数字。</summary>
    private string _estimateText = "自动保护耗时：还没有实测数据，第一次跑完会给预估。";

    public string EstimateText
    {
        get => _estimateText;
        private set => SetProperty(ref _estimateText, value);
    }

    public bool IsBusy { get => _busy; private set { if (SetProperty(ref _busy, value)) { CommandManager.InvalidateRequerySuggested(); } } }

    public string LastResult
    {
        get => _lastResult;
        private set => SetProperty(ref _lastResult, value);
    }

    private string _lastResult = "还没有跑过扫描。";

    private async Task RefreshEstimateAsync()
    {
        if (_timing is null)
        {
            return;
        }

        var perMod = await _timing.GetSecondsPerModAsync().ConfigureAwait(true);
        EstimateText = perMod is null
            ? "自动保护耗时：还没有实测数据，第一次跑完会给预估。"
            : $"自动保护耗时：按上次实测每个模组约 {perMod:0.0} 秒（文件多的大模组会更慢）。";
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await RefreshEstimateAsync().ConfigureAwait(true);
        var rows = await _query.ListScanSessionsAsync(200, cancellationToken).ConfigureAwait(true);
        Sessions.Clear();
        foreach (var row in rows)
        {
            Sessions.Add(new ScanSessionRowView(row));
        }

        Issues.Clear();
        foreach (var issue in await _query.ListScanIssuesAsync(0, 200, cancellationToken).ConfigureAwait(true))
        {
            Issues.Add(issue);
        }

        var latest = rows.Count > 0 ? rows[0] : null;
        OverviewText = latest is null
            ? "还没跑过扫描。第一次扫描会读取 Steam 库清单、appmanifest 与工坊目录，大约 1 秒。"
            : $"上次扫描：{latest.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}，{latest.Kind switch { "quick" => "快速扫描", "full" => "完整扫描", _ => latest.Kind }}，" +
              $"{latest.Status switch { "succeeded" => "已完成", "failed" => "失败", "interrupted" => "中断", _ => latest.Status }}，" +
              $"扫了 {latest.FilesScanned} 个条目、发现 {latest.IssuesFound} 条问题" +
              (latest.FinishedAt is null ? "。" : $"，用时 {(latest.FinishedAt.Value - latest.StartedAt).TotalSeconds:0.0} 秒。");

        OnPropertyChanged(nameof(HasSessions));
        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(OverviewText));
        OnPropertyChanged(nameof(IssueSummary));
    }

    private async Task StartQuickAsync()
    {
        IsBusy = true;
        var startedAt = _clock.UtcNow;
        long? sessionId = null;
        try
        {
            sessionId = await _sessions.StartAsync("quick", startedAt).ConfigureAwait(true);
            var summary = await Task.Run(() => _scan.ScanAsync(AutoProtect, CancellationToken.None)).ConfigureAwait(true);
            await _sessions.FinishAsync(sessionId.Value, _clock.UtcNow,
                summary.SteamLocated ? "succeeded" : "failed",
                summary.ItemCount, summary.Issues.Count,
                summary.SteamLocated ? null : "没有找到 Steam 安装目录",
                summary.Issues).ConfigureAwait(true);

            LastResult = summary.SteamLocated
                ? $"本次扫描：{summary.AppCount} 个游戏 / {summary.ItemCount} 个物品，新增 {summary.Created}，更新 {summary.Updated}，问题 {summary.Issues.Count} 条，用时 {summary.Duration.TotalSeconds:0.0} 秒。"
                : "本次扫描：没找到 Steam 安装目录，未改动任何档案。";
            await LoadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            if (sessionId is not null)
            {
                await _sessions.FinishAsync(sessionId.Value, _clock.UtcNow, "failed", 0, 1, ex.Message).ConfigureAwait(true);
            }

            Status = $"扫描失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}

public sealed class ScanSessionRowView(ScanSessionRow row)
{
    public string StartedAt => Format.Time(row.StartedAt);

    public string FinishedAt => Format.Time(row.FinishedAt);

    public string Kind => row.Kind == "full" ? "完整扫描" : "快速扫描";

    public string Status => row.Status switch
    {
        "running" => "进行中",
        "succeeded" => "已完成",
        "failed" => "失败",
        "interrupted" => "已中断",
        _ => row.Status,
    };

    public string StatusKind => row.Status switch
    {
        "succeeded" => "success",
        "failed" => "danger",
        "interrupted" => "danger",
        _ => "neutral",
    };

    public string Files => row.FilesScanned.ToString();

    public string Issues => row.IssuesFound.ToString();

    public string Error => row.Error ?? "—";
}
