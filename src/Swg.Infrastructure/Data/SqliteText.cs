using System.Globalization;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Data;

/// <summary>
/// 数据库文本约定：时间一律 UTC ISO-8601，状态一律小写下划线枚举（《06 技术架构》§6.2 约定）。
/// 解析失败一律落 unknown/Unspecified，绝不"猜测成正常"。
/// </summary>
public static class SqliteText
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    public static string Utc(DateTimeOffset value)
        => value.UtcDateTime.ToString(Format, CultureInfo.InvariantCulture);

    public static DateTimeOffset ParseUtc(string? value)
        => DateTimeOffset.TryParseExact(
            value,
            Format,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
            ? parsed
            : throw new FormatException($"不是合法的 UTC 时间文本：{value}");

    public static DateTimeOffset? ParseUtcOrNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : ParseUtc(value);

    public static string Of(SubscriptionState value) => value switch
    {
        SubscriptionState.Subscribed => "subscribed",
        SubscriptionState.Unsubscribed => "unsubscribed",
        SubscriptionState.NotApplicable => "not_applicable",
        _ => "unknown",
    };

    public static string Of(PlatformState value) => value switch
    {
        PlatformState.Available => "available",
        PlatformState.DelistedSuspected => "delisted_suspected",
        PlatformState.Delisted => "delisted",
        _ => "unknown",
    };

    public static string Of(FileState value) => value switch
    {
        FileState.Present => "present",
        FileState.Partial => "partial",
        FileState.Missing => "missing",
        FileState.Unreadable => "unreadable",
        _ => "unknown",
    };

    public static string Of(IntegrityState value) => value switch
    {
        IntegrityState.Verified => "verified",
        IntegrityState.Modified => "modified",
        IntegrityState.Unverified => "unverified",
        _ => "unknown",
    };

    public static string Of(ProtectionState value) => value switch
    {
        ProtectionState.ProtectedLink => "protected_link",
        ProtectionState.BackupOnly => "backup_only",
        ProtectionState.Unprotected => "unprotected",
        ProtectionState.Failed => "failed",
        _ => "unknown",
    };

    public static string Of(UserManageState value) => value switch
    {
        UserManageState.Ignored => "ignored",
        UserManageState.ArchivedByUser => "archived_by_user",
        _ => "tracked",
    };

    public static string Of(ModSource value) => value == ModSource.External ? "external" : "workshop";

    public static string Of(IdentityConfidence value)
        => value == IdentityConfidence.Provisional ? "provisional" : "confirmed";

    public static SubscriptionState Subscription(string? value) => value switch
    {
        "subscribed" => SubscriptionState.Subscribed,
        "unsubscribed" => SubscriptionState.Unsubscribed,
        "not_applicable" => SubscriptionState.NotApplicable,
        _ => SubscriptionState.Unknown,
    };

    public static PlatformState Platform(string? value) => value switch
    {
        "available" => PlatformState.Available,
        "delisted_suspected" => PlatformState.DelistedSuspected,
        "delisted" => PlatformState.Delisted,
        _ => PlatformState.Unknown,
    };

    public static FileState File(string? value) => value switch
    {
        "present" => FileState.Present,
        "partial" => FileState.Partial,
        "missing" => FileState.Missing,
        "unreadable" => FileState.Unreadable,
        _ => FileState.Unknown,
    };

    public static IntegrityState Integrity(string? value) => value switch
    {
        "verified" => IntegrityState.Verified,
        "modified" => IntegrityState.Modified,
        "unverified" => IntegrityState.Unverified,
        _ => IntegrityState.Unknown,
    };

    public static ProtectionState Protection(string? value) => value switch
    {
        "protected_link" => ProtectionState.ProtectedLink,
        "backup_only" => ProtectionState.BackupOnly,
        "unprotected" => ProtectionState.Unprotected,
        "failed" => ProtectionState.Failed,
        _ => ProtectionState.Unknown,
    };

    public static UserManageState UserManage(string? value) => value switch
    {
        "ignored" => UserManageState.Ignored,
        "archived_by_user" => UserManageState.ArchivedByUser,
        _ => UserManageState.Tracked,
    };

    public static ModSource Source(string? value)
        => string.Equals(value, "external", StringComparison.Ordinal) ? ModSource.External : ModSource.Workshop;

    public static IdentityConfidence Confidence(string? value)
        => string.Equals(value, "provisional", StringComparison.Ordinal)
            ? IdentityConfidence.Provisional
            : IdentityConfidence.Confirmed;
}
