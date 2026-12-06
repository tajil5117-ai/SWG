using System.Globalization;
using Swg.Application.Abstractions;

namespace Swg.Application.Mods;

/// <summary>一次停用/还原/删除的结果。成功与否、做了什么、失败原因都摊开说，界面直接显示。</summary>
public sealed record ModCleanupOutcome(bool Success, string Action, string? Message, string? IsolatedPath)
{
    public static ModCleanupOutcome Fail(string action, string message) => new(false, action, message, null);
}

/// <summary>
/// 停用（隔离）与删除模组。
/// 停用只移动目录，随时能移回来；删除才真的抹掉，并且只抹用户点过确认的那一个目录。
/// 两者都不动保护副本，也不碰 Steam 的订阅状态——那两件事各有各的入口。
/// </summary>
public sealed class ModCleanupService(
    IModCleanupRepository repository,
    IModCleanupGateway gateway,
    IFileTree tree,
    IClock clock,
    IAppLogger logger,
    string isolateRoot)
{
    /// <summary>隔离区根目录（数据目录下的 Isolated）。</summary>
    public string IsolateRoot { get; } = isolateRoot;

    /// <summary>
    /// 历史能力：把模组目录移到隔离区。界面入口已移除（用户判断：游戏自带的模组开关更合适，
    /// 而且订阅还在时 Steam 会重新下载）。保留实现只用于兼容旧隔离记录与删除时的收尾。
    /// </summary>
    public async Task<ModCleanupOutcome> IsolateAsync(
        long modId, long appId, string workshopId, string? sourceDirectory, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sourceDirectory) || !tree.DirectoryExists(sourceDirectory))
        {
            return ModCleanupOutcome.Fail("isolate", "工坊目录里找不到这个模组的本地副本，先在扫描中心扫一次。");
        }

        var target = IsolatedPathFor(appId, workshopId);
        if (tree.DirectoryExists(target))
        {
            return ModCleanupOutcome.Fail("isolate", $"隔离区里已经有同 ID 的副本：{target}。先放回或删掉它再停用。");
        }

        var parent = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(parent))
        {
            tree.EnsureDirectory(parent);
        }

        if (!gateway.TryMoveDirectory(sourceDirectory, target, out var error))
        {
            logger.Warn("mod.isolate_failed", "停用模组失败", new Dictionary<string, object?>
            {
                ["mod"] = modId,
                ["error"] = error,
            });
            return ModCleanupOutcome.Fail("isolate", $"移动失败：{error ?? "未知原因"}");
        }

        var now = clock.UtcNow;
        await repository.AddAsync(
            new ModCleanupRecord(0, modId, appId, workshopId, sourceDirectory, target, ModCleanupState.Isolated, now, null),
            cancellationToken).ConfigureAwait(false);

        logger.Info("mod.isolated", "模组已停用并移入隔离区", new Dictionary<string, object?>
        {
            ["mod"] = modId,
            ["from"] = sourceDirectory,
            ["to"] = target,
        });

        return new ModCleanupOutcome(true, "isolate", $"已移到 {target}", target);
    }

    /// <summary>历史能力：把隔离区里的副本移回原位（界面已无入口）。</summary>
    public async Task<ModCleanupOutcome> ResumeAsync(long modId, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindIsolatedAsync(modId, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return ModCleanupOutcome.Fail("resume", "没有找到这个模组的停用记录。");
        }

        if (!tree.DirectoryExists(record.IsolatedPath))
        {
            return ModCleanupOutcome.Fail("resume", $"隔离副本不在了：{record.IsolatedPath}");
        }

        if (tree.DirectoryExists(record.OriginalPath))
        {
            return ModCleanupOutcome.Fail("resume", $"工坊目录里已经有同名目录：{record.OriginalPath}。先确认那个目录是什么。");
        }

        var parent = Path.GetDirectoryName(record.OriginalPath);
        if (!string.IsNullOrEmpty(parent))
        {
            tree.EnsureDirectory(parent);
        }

        if (!gateway.TryMoveDirectory(record.IsolatedPath, record.OriginalPath, out var error))
        {
            return ModCleanupOutcome.Fail("resume", $"移回失败：{error ?? "未知原因"}");
        }

        await repository.UpdateStateAsync(record.Id, ModCleanupState.Resumed, clock.UtcNow, cancellationToken)
            .ConfigureAwait(false);

        logger.Info("mod.resumed", "模组已从隔离区移回工坊目录", new Dictionary<string, object?>
        {
            ["mod"] = modId,
            ["to"] = record.OriginalPath,
        });

        return new ModCleanupOutcome(true, "resume", $"已移回 {record.OriginalPath}", record.OriginalPath);
    }

    public async Task<ModCleanupOutcome> DeleteAsync(
        long modId, long appId, string workshopId, string? sourceDirectory, CancellationToken cancellationToken = default)
    {
        var removed = 0;
        if (!string.IsNullOrWhiteSpace(sourceDirectory) && tree.DirectoryExists(sourceDirectory))
        {
            if (!gateway.TryDeleteDirectory(sourceDirectory, out var error))
            {
                logger.Warn("mod.delete_failed", "删除模组失败", new Dictionary<string, object?>
                {
                    ["mod"] = modId,
                    ["path"] = sourceDirectory,
                    ["error"] = error,
                });
                return ModCleanupOutcome.Fail("delete", $"删除失败：{error ?? "未知原因"}");
            }

            removed++;
        }

        // 已经停用过的，连隔离区那份一起清掉，否则"删除"只删一半。
        var isolated = await repository.FindIsolatedAsync(modId, cancellationToken).ConfigureAwait(false);
        if (isolated is not null && tree.DirectoryExists(isolated.IsolatedPath))
        {
            if (!gateway.TryDeleteDirectory(isolated.IsolatedPath, out var error))
            {
                return ModCleanupOutcome.Fail("delete", $"工坊目录已删除，但隔离区那份删不掉：{error ?? "未知原因"}");
            }

            await repository.UpdateStateAsync(isolated.Id, ModCleanupState.Deleted, clock.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            removed++;
        }

        if (removed == 0)
        {
            return ModCleanupOutcome.Fail("delete", "本地已经找不到这个模组的目录了，可能之前就删掉了。");
        }

        await repository.AddAsync(
            new ModCleanupRecord(0, modId, appId, workshopId,
                sourceDirectory ?? string.Empty,
                IsolatedPathFor(appId, workshopId),
                ModCleanupState.Deleted, clock.UtcNow, null),
            cancellationToken).ConfigureAwait(false);

        logger.Warn("mod.deleted", "模组目录已删除", new Dictionary<string, object?>
        {
            ["mod"] = modId,
            ["path"] = sourceDirectory,
        });

        return new ModCleanupOutcome(true, "delete", "已删除", null);
    }

    public Task<ModCleanupRecord?> FindIsolatedAsync(long modId, CancellationToken cancellationToken = default)
        => repository.FindIsolatedAsync(modId, cancellationToken);

    public string IsolatedPathFor(long appId, string workshopId)
        => Path.Combine(IsolateRoot, appId.ToString(CultureInfo.InvariantCulture), workshopId);
}
