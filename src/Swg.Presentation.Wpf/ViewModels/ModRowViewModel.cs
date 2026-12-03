using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Swg.Application.Abstractions;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>表格一行。每行最多三个状态标签：文件、完整性、保护（UI 规范 §6.2）。</summary>
public sealed class ModRowViewModel(ModRow row)
{
    public ModRow Row { get; } = row;

    public long? AppId => Row.AppId;

    /// <summary>有作者给的名字就显示它，否则退回“工坊物品 id”——不编、不翻译。</summary>
    public string Name => string.IsNullOrWhiteSpace(Row.DisplayName) ? Row.Name : Row.DisplayName!;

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
}
