using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Application.Restore;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>
/// 恢复向导：①选对象 → ②选来源 → ③恢复计划 → ④确认 → ⑤执行 → ⑥结果。
/// 只接受“校验通过的独立备份”；恢复成功与保护状态分开显示，不合并成一个“已恢复”。
/// </summary>
public sealed class RestoreViewModel : ObservableObject, IPageLoadable
{
    private readonly ILibraryQuery _query;
    private readonly RestoreService _restore;
    private readonly IFileTree? _tree;
    private readonly Action<string>? _navigate;

    private int _step = 1;
    private bool _busy;
    private string _status = "只有校验通过的独立备份才能作为恢复来源。";
    private BackupRowView? _selectedBackup;
    private SourceRow? _selectedSource;
    private string _planText = string.Empty;
    private string _confirmText = string.Empty;
    private string _resultText = string.Empty;
    private string _protectText = string.Empty;
    private long? _planId;
    private bool _planReady;

    public RestoreViewModel(ILibraryQuery query, RestoreService restore, IFileTree? tree = null, Action<string>? navigate = null)
    {
        _query = query;
        _restore = restore;
        _tree = tree;
        _navigate = navigate;
        Backups = [];
        Sources = [];
        Items = [];
        Plans = [];
        SelectModCommand = new RelayCommand(p => _ = SelectModAsync(p as BackupRowView), p => p is BackupRowView && !_busy);
        ChooseSourceCommand = new RelayCommand(p => SelectSource(p as SourceRow), p => p is SourceRow { Available: true } && !_busy);
        ToConfirmCommand = new RelayCommand(ToConfirm, () => _step == 3 && _planId is not null && !_busy);
        BuildPlanCommand = new RelayCommand(() => _ = BuildPlanAsync(), () => _selectedSource is not null && !_busy);
        BackCommand = new RelayCommand(GoBack, () => _step is 2 or 3 or 4 && !_busy);
        ConfirmCommand = new RelayCommand(() => _ = ConfirmAsync(), () => _step == 4 && _planId is not null && !_busy);
        RestartCommand = new RelayCommand(Restart);
        OpenProtectionCommand = new RelayCommand(() => _navigate?.Invoke("protection"), () => _navigate is not null);
    }

    // ---- 数据 ----
    public ObservableCollection<BackupRowView> Backups { get; }

    public ObservableCollection<SourceRow> Sources { get; }

    public ObservableCollection<RestoreItemRowView> Items { get; }

    public ObservableCollection<RestorePlanRowView> Plans { get; }

    public ICommand SelectModCommand { get; }

    public ICommand ChooseSourceCommand { get; }

    public ICommand ToConfirmCommand { get; }
    public ICommand BuildPlanCommand { get; }

    public ICommand BackCommand { get; }

    public ICommand ConfirmCommand { get; }

    public ICommand RestartCommand { get; }

    public ICommand OpenProtectionCommand { get; }

    // ---- 步骤 ----
    public int Step
    {
        get => _step;
        private set
        {
            if (SetProperty(ref _step, value))
            {
                RaiseStepFlags();
            }
        }
    }

    public bool IsStep1 => Step == 1;

    public bool IsStep2 => Step == 2;

    public bool IsStep3 => Step == 3;

    public bool IsStep4 => Step == 4;

    public bool IsStep5 => Step == 5;

    public bool IsStep6 => Step == 6;

    public string StepText => Step switch
    {
        1 => "第 1 步 / 共 6 步：选要恢复的模组",
        2 => "第 2 步 / 共 6 步：选恢复来源",
        3 => "第 3 步 / 共 6 步：看恢复计划",
        4 => "第 4 步 / 共 6 步：确认执行",
        5 => "第 5 步 / 共 6 步：正在执行",
        _ => "第 6 步 / 共 6 步：结果",
    };

    public string SelectedModText => _selectedBackup is null ? string.Empty : $"{_selectedBackup.Name}（AppID {_selectedBackup.AppId} / {_selectedBackup.WorkshopId}）";

    public string PlanText { get => _planText; private set => SetProperty(ref _planText, value); }

    public string ConfirmText { get => _confirmText; private set => SetProperty(ref _confirmText, value); }

    public string ResultText { get => _resultText; private set => SetProperty(ref _resultText, value); }

