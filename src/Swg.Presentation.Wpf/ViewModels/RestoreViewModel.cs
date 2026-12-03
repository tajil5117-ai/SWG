using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Application.Restore;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class RestoreViewModel : ObservableObject, IPageLoadable
{
    private readonly ILibraryQuery _query;
    private readonly RestoreService _restore;
    private string _status = "只有校验通过的独立备份才能作为恢复来源。";
    private string? _pendingPlanText;
    private long? _pendingPlanId;
    private bool _busy;

    public RestoreViewModel(ILibraryQuery query, RestoreService restore)
    {
        _query = query;
        _restore = restore;
        Backups = new ObservableCollection<BackupRowView>();
        Plans = new ObservableCollection<RestorePlanRowView>();
        PlanCommand = new RelayCommand(p => _ = CreatePlanAsync(p as BackupRowView), p => p is BackupRowView && !_busy);
        ExecuteCommand = new RelayCommand(p => _ = ExecuteAsync(p as RestorePlanRowView), p => p is RestorePlanRowView && !_busy);
        ConfirmCommand = new RelayCommand(_ => _ = ConfirmAsync(), _ => _pendingPlanId is not null && !_busy);
        CancelCommand = new RelayCommand(_ => ClearPending(), _ => _pendingPlanId is not null);
    }

    public ObservableCollection<BackupRowView> Backups { get; }

    public ObservableCollection<RestorePlanRowView> Plans { get; }

    public ICommand PlanCommand { get; }

    public ICommand ExecuteCommand { get; }

    public ICommand ConfirmCommand { get; }

    public ICommand CancelCommand { get; }

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public string? PendingPlanText { get => _pendingPlanText; private set => SetProperty(ref _pendingPlanText, value); }

    public bool HasPending => _pendingPlanId is not null;

    public bool IsBusy { get => _busy; private set { if (SetProperty(ref _busy, value)) { CommandManager.InvalidateRequerySuggested(); } } }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var backups = await _query.ListBackupsAsync(500, cancellationToken).ConfigureAwait(true);
            Backups.Clear();
            foreach (var row in backups.Where(b => b.VerifyState == "verified"))
            {
                Backups.Add(new BackupRowView(row));
            }

            var plans = await _query.ListRestorePlansAsync(200, cancellationToken).ConfigureAwait(true);
            Plans.Clear();
            foreach (var row in plans)
            {
                Plans.Add(new RestorePlanRowView(row));
            }

            Status = Backups.Count == 0
                ? "没有可用的恢复来源：独立备份必须先通过 SHA-256 校验。"
                : $"可用恢复来源 {Backups.Count} 份（全部已校验）。";
        }
        catch (Exception ex)
        {
            Status = $"读取恢复数据失败：{ex.Message}";
        }
    }

    private async Task CreatePlanAsync(BackupRowView? backup)
    {
        if (backup is null || backup.AppId is null || backup.WorkshopId is null)
        {
            Status = "这份备份的模组缺少 AppID / WorkshopID，无法定位恢复目标。";
            return;
        }

        IsBusy = true;
        try
        {
            var plan = await Task.Run(() => _restore.BuildPlan(backup.ModId, backup.AppId.Value, long.Parse(backup.WorkshopId))).ConfigureAwait(true);
            if (plan.Planned)
            {
                Status = $"已生成恢复计划 #{plan.PlanId}：{plan.FileCount} 个文件 / {Format.Size(plan.TotalBytes)}，目标 {plan.TargetDirectory}。确认后才会动文件。";
                await LoadAsync().ConfigureAwait(true);
            }
            else
            {
                Status = $"未生成计划：{plan.Reason}";
            }
        }
        catch (Exception ex)
        {
            Status = $"生成计划失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private Task ExecuteAsync(RestorePlanRowView? plan)
    {
        if (plan is null)
        {
            return Task.CompletedTask;
        }

        _pendingPlanId = plan.Id;
        PendingPlanText = $"计划 #{plan.Id}：{plan.TotalFiles} 个文件 / {plan.TotalSize}，状态 {plan.Status}。执行时会先把原文件改名留档，再逐文件校验后替换。";
        OnPropertyChanged(nameof(HasPending));
        CommandManager.InvalidateRequerySuggested();
        return Task.CompletedTask;
    }

    private async Task ConfirmAsync()
    {
        if (_pendingPlanId is not { } id)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var outcome = await Task.Run(() => _restore.Execute(id)).ConfigureAwait(true);
            Status = $"计划 #{id} 执行结果：{outcome.Status}，成功 {outcome.Restored} 个，失败 {outcome.Failed} 个。"
                     + (outcome.Issues.Count == 0 ? string.Empty : "问题：" + string.Join("；", outcome.Issues));
            ClearPending();
            await LoadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Status = $"执行失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ClearPending()
    {
        _pendingPlanId = null;
        PendingPlanText = null;
        OnPropertyChanged(nameof(HasPending));
        CommandManager.InvalidateRequerySuggested();
    }
}

public sealed class RestorePlanRowView(RestorePlanRow row)
{
    public long Id => row.Id;

    public string CreatedAt => Format.Time(row.CreatedAt);

    public string Files => $"{row.TotalFiles} 个文件";

    public string TotalSize => Format.Size(row.TotalBytes);

    public string Status => row.Status switch
    {
        "planned" => "待确认",
        "succeeded" => "已完成",
        "needs_review" => "需复核",
        "failed" => "失败",
        _ => row.Status,
    };

    public string StatusKind => row.Status switch
    {
        "succeeded" => "success",
        "needs_review" => "danger",
        "failed" => "danger",
        _ => "neutral",
    };

    public int TotalFiles => row.TotalFiles;

    /// <summary>只有"待确认"的计划才给执行入口；已完成/需复核的计划不给假按钮。</summary>
    public bool CanExecute => row.Status == "planned";
}
