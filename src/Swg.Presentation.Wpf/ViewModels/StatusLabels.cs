using Swg.Domain.Model;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>
/// 状态 → 中文文案 + 严重程度。颜色只表示严重程度，未知一律中性，
/// 不得把"未知"显示成正常（UI-04 / SAFE-04）。
/// </summary>
public static class StatusLabels
{
    public static (string Text, string Kind) Subscription(SubscriptionState state) => state switch
    {
        SubscriptionState.Subscribed => ("已订阅", "success"),
        SubscriptionState.Unsubscribed => ("已取消订阅", "neutral"),
        SubscriptionState.NotApplicable => ("不适用", "neutral"),
        _ => ("订阅未知", "neutral"),
    };

    public static (string Text, string Kind) Platform(PlatformState state) => state switch
    {
        PlatformState.Available => ("平台可用", "success"),
        PlatformState.DelistedSuspected => ("疑似下架", "warning"),
        PlatformState.Delisted => ("已下架", "danger"),
        _ => ("平台未知", "neutral"),
    };

    public static (string Text, string Kind) File(FileState state) => state switch
    {
        FileState.Present => ("文件存在", "success"),
        FileState.Partial => ("部分缺失", "warning"),
        FileState.Missing => ("文件缺失", "danger"),
        FileState.Unreadable => ("无法读取", "warning"),
        _ => ("文件未知", "neutral"),
    };

    public static (string Text, string Kind) Integrity(IntegrityState state) => state switch
    {
        IntegrityState.Verified => ("已校验", "success"),
        IntegrityState.Modified => ("内容已变", "warning"),
        IntegrityState.Unverified => ("未校验", "neutral"),
        _ => ("完整性未知", "neutral"),
    };

    public static (string Text, string Kind) Protection(ProtectionState state) => state switch
    {
        ProtectionState.ProtectedLink => ("硬链接保护", "success"),
        ProtectionState.BackupOnly => ("仅独立备份", "info"),
        ProtectionState.Failed => ("保护失败", "danger"),
        _ => ("未保护", "neutral"),
    };

    public static string UserManage(UserManageState state) => state switch
    {
        UserManageState.Ignored => "已忽略",
        UserManageState.ArchivedByUser => "已归档",
        _ => "跟踪中",
    };
}