    public string ProtectText { get => _protectText; private set => SetProperty(ref _protectText, value); }

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (SetProperty(ref _busy, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool PlanReady { get => _planReady; private set => SetProperty(ref _planReady, value); }

    // ---- 加载 ----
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
                : $"可选 {Backups.Count} 份已校验的独立备份。";
        }
        catch (Exception ex)
        {
            Status = $"读取恢复数据失败：{ex.Message}";
        }
    }

    // ---- ① 选对象 ----
    private async Task SelectModAsync(BackupRowView? backup)
    {
        if (backup is null)
        {
            return;
        }

        _selectedBackup = backup;
        _selectedSource = null;
        IsBusy = true;
        try
        {
            var sources = await _query.ListBackupSourcesAsync(backup.ModId).ConfigureAwait(true);
            Sources.Clear();
            var priority = 1;
            foreach (var row in sources)
            {
                var available = row.VerifyState == "verified";
                Sources.Add(new SourceRow(
                    priority++,
                    "独立备份",
                    row.Root,
                    row.VerifyState == "verified" ? "已校验" : row.VerifyState == "failed" ? "校验失败" : "未校验",
                    available,
                    available ? "可用于恢复" : "结论不可靠，不能作为来源",
                    row));
            }

            // 硬链接不作为恢复来源：它和原件共用同一份数据（UI 规范 §12.5）。
            Sources.Add(new SourceRow(priority, "硬链接保护", "（与原件共用同一份数据）", "不适用", false, "不是独立副本，恢复不了被改坏的内容", null));
            Sources.Add(new SourceRow(priority + 1, "Steam 重新下载", "（重新订阅后由 Steam 拉取）", "不适用", false, "本工具不代为下载，只能给出建议", null));

            OnPropertyChanged(nameof(SelectedModText));
            Step = 2;
            Status = $"{backup.Name}：{Sources.Count(s => s.Available)} 份可用来源。";
        }
        catch (Exception ex)
        {
            Status = $"读取来源失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ---- ② 选来源 ----
    private void SelectSource(SourceRow? source)
    {
        if (source is null || !source.Available)
        {
            return;
        }

        _selectedSource = source;
        Step = 3;
        Status = $"已选来源：{source.KindText} · {source.VerifyText}。";
        _ = BuildPlanAsync();
    }

    // ---- ③ 计划 ----
    private async Task BuildPlanAsync()
    {
        if (_selectedBackup is null || _selectedSource?.Backup is null)
        {
            return;
        }

        if (_selectedBackup.AppId is not { } appId || !long.TryParse(_selectedBackup.WorkshopId, out var workshopId))
        {
            Status = "这份备份的模组缺少 AppID / WorkshopID，无法定位恢复目标。";
            return;
        }

        IsBusy = true;
        try
        {
            var backup = _selectedSource.Backup;
            var plan = await Task.Run(() => _restore.BuildPlan(backup.ModId, appId, workshopId)).ConfigureAwait(true);
            if (!plan.Planned)
            {
                Status = $"未生成计划：{plan.Reason}";
                Step = 2;
                return;
            }

            _planId = plan.PlanId;
            var planIdValue = plan.PlanId ?? 0;
            Items.Clear();
            var items = await _query.ListRestoreItemsAsync(planIdValue).ConfigureAwait(true);
            var overwrite = 0;
            foreach (var item in items)
            {
                var exists = _tree?.FileExists(item.TargetPath) ?? false;
                if (exists)
                {
                    overwrite++;
                }

                Items.Add(new RestoreItemRowView(item, exists));
            }

            PlanReady = true;
            PlanText = $"来源：{backup.Root}{Environment.NewLine}"
                       + $"目标：{plan.TargetDirectory}{Environment.NewLine}"
                       + $"文件：{plan.FileCount} 个 / {Format.Size(plan.TotalBytes)}{Environment.NewLine}"
                       + $"会覆盖已有文件：{overwrite} 个（原文件先改名留档，不直接删）";
            ConfirmText = $"即将把 {plan.FileCount} 个文件恢复到 {plan.TargetDirectory}。{Environment.NewLine}"
                          + $"其中 {overwrite} 个位置已有同名文件，会被改名成 *.swg-bak-<时间> 保留；"
                          + $"每个文件先复制到临时文件、比对 SHA-256 通过后才替换。{Environment.NewLine}"
                          + "恢复不会改变订阅状态，也不等于保护已经重建。";
            Status = $"计划 #{plan.PlanId} 已生成，等你确认。";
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

    // ---- ④→⑤→⑥ ----
    private void ToConfirm()
    {
        if (_planId is null)
        {
            return;
        }

        Step = 4;
    }

    private void GoBack()
    {
        Step = Step switch
        {
            4 => 3,
            3 => 2,
            _ => 1,
        };
        if (Step <= 2)
        {
            PlanReady = false;
            _planId = null;
        }
    }

    private async Task ConfirmAsync()
    {
        if (_planId is not { } planId)
        {
            return;
        }

        Step = 5;
        IsBusy = true;
        try
        {
            var outcome = await Task.Run(() => _restore.Execute(planId)).ConfigureAwait(true);
            var restored = outcome.Restored;
            var failed = outcome.Failed;

            ResultText = $"恢复结果：{(outcome.Status == "succeeded" ? "全部成功" : outcome.Status == "needs_review" ? "部分成功，需复核" : outcome.Status)}{Environment.NewLine}"
                         + $"成功 {restored} 个文件，失败 {failed} 个。"
                         + (outcome.Issues.Count == 0 ? string.Empty : $"{Environment.NewLine}问题：{string.Join("；", outcome.Issues)}");

            // 保护状态单独取，不和“恢复成功”混在一起；重建失败只影响这一行。
            var mod = await _query.FindModAsync(_selectedBackup?.ModId ?? 0L).ConfigureAwait(true);
            var stateText = mod is null
                ? "读不到档案"
                : StatusLabels.Protection(mod.Protection).Text;
            var rebuildText = outcome.Protection switch
            {
                null => "本次恢复未触发保护重建。",
                { Rebuilt: true, Failed: > 0 } rebuilt =>
                    $"硬链接重建部分失败：新增 {rebuilt.Linked} 个、失败 {rebuilt.Failed} 个，旧保护副本原样保留在 {rebuilt.RootPath}。",
                { Rebuilt: true } rebuilt =>
                    $"已重建硬链接：新增 {rebuilt.Linked} 个、原本有效 {rebuilt.Skipped} 个，新保护目录 {rebuilt.RootPath}，旧副本未动。",
                { } skipped => $"未重建：{skipped.Reason}",
            };
            ProtectText = $"保护状态：{stateText}。{rebuildText}";

            Step = 6;
            Status = $"计划 #{planId} 已执行。";
            await LoadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            ResultText = $"执行失败：{ex.Message}";
            ProtectText = "保护状态：未检查。";
            Step = 6;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Restart()
    {
        _selectedBackup = null;
        _selectedSource = null;
        _planId = null;
        PlanReady = false;
        Sources.Clear();
        Items.Clear();
        ResultText = string.Empty;
        ProtectText = string.Empty;
        Step = 1;
        Status = "重新开始：先选一个要恢复的模组。";
    }

    private void RaiseStepFlags()
    {
        foreach (var name in new[] { nameof(IsStep1), nameof(IsStep2), nameof(IsStep3), nameof(IsStep4), nameof(IsStep5), nameof(IsStep6), nameof(StepText) })
        {
            OnPropertyChanged(name);
        }

        CommandManager.InvalidateRequerySuggested();
    }
}

public sealed class SourceRow(int priority, string kindText, string path, string verifyText, bool available, string note, BackupRow? backup)
{
    public int Priority { get; } = priority;

    public string KindText { get; } = kindText;

    public string Path { get; } = path;

    public string VerifyText { get; } = verifyText;

    public bool Available { get; } = available;

    public string Note { get; } = note;

    public BackupRow? Backup { get; } = backup;

    public string AvailabilityText => Available ? "可用" : "不可用";

    public string AvailabilityKind => Available ? "success" : "neutral";

    public string ActionText => Available ? "用它恢复" : "—";
}

public sealed class RestoreItemRowView(RestoreItemRow row, bool exists)
{
    public string RelativePath => System.IO.Path.GetFileName(row.TargetPath);

    public string TargetPath => row.TargetPath;

    public string StateText => exists ? "将被替换（原文件留档）" : "新建";

    public string StateKind => exists ? "warning" : "success";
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
}
