using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>表格一行。每行最多三个状态标签：文件、完整性、保护（UI 规范 §6.2）。</summary>
public sealed class ModRowViewModel(
    ModRow row,
    IReadOnlyDictionary<string, bool>? policy = null,
    IProtectionPolicy? policyWriter = null) : ObservableObject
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

    /// <summary>有作者给的名字就显示它，否则退回“工坊物品 id”——不编、不翻译。</summary>
    public string Name { get; } = string.IsNullOrWhiteSpace(row.DisplayName)
        ? (string.IsNullOrWhiteSpace(row.CatalogTitle) ? row.Name : row.CatalogTitle!)
        : row.DisplayName!;

    /// <summary>工坊侧只读信息：能否看到、是否封禁、能否找到。查不到就明说，不当作“已下架”。</summary>
    public string WorkshopStateText { get; } = DescribeCatalog(row);

    public bool HasWorkshopState { get; } = DescribeCatalog(row).Length > 0;

    /// <summary>作者给的名字与本名不同时，把原始名放在副信息里，方便对账。</summary>
    public string OriginalName { get; } = string.IsNullOrWhiteSpace(row.DisplayName) || row.DisplayName == row.Name
        ? string.Empty
        : row.Name;

    public bool HasOriginalName { get; } = !string.IsNullOrWhiteSpace(row.DisplayName) && row.DisplayName != row.Name;

    public ImageSource? Icon { get; } = LoadIcon(row.IconPath);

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

    public string ProtectionText { get; } = StatusLabels.Protection(row.Protection).Text;

    public string ProtectionKind { get; } = StatusLabels.Protection(row.Protection).Kind;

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
