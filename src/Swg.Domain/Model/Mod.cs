namespace Swg.Domain.Model;

public enum ModSource
{
    Workshop = 0,

    /// <summary>外部导入模组：没有订阅概念，不受自动硬链接路径约束（Q-08/A-021）。</summary>
    External = 1,
}

public enum IdentityConfidence
{
    /// <summary>身份来自可靠来源（ACF 记录 + 目录存在）。</summary>
    Confirmed = 0,

    /// <summary>身份不可靠时必须单独成档，禁止按同名合并。</summary>
    Provisional = 1,
}

/// <summary>一个模组档案。档案存在与否与文件是否存在无关（《02》§二）。</summary>
public sealed record Mod(
    long Id,
    long? AppId,
    string? WorkshopId,
    string Name,
    string? Author,
    ModSource Source,
    IdentityConfidence IdentityConfidence,
    DateTimeOffset FirstSeenAt,
    string? UserTag,
    string? UserNote,
    bool UserHidden,
    string? DisplayName = null,
    string? IconPath = null,
    string? UserDisplayName = null)
{
    public bool IsWorkshop => Source == ModSource.Workshop;
}

/// <summary>六维状态快照。每个维度独立赋值，禁止从其他维度推导。</summary>
public sealed record ModStateSnapshot(
    long ModId,
    SubscriptionState Subscription,
    PlatformState Platform,
    FileState File,
    IntegrityState Integrity,
    ProtectionState Protection,
    UserManageState UserManage,
    DateTimeOffset UpdatedAt);
