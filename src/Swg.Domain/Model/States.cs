namespace Swg.Domain.Model;

public enum PlatformState
{
    Unknown = 0,
    Available = 1,

    /// <summary>出现一次可疑信号，但尚未达到"双重证据"门槛。</summary>
    DelistedSuspected = 2,

    /// <summary>仅当两次有效证据间隔 ≥6h 时成立（REQ-07）。</summary>
    Delisted = 3,
}

public enum FileState
{
    Unknown = 0,
    Present = 1,
    Partial = 2,
    Missing = 3,
    Unreadable = 4,
}

public enum IntegrityState
{
    Unknown = 0,
    Verified = 1,
    Modified = 2,

    /// <summary>从未校验，或校验结论已因内容变化而作废。</summary>
    Unverified = 3,
}

public enum ProtectionState
{
    Unknown = 0,
    ProtectedLink = 1,

    /// <summary>只有独立备份，没有硬链接保护。</summary>
    BackupOnly = 2,
    Unprotected = 3,
    Failed = 4,
}

public enum UserManageState
{
    Tracked = 0,
    Ignored = 1,
    ArchivedByUser = 2,
}
