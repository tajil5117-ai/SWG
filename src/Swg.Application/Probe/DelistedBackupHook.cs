using Swg.Application.Abstractions;
using Swg.Application.Backup;
using Swg.Application.Library;
using Swg.Domain.Model;

namespace Swg.Application.Probe;

/// <summary>
/// 下架 → 自动独立备份（《01 核心保护系统》下架 8 步里的第 5 步）。
///
/// 只在这里做三件检查：
/// 1. 文件必须还在（文件缺失不触发备份，免得把"缺失"当成"备份成功"）；
/// 2. 已经有验证通过的独立备份就不重复备份；
/// 3. 备份失败要留下原因，不能静默。
/// </summary>
public sealed class DelistedBackupHook(
    IProtectionRepository protections,
    IndependentBackupService backups,
    WorkshopContentLocator locator,
    IModRepository mods,
    IAppLogger logger,
    string dataRoot) : IDelistedBackupHook
{
    public bool TryBackupOnDelisted(long modId, long appId, long workshopId, out string reason)
    {
        var records = protections.ListByModAsync(modId, CancellationToken.None).GetAwaiter().GetResult();
        if (records.Any(record => record.Kind == "independent" && record.VerifyState == "verified"))
        {
            reason = "已有验证通过的独立备份，不重复建立";
            return false;
        }

        var source = locator.Find(modId, appId, workshopId);
        if (source is null)
        {
            reason = "本地文件不存在，无法建立独立备份（不触发）";
            logger.Warn("backup.auto", reason, new Dictionary<string, object?> { ["modId"] = modId });
            return false;
        }

        var summary = backups.Create(modId, appId, workshopId, source, dataRoot);
        if (!summary.Created)
        {
            reason = "备份未建立：" + string.Join("；", summary.Issues);
            logger.Warn("backup.auto", reason, new Dictionary<string, object?> { ["modId"] = modId });
            return false;
        }

        var state = mods.GetStateAsync(modId).GetAwaiter().GetResult();
        if (state is not null && state.Protection != ProtectionState.ProtectedLink)
        {
            mods.SaveStateAsync(state with
            {
                Protection = summary.VerifyState == "verified" ? ProtectionState.BackupOnly : ProtectionState.Failed,
                UpdatedAt = DateTimeOffset.UtcNow,
            }).GetAwaiter().GetResult();
        }

        reason = $"已建立独立备份：{summary.FileCount} 个文件，{summary.TotalBytes} 字节，{summary.VerifyState}";
        logger.Info("backup.auto", reason, new Dictionary<string, object?> { ["modId"] = modId });
        return true;
    }
}
