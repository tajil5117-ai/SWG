using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Application.Library;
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

    public ScansViewModel(ILibraryQuery query, LibraryScanService scan, IScanSessionStore sessions, IClock clock)
    {
        _query = query;
        _scan = scan;
        _sessions = sessions;
        _clock = clock;
        Sessions = new ObservableCollection<ScanSessionRowView>();
        StartQuickCommand = new RelayCommand(_ => _ = StartQuickAsync(), _ => !_busy);
        RefreshCommand = new RelayCommand(_ => _ = LoadAsync());
    }

    public ObservableCollection<ScanSessionRowView> Sessions { get; }

    public ICommand StartQuickCommand { get; }

    public ICommand RefreshCommand { get; }

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public bool IsBusy { get => _busy; private set { if (SetProperty(ref _busy, value)) { CommandManager.InvalidateRequerySuggested(); } } }

    public string LastResult
    {
        get => _lastResult;
        private set => SetProperty(ref _lastResult, value);
    }

    private string _lastResult = "还没有跑过扫描。";

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _query.ListScanSessionsAsync(200, cancellationToken).ConfigureAwait(true);
        Sessions.Clear();
        foreach (var row in rows)
        {
            Sessions.Add(new ScanSessionRowView(row));
        }
    }

    private async Task StartQuickAsync()
    {
        IsBusy = true;
        var startedAt = _clock.UtcNow;
        long? sessionId = null;
        try
        {
            sessionId = await _sessions.StartAsync("quick", startedAt).ConfigureAwait(true);
            var summary = await Task.Run(() => _scan.ScanAsync(CancellationToken.None)).ConfigureAwait(true);
            await _sessions.FinishAsync(sessionId.Value, _clock.UtcNow,
                summary.SteamLocated ? "succeeded" : "failed",
                summary.ItemCount, summary.Issues.Count,
                summary.SteamLocated ? null : "没有找到 Steam 安装目录").ConfigureAwait(true);

            LastResult = summary.SteamLocated
                ? $"本次扫描：{summary.AppCount} 个游戏 / {summary.ItemCount} 个物品，新增 {summary.Created}，更新 {summary.Updated}，问题 {summary.Issues.Count} 条，用时 {summary.Duration.TotalSeconds:0.0} 秒。"
                : "本次扫描：没找到 Steam 安装目录，未改动任何档案。";
            Status = LastResult;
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
