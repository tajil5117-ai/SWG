using Swg.Application.Abstractions;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>表格一行。每行最多三个状态标签：文件、完整性、保护（UI 规范 §6.2）。</summary>
public sealed class ModRowViewModel(ModRow row)
{
    public ModRow Row { get; } = row;

    public long? AppId => Row.AppId;

    public string Name => Row.Name;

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
}
