using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Swg.Application.Abstractions;
using Swg.Application.Mods;
using Swg.Application.Protection;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>表格一行。每行最多三个状态标签：文件、完整性、保护（UI 规范 §6.2）。</summary>
public sealed class ModRowViewModel(
    ModRow row,
    IReadOnlyDictionary<string, bool>? policy = null,
    IProtectionPolicy? policyWriter = null,
    IModRepository? mods = null,
    ProtectionService? protection = null,
    ModCleanupService? cleanup = null,
    IUserPrompt? prompt = null,
    IShellLauncher? launcher = null) : ObservableObject
{
    public ModRow Row { get; } = row;

    /// <summary>勾选 = 允许自动建硬链接（跟随上一级）；取消 = 这个模组不自动保护，扫描时跳过且不算失败。</summary>
    public bool AutoProtect
    {
        get => !IsPolicyOff;
        set
        {
            if (value == AutoProtect)
            {
                return;
            }

            IsPolicyOff = !value;
            OnPropertyChanged();
            _ = PersistPolicyAsync(value);
            AutoProtectHint = value
                ? "扫描时会自动建硬链接"
                : "已关掉自动保护：这个模组不会自动建链";
            OnPropertyChanged(nameof(AutoProtectHint));
        }
    }

    public string AutoProtectHint { get; private set; } =
        policy is not null && row.WorkshopId is not null && policy.TryGetValue(row.WorkshopId, out var off) && !off
            ? "已关掉自动保护：这个模组不会自动建链"
            : "扫描时会自动建硬链接";

    private bool IsPolicyOff { get; set; } =
        policy is not null && row.WorkshopId is not null && policy.TryGetValue(row.WorkshopId, out var disabled) && !disabled;

    private async Task PersistPolicyAsync(bool enabled)
    {
        if (policyWriter is null || row.WorkshopId is null)
        {
            return;
        }

        try
        {
            if (enabled)
            {
                await policyWriter.RemoveAsync(ProtectionPolicyScope.Mod, row.WorkshopId).ConfigureAwait(true);
            }
            else
            {
                await policyWriter.SetAsync(ProtectionPolicyScope.Mod, row.WorkshopId, false).ConfigureAwait(true);
            }
        }
        catch (Exception)
        {
            // 写不进去时界面仍显示用户的选择，但下次载入会回到库里真实状态——不做假成功。
        }
    }

    public long? AppId => Row.AppId;

    private string? _alias = row.UserDisplayName;

    /// <summary>本地起的名字 &gt; 作者原名 &gt; 工坊标题 &gt; “工坊物品 id”——不编、不翻译。</summary>
    public string Name => !string.IsNullOrWhiteSpace(_alias)
        ? _alias!
        : (string.IsNullOrWhiteSpace(row.DisplayName)
            ? (string.IsNullOrWhiteSpace(row.CatalogTitle) ? row.Name : row.CatalogTitle!)
            : row.DisplayName!);

    /// <summary>详情面板里的输入框：只改本地显示，不覆盖作者原名，扫描也不会冲掉。</summary>
    public string NameInput
    {
        get => _nameInput;
        set => SetProperty(ref _nameInput, value);
    }

    private string _nameInput = row.UserDisplayName ?? string.Empty;

    public string NameHint => string.IsNullOrWhiteSpace(_alias)
        ? "现在显示的是自动取到的名字；起一个本地名字只影响这台机器。"
        : "正在用本地名字；点「恢复自动」回到作者原名。";

    public ICommand SaveNameCommand => new RelayCommand(() => _ = SaveNameAsync(NameInput));

    public ICommand ResetNameCommand => new RelayCommand(() => _ = SaveNameAsync(null));

    private async Task SaveNameAsync(string? name)
    {
        if (mods is null)
        {
            return;
        }

        var trimmed = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        try
        {
            await mods.SetUserDisplayNameAsync(row.Id, trimmed).ConfigureAwait(true);
            _alias = trimmed;
            NameInput = trimmed ?? string.Empty;
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(NameHint));
        }
        catch (Exception)
        {
            // 写不进去就保持原样，不假装成功。
        }
    }

    /// <summary>工坊侧只读信息：能否看到、是否封禁、能否找到。查不到就明说，不当作“已下架”。</summary>
    public string WorkshopStateText { get; } = DescribeCatalog(row);

    public bool HasWorkshopState { get; } = DescribeCatalog(row).Length > 0;

    /// <summary>作者给的名字与本名不同时，把原始名放在副信息里，方便对账。</summary>
    public string OriginalName { get; } = string.IsNullOrWhiteSpace(row.DisplayName) || row.DisplayName == row.Name
        ? string.Empty
        : row.Name;

    public bool HasOriginalName { get; } = !string.IsNullOrWhiteSpace(row.DisplayName) && row.DisplayName != row.Name;

    private ImageSource? _icon;
    private bool _iconLoaded;

    /// <summary>
    /// 图标按需读：只有真正显示出来的行才去解码文件。
    /// 以前在构造函数里一次性读完 770 张，光这一步就能把界面钉住好几秒。
    /// </summary>
    public ImageSource? Icon
    {
        get
        {
            if (!_iconLoaded)
            {
                _iconLoaded = true;
                _icon = LoadIcon(Row.IconPath);
            }

            return _icon;
        }
    }

    public bool HasIcon => Icon is not null;

    public string Initial { get; } = string.IsNullOrWhiteSpace(row.DisplayName)
        ? (row.Name.Length > 0 ? row.Name[..1] : "?")
        : row.DisplayName![..1];

    public string Source => Row.AppId is { } appId && Row.WorkshopId is { } workshop
        ? $"Steam · {appId}/{workshop}"
        : "外部导入";

    public string SubscriptionText { get; } = StatusLabels.Subscription(row.Subscription).Text;

    public string SubscriptionKind { get; } = StatusLabels.Subscription(row.Subscription).Kind;

    public string FileText { get; } = StatusLabels.File(row.File).Text;

    public string FileKind { get; } = StatusLabels.File(row.File).Kind;

    public string IntegrityText { get; } = StatusLabels.Integrity(row.Integrity).Text;

    public string IntegrityKind { get; } = StatusLabels.Integrity(row.Integrity).Kind;

    private string _protectionText = StatusLabels.Protection(row.Protection).Text;
    private string _protectionKind = StatusLabels.Protection(row.Protection).Kind;

    public string ProtectionText => _protectionText;

    public string ProtectionKind => _protectionKind;

    /// <summary>这个模组属于哪个游戏；读不到游戏名就退成 AppID，不假装知道。</summary>
    public string GameText => Row.GameName
        ?? (Row.AppId is { } appId ? $"未识别的游戏（AppID {appId}）" : "外部导入（不属于任何 Steam 游戏）");

    private string _protectHint = string.Empty;

    /// <summary>手动建硬链接的结果说明。失败也要说清楚，不能只留一句“已完成”。</summary>
    public string ProtectHint { get => _protectHint; private set => SetProperty(ref _protectHint, value); }

    public bool CanProtect => protection is not null
        && Row.AppId is not null
        && !string.IsNullOrEmpty(Row.WorkshopId)
        && !string.IsNullOrEmpty(_sourceDirectory);

    public ICommand ProtectCommand => new RelayCommand(() => _ = ProtectAsync());

    private string? _sourceDirectory;
    private ILibraryQuery? _detailQuery;
    private bool _protecting;

    private async Task ProtectAsync()
    {
        if (protection is null || _protecting)
        {
            return;
        }

        if (Row.AppId is not { } appId
            || !long.TryParse(Row.WorkshopId, out var workshopId)
            || string.IsNullOrEmpty(_sourceDirectory))
        {
            ProtectHint = "还没有本地副本，先扫描一次再建保护。";
            return;
        }

        _protecting = true;
        ProtectHint = "正在建硬链接…";
        try
        {
            var source = _sourceDirectory;
            var outcome = await Task.Run(() => protection.Protect(Row.Id, appId, workshopId, source)).ConfigureAwait(true);

            if (outcome.Failed > 0)
            {
                _protectionText = "保护失败";
                _protectionKind = "danger";
                ProtectHint = $"新增 {outcome.Linked} 个、失败 {outcome.Failed} 个；{outcome.Issues.FirstOrDefault() ?? "没有更多细节"}";
            }
            else
            {
                _protectionText = "硬链接保护";
                _protectionKind = "success";
                ProtectHint = outcome.Linked == 0
                    ? "这些文件以前就链过了，没有新增。"
                    : $"已建 {outcome.Linked} 个硬链接，位置 {outcome.RootPath}。";
            }

            OnPropertyChanged(nameof(ProtectionText));
            OnPropertyChanged(nameof(ProtectionKind));

            // 保护记录变了，把明细重新拉一次，列表里立刻能看到新记录。
            IsDetailLoaded = false;
            if (_detailQuery is not null)
            {
                await LoadDetailAsync(_detailQuery).ConfigureAwait(true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ProtectHint = $"建保护时出错：{exception.Message}";
        }
        finally
        {
            _protecting = false;
        }
    }

    // ── 停用 / 删除 ──────────────────────────────────────────────
    private string _cleanupHint = string.Empty;
    private bool _cleanupRunning;
    private bool _isolated;

    /// <summary>停用/删除的结果说明。</summary>
    public string CleanupHint { get => _cleanupHint; private set => SetProperty(ref _cleanupHint, value); }

    /// <summary>当前是否处于"已停用（隔离中）"。</summary>
    public string CleanupText => _isolated ? "已停用（隔离中）" : "启用中";

    public string CleanupKind => _isolated ? "warning" : "neutral";

    public bool CanIsolate => cleanup is not null
        && !_isolated
        && Row.AppId is not null
        && !string.IsNullOrEmpty(Row.WorkshopId)
        && !string.IsNullOrEmpty(_sourceDirectory);

    public bool CanResume => cleanup is not null && _isolated;

    public bool CanDeleteMod => cleanup is not null
        && Row.AppId is not null
        && !string.IsNullOrEmpty(Row.WorkshopId)
        && (!string.IsNullOrEmpty(_sourceDirectory) || _isolated);

    public ICommand IsolateCommand => new RelayCommand(() => _ = IsolateAsync());

    public ICommand ResumeCommand => new RelayCommand(() => _ = ResumeAsync());

    public ICommand DeleteModCommand => new RelayCommand(() => _ = DeleteModAsync());

    /// <summary>工坊页面：取消订阅要在 Steam 里做，这里只负责把页面打开。</summary>
    public string? WorkshopUrl => long.TryParse(Row.WorkshopId, out var id) && id > 0
        ? $"https://steamcommunity.com/sharedfiles/filedetails/?id={id}"
        : null;

    public bool CanOpenWorkshop => launcher is not null && WorkshopUrl is not null;

    public ICommand OpenWorkshopCommand => new RelayCommand(() =>
    {
        if (launcher is null || WorkshopUrl is null)
        {
            return;
        }

        if (!launcher.TryOpenUrl(WorkshopUrl, out var error))
        {
            CleanupHint = "打不开工坊页面：" + error;
        }
    });

    private async Task IsolateAsync()
    {
        if (cleanup is null || _cleanupRunning)
        {
            return;
        }

        if (Row.AppId is not { } appId
            || !long.TryParse(Row.WorkshopId, out _)
            || string.IsNullOrEmpty(_sourceDirectory))
        {
            CleanupHint = "没有本地副本，没法停用。";
            return;
        }

        if (prompt is not null
            && !prompt.Confirm("停用模组",
                $"把整个目录移到隔离区？\n\n{_sourceDirectory}\n\n隔离区：{cleanup.IsolateRoot}\n\n文件不会被删除，随时能移回来。\n\n注意：Steam 里这个模组仍是订阅状态，下次校验时可能自己下回来；要彻底不留，请先到工坊取消订阅。"))
        {
            return;
        }

        _cleanupRunning = true;
        CleanupHint = "正在移到隔离区…";
        try
        {
            var source = _sourceDirectory;
            var workshopId = Row.WorkshopId;
            var outcome = await Task.Run(() => cleanup.IsolateAsync(Row.Id, appId, workshopId, source))
                .ConfigureAwait(true);
            Apply(outcome);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            CleanupHint = $"停用时出错：{exception.Message}";
        }
        finally
        {
            _cleanupRunning = false;
        }
    }

    private async Task ResumeAsync()
    {
        if (cleanup is null || _cleanupRunning)
        {
            return;
        }

        if (prompt is not null && !prompt.Confirm("放回工坊目录", "把隔离的那份移回原来的工坊目录？\n\n移动完成后建议重新扫描一次。"))
        {
            return;
        }

        _cleanupRunning = true;
        CleanupHint = "正在移回…";
        try
        {
            var outcome = await Task.Run(() => cleanup.ResumeAsync(Row.Id)).ConfigureAwait(true);
            Apply(outcome);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            CleanupHint = $"移回时出错：{exception.Message}";
        }
        finally
        {
            _cleanupRunning = false;
        }
    }

    private async Task DeleteModAsync()
    {
        if (cleanup is null || _cleanupRunning)
        {
            return;
        }

        if (Row.AppId is not { } appId || !long.TryParse(Row.WorkshopId, out _))
        {
            CleanupHint = "这个模组没有工坊 ID，无法删除。";
            return;
        }

        var target = _sourceDirectory ?? (cleanup.IsolateRoot + "（隔离区）");
        if (prompt is not null
            && !prompt.Confirm("删除模组",
                $"真的删除？\n\n{target}\n\n会把里面的文件全部删掉，删完只能重新下载。\n保护目录里的副本不受影响。\n\n这只删本地文件，不会取消订阅 —— Steam 下次校验会把订阅的模组重新下回来。想永久移除，先在 Steam 工坊里取消订阅。"))
        {
            return;
        }

        _cleanupRunning = true;
        CleanupHint = "正在删除…";
        try
        {
            var source = _sourceDirectory;
            var workshopId = Row.WorkshopId;
            var outcome = await Task.Run(() => cleanup.DeleteAsync(Row.Id, appId, workshopId, source))
                .ConfigureAwait(true);
            Apply(outcome);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            CleanupHint = $"删除时出错：{exception.Message}";
        }
        finally
        {
            _cleanupRunning = false;
        }
    }

    private void Apply(ModCleanupOutcome outcome)
    {
        CleanupHint = outcome.Success
            ? outcome.Action switch
            {
                "isolate" => $"已停用：{outcome.Message}（Steam 仍是订阅状态，下次校验可能重新下载）",
                "resume" => $"已移回：{outcome.Message}",
                _ => "已删除本地文件。Steam 仍是订阅状态，下次校验会重新下载；要永久移除请先在工坊取消订阅。",
            }
            : outcome.Message ?? "操作没有完成。";

        if (!outcome.Success)
        {
            return;
        }

        switch (outcome.Action)
        {
            case "isolate":
                _isolated = true;
                _sourceDirectory = null;
                break;
            case "resume":
                _isolated = false;
                _sourceDirectory = outcome.IsolatedPath;
                break;
            case "delete":
                _isolated = false;
                _sourceDirectory = null;
                break;
        }

        OnPropertyChanged(nameof(CleanupText));
        OnPropertyChanged(nameof(CleanupKind));
        OnPropertyChanged(nameof(CanIsolate));
        OnPropertyChanged(nameof(CanResume));
        OnPropertyChanged(nameof(CanDeleteMod));

        IsDetailLoaded = false;
        if (_detailQuery is not null)
        {
            _ = LoadDetailAsync(_detailQuery);
        }
    }

    public string PlatformText { get; } = StatusLabels.Platform(row.Platform).Text;

    public string PlatformKind { get; } = StatusLabels.Platform(row.Platform).Kind;

    public bool ShowPlatform { get; } = row.Platform != Swg.Domain.Model.PlatformState.Available;

    public string CopyCountText => Row.CopyCount > 1 ? $"{Row.CopyCount} 个副本" : string.Empty;

    public bool Matches(string filter, string? search)
    {
        if (filter == "missing" && Row.File != Swg.Domain.Model.FileState.Missing)
        {
            return false;
        }

        if (filter == "protected" && Row.Protection != Swg.Domain.Model.ProtectionState.ProtectedLink)
        {
            return false;
        }

        if (filter == "attention"
            && Row.Platform is not (Swg.Domain.Model.PlatformState.Delisted or Swg.Domain.Model.PlatformState.DelistedSuspected)
            && Row.File != Swg.Domain.Model.FileState.Missing
            && Row.Integrity != Swg.Domain.Model.IntegrityState.Modified
            && Row.Protection != Swg.Domain.Model.ProtectionState.Failed)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        return Row.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
            || (Row.WorkshopId?.Contains(search, StringComparison.Ordinal) ?? false);
    }

    private static string DescribeCatalog(ModRow row) => row.CatalogOutcome switch
    {
        null => "工坊信息未取",
        "found" when row.CatalogBanned == true => "工坊：已封禁",
        "found" => row.CatalogVisibility switch
        {
            0 => "工坊：公开",
            1 => "工坊：仅好友",
            2 => "工坊：私密",
            3 => "工坊：未列出",
            null => "工坊：可见性未知",
            _ => "工坊：可见性未知",
        },
        "not_found" => "工坊：查不到条目",
        "rate_limited" => "工坊：查询被限流",
        "network_error" => "工坊：网络不可达",
        "parse_error" => "工坊：响应无法解析",
        _ => "工坊信息未取",
    };

    private static ImageSource? LoadIcon(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 96;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or System.IO.FileFormatException)
        {
            return null;
        }
    }

    // ---- 展开明细：点开一行才查，不拖慢首屏 ----
    private bool _detailLoading;

    public System.Collections.ObjectModel.ObservableCollection<DetailStateRow> Six { get; } = [];

    public System.Collections.ObjectModel.ObservableCollection<DetailCopyRow> Copies { get; } = [];

    public System.Collections.ObjectModel.ObservableCollection<DetailProtectionRow> Protections { get; } = [];

    public System.Collections.ObjectModel.ObservableCollection<DetailOperationRow> Operations { get; } = [];

    public bool IsDetailLoaded { get; private set; }

    public string DetailHint { get; private set; } = "展开后读取这个模组的副本、保护与操作记录…";

    public bool HasCopies => Copies.Count > 0;

    public bool HasProtections => Protections.Count > 0;

    public bool HasOperations => Operations.Count > 0;

    public async Task LoadDetailAsync(ILibraryQuery query, CancellationToken cancellationToken = default)
    {
        if (IsDetailLoaded || _detailLoading)
        {
            return;
        }

        _detailLoading = true;
        _detailQuery = query;
        try
        {
            var detail = await query.GetModDetailAsync(Row.Id, Row.WorkshopId, cancellationToken).ConfigureAwait(true);

            Six.Clear();
            Fill(StatusLabels.Subscription(Row.Subscription), "订阅");
            Fill(StatusLabels.Platform(Row.Platform), "平台");
            Fill(StatusLabels.File(Row.File), "文件");
            Fill(StatusLabels.Integrity(Row.Integrity), "完整性");
            Fill(StatusLabels.Protection(Row.Protection), "保护");
            Six.Add(new DetailStateRow("用户管理", StatusLabels.UserManage(Row.UserManage), "neutral"));

            Copies.Clear();
            foreach (var copy in detail.Copies)
            {
                Copies.Add(new DetailCopyRow(copy.LibraryPath, copy.RelativePath, FormatBytes(copy.SizeBytes)));
            }

            _sourceDirectory = detail.Copies.Count > 0
                ? Path.Combine(detail.Copies[0].LibraryPath, detail.Copies[0].RelativePath)
                : null;
            if (_sourceDirectory is null)
            {
                ProtectHint = "没有本地副本，无法建硬链接。";
            }

            if (cleanup is not null)
            {
                try
                {
                    var isolated = await cleanup.FindIsolatedAsync(Row.Id, cancellationToken).ConfigureAwait(true);
                    _isolated = isolated is not null;
                    OnPropertyChanged(nameof(CleanupText));
                    OnPropertyChanged(nameof(CleanupKind));
                    OnPropertyChanged(nameof(CanIsolate));
                    OnPropertyChanged(nameof(CanResume));
                    OnPropertyChanged(nameof(CanDeleteMod));
                }
                catch (Exception exception) when (exception is InvalidOperationException or IOException)
                {
                    CleanupHint = $"读停用状态时出错：{exception.Message}";
                }
            }

            OnPropertyChanged(nameof(CanProtect));

            Protections.Clear();
            foreach (var record in detail.Protections)
            {
                Protections.Add(new DetailProtectionRow(
                    record.Kind == "hard_link" ? "硬链接保护" : "独立备份",
                    $"{record.Root} · {record.RelativePath}",
                    record.FileCount is { } count ? $"{count} 个文件" : "—",
                    record.VerifyState switch
                    {
                        "verified" => "已校验",
                        "failed" => "校验失败",
                        _ => "未校验",
                    },
                    record.CreatedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture)));
            }

            Operations.Clear();
            foreach (var op in detail.Operations)
            {
                Operations.Add(new DetailOperationRow(
                    op.At.LocalDateTime.ToString("MM-dd HH:mm", System.Globalization.CultureInfo.CurrentCulture),
                    op.Action,
                    op.Result));
            }

            IsDetailLoaded = true;
            DetailHint = Copies.Count == 0 && Protections.Count == 0 && Operations.Count == 0
                ? "这个模组还没有副本、保护或操作记录。"
                : string.Empty;
            RaiseAll();
        }
        finally
        {
            _detailLoading = false;
        }
    }

    private void Fill((string Text, string Kind) state, string label)
        => Six.Add(new DetailStateRow(label, state.Text, state.Kind));

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(IsDetailLoaded));
        OnPropertyChanged(nameof(DetailHint));
        OnPropertyChanged(nameof(HasCopies));
        OnPropertyChanged(nameof(HasProtections));
        OnPropertyChanged(nameof(HasOperations));
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB",
    };
}

/// <summary>展开区里一枚状态：标签、值、严重程度（决定颜色）。</summary>
public sealed record DetailStateRow(string Label, string Value, string Kind);

public sealed record DetailCopyRow(string LibraryPath, string RelativePath, string SizeText);

public sealed record DetailProtectionRow(string KindText, string Location, string FileCountText, string VerifyText, string CreatedText);

public sealed record DetailOperationRow(string TimeText, string Action, string Result);
