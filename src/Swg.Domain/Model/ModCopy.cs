namespace Swg.Domain.Model;

/// <summary>同一模组的一份实体拷贝。多份拷贝各自有状态，禁止合并成一条（《04 UI》§7.2）。</summary>
public enum ModCopyKind
{
    /// <summary>Steam 工坊目录里的内容（原始件）。</summary>
    WorkshopContent = 0,

    /// <summary>保护目录里的硬链接。它不是独立备份。</summary>
    ProtectionLink = 1,

    /// <summary>独立备份目录里的完整副本。</summary>
    IndependentBackup = 2,

    /// <summary>用户自己指定的外部模组目录。</summary>
    ExternalPath = 3
}

public sealed record ModCopy(
    long Id,
    long ModId,
    long LibraryRootId,
    string RelativePath,
    long SizeBytes,
    bool IsPrimary,
    FileState File,
    IntegrityState Integrity,
    ProtectionState Protection,
    DateTimeOffset LastSeenAt);
