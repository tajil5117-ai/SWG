namespace Swg.Application.Probe;

/// <summary>
/// 下架确认后的自动备份钩子。只在"平台维度从其他状态第一次变成 delisted"时调用一次，
/// 由业务层判断能不能备份（文件是否还在、是否已有可用独立备份）。
/// </summary>
public interface IDelistedBackupHook
{
    /// <summary>返回是否真的建立了备份；不能备份时返回 false 并给出原因。</summary>
    bool TryBackupOnDelisted(long modId, long appId, long workshopId, out string reason);
}
