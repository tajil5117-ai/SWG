namespace Swg.Domain.Model;

/// <summary>
/// 单条证据的结论。三态是刻意的：取不到证据时必须落在 Unknown，不得乐观地当成"已订阅/已安装"。
/// 对应《03 自动监控与扫描规范》"无法判断时不得给出确定结论"。
/// </summary>
public enum EvidenceState
{
    /// <summary>有可靠证据支持该结论。</summary>
    Positive = 0,

    /// <summary>有可靠证据支持相反结论。</summary>
    Negative = 1,

    /// <summary>文件缺失、字段缺失、解析失败、权限不足：一律未知。</summary>
    Unknown = 2
}

/// <summary>订阅证据（来自 appworkshop_&lt;appid&gt;.acf 的 WorkshopItemDetails[&lt;id&gt;].subscribedby）。</summary>
public sealed record SubscriptionEvidence(EvidenceState State, string Reason)
{
    public static SubscriptionEvidence Subscribed(string reason) => new(EvidenceState.Positive, reason);

    public static SubscriptionEvidence NotSubscribed(string reason) => new(EvidenceState.Negative, reason);

    public static SubscriptionEvidence Unknown(string reason) => new(EvidenceState.Unknown, reason);
}

/// <summary>安装证据（来自 WorkshopItemsInstalled 与 workshop/content 目录）。</summary>
public sealed record InstallEvidence(EvidenceState State, string Reason)
{
    public static InstallEvidence Installed(string reason) => new(EvidenceState.Positive, reason);

    public static InstallEvidence NotInstalled(string reason) => new(EvidenceState.Negative, reason);

    public static InstallEvidence Unknown(string reason) => new(EvidenceState.Unknown, reason);
}

/// <summary>一个 Workshop 物品在某一时刻的只读快照。不含任何"综合健康度"。</summary>
public sealed record WorkshopItemSnapshot(
    long AppId,
    long WorkshopId,
    string? LibraryPath,
    string? ContentPath,
    string? RelativePath,
    long? SizeBytes,
    DateTimeOffset? TimeUpdated,
    SubscriptionEvidence Subscription,
    InstallEvidence Install);
