using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Application.Library;

/// <summary>一次资料库扫描的结果摘要。失败与未知必须能被上层看见，不允许折叠成"完成"。</summary>
public sealed record LibraryScanSummary(
    bool SteamLocated,
    string? SteamRoot,
    string? SteamSource,
    int AppCount,
    int ItemCount,
    int Created,
    int Updated,
    IReadOnlyList<string> Issues,
    TimeSpan Duration,
    int Protected = 0,
    int ProtectFailed = 0,
    int ProtectSkippedByPolicy = 0,
    double? SecondsPerMod = null);

/// <summary>
/// 资料库扫描（P4）：把 Steam 里的工坊物品写进档案库，并落地六维状态里"本阶段能确定"的三维。
///
/// 红线：
/// - 只读本地文件，不联网、不调 Steam API、不动 Steam 目录。
/// - 档案与文件分离：文件不在也要写档案（《02》§二）。
/// - 扫描不得覆盖用户管理与保护结论：已有状态只补空缺，不回退（否则一次扫描就把保护状态抹了）。
/// - 订阅证据为 Unknown 时状态就写 unknown，不猜成已订阅。
/// </summary>
public sealed class LibraryScanService
{
    private readonly IWorkshopSource _source;
    private readonly IModRepository _mods;
    private readonly ILibraryRootRepository _roots;
    private readonly IModCopyRepository _copies;
    private readonly IGameRepository _games;
    private readonly IModMetadataReader _metadata;
    private readonly IClock _clock;
    private readonly IAppLogger _logger;
    private readonly Protection.ProtectionService? _protection;
    private readonly IProtectionPolicy? _policy;
    private readonly IProtectionTimingStore? _timing;

    public LibraryScanService(
        IWorkshopSource source,
        IModRepository mods,
        ILibraryRootRepository roots,
        IModCopyRepository copies,
        IGameRepository games,
        IModMetadataReader metadata,
        IClock clock,
        IAppLogger logger,
        Protection.ProtectionService? protection = null,
        IProtectionPolicy? policy = null,
        IProtectionTimingStore? timing = null)
    {
        _source = source;
        _mods = mods;
        _roots = roots;
        _copies = copies;
        _games = games;
        _metadata = metadata;
        _clock = clock;
        _logger = logger;
        _protection = protection;
        _policy = policy;
        _timing = timing;
    }

    /// <param name="autoProtectLimit">
    /// 本次扫描最多自动保护几个模组。0 = 不自动建链（只记状态，等用户去保护中心点）。
    /// 预授权动作（L1）：只在"订阅可靠确认 + 文件存在 + 当前没有有效保护"三条同时成立时才动手。
    /// </param>
    public async Task<LibraryScanSummary> ScanAsync(bool autoProtect = false, CancellationToken cancellationToken = default)
    {
        var startedAt = _clock.UtcNow;
        var issues = new List<string>();

        var location = _source.Locate();
        if (location is null)
        {
            _logger.Warn("library.scan", "未检测到 Steam 安装，本次不做任何推断");
            return new LibraryScanSummary(false, null, null, 0, 0, 0, 0,
                new[] { "未检测到 Steam 安装" }, _clock.UtcNow - startedAt);
        }

        var libraries = _source.ListLibraries(location.RootPath);
        foreach (var library in libraries)
        {
            // 掉线的库保留记录并标 offline：盘没插不等于模组没了。
            var online = _source.IsLibraryOnline(library.Path);
            await _roots.UpsertAsync(library.Path, online, startedAt, cancellationToken).ConfigureAwait(false);
            if (!online)
            {
                issues.Add($"库 {library.Path} 当前不可访问，其中物品的状态记为未知");
            }
        }

        // 已安装游戏先落库：游戏页和模组页的"这个游戏有哪些模组"都靠这张表。
        var installedGames = _source.ListInstalledGames(location.RootPath);
        if (installedGames.Count > 0)
        {
            await _games.UpsertManyAsync(installedGames, cancellationToken).ConfigureAwait(false);
        }

        var appIds = _source.ListAppIds(location.RootPath);
        var created = 0;
        var updated = 0;
        var itemCount = 0;
        var protectedCount = 0;
        var protectFailed = 0;
        var skippedByPolicy = 0;
        var protectStartedAt = _clock.UtcNow;

        foreach (var appId in appIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            WorkshopSourceResult result;
            try
            {
                result = _source.ReadApp(location.RootPath, appId);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 一个 AppID 读崩了只跳过它，后面的 AppID 必须继续：否则越靠后的游戏越容易整片消失。
                issues.Add($"AppID {appId} 读取失败，已跳过：{ex.GetType().Name}: {ex.Message}");
                _logger.Warn("library.scan.app", "AppID 读取失败，跳过", new Dictionary<string, object?>
                {
                    ["app"] = appId,
                    ["error"] = ex.GetType().Name + ": " + ex.Message,
                });
                continue;
            }

            foreach (var issue in result.Issues)
            {
                // 同一棵树上重复的问题（例如每个 AppID 都缺同一个 ACF）只留一条，界面才看得清。
                if (!issues.Contains(issue, StringComparer.Ordinal))
                {
                    issues.Add(issue);
                }
            }
            itemCount += result.Items.Count;

            foreach (var item in result.Items)
            {
                try
                {
                    var workshopId = item.WorkshopId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var existing = await _mods.FindByWorkshopIdAsync(appId, workshopId, cancellationToken).ConfigureAwait(false);

                    // 名字和图标来自模组自己的内容目录；读不到就保留“工坊物品 id”，不编。
                    var contentDirectory = item.ContentPath
                        ?? (item.LibraryPath is { } libraryPath && item.RelativePath is { } relativePath
                            ? System.IO.Path.Combine(libraryPath, relativePath)
                            : null);
                    var presentation = contentDirectory is null
                        ? new ModPresentation(null, null)
                        : _metadata.Read(contentDirectory);

                    var mod = existing is null
                        ? new Mod(
                            0,
                            appId,
                            workshopId,
                            $"工坊物品 {workshopId}",
                            null,
                            ModSource.Workshop,
                            item.ContentPath is null ? IdentityConfidence.Provisional : IdentityConfidence.Confirmed,
                            startedAt,
                            null,
                            null,
                            false,
                            presentation.DisplayName,
                            presentation.IconPath)
                        : existing with
                        {
                            DisplayName = presentation.DisplayName ?? existing.DisplayName,
                            IconPath = presentation.IconPath ?? existing.IconPath,
                        };

                    var modId = await _mods.UpsertAsync(mod, cancellationToken).ConfigureAwait(false);
                    if (existing is null)
                    {
                        created++;
                    }
                    else
                    {
                        updated++;
                    }

                    var previous = await _mods.GetStateAsync(modId, cancellationToken).ConfigureAwait(false);
                    await _mods.SaveStateAsync(MergeState(previous, modId, item, startedAt), cancellationToken).ConfigureAwait(false);

                    if (item.ContentPath is not null && item.LibraryPath is not null && item.RelativePath is not null)
                    {
                        await UpsertCopyAsync(modId, item, startedAt, cancellationToken).ConfigureAwait(false);
                    }

                    // L1 预授权：订阅可靠 + 文件在 + 当前没有有效保护 → 建硬链接。限额是防止一次扫描把整块盘写爆。
                    if (_protection is not null
                        && autoProtect
                        && contentDirectory is not null
                        && item.Subscription.State == EvidenceState.Positive
                        && item.Install.State == EvidenceState.Positive
                        && previous?.Protection is not ProtectionState.ProtectedLink)
                    {
                        var allowed = _policy is null
                            || await _policy.IsAutoProtectAllowedAsync(appId, workshopId, cancellationToken).ConfigureAwait(false);
                        if (!allowed)
                        {
                            skippedByPolicy++;
                            continue;
                        }

                        var outcome = _protection.Protect(modId, appId, item.WorkshopId, contentDirectory);
                        if (outcome.Failed > 0 || (outcome.Linked == 0 && outcome.Total == 0))
                        {
                            protectFailed++;
                            if (outcome.Issues.Count > 0)
                            {
                                issues.Add($"模组 {workshopId} 未建立硬链接保护：{outcome.Issues[0]}");
                            }
                        }
                        else
                        {
                            protectedCount++;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // 单个模组失败只跳过这一个：少一个模组可以补，整次扫描中止会连后面的游戏一起漏掉。
                    issues.Add($"模组 {item.WorkshopId} 处理失败，已跳过：{ex.GetType().Name}: {ex.Message}");
                    _logger.Warn("library.scan.item", "模组处理失败，跳过", new Dictionary<string, object?>
                    {
                        ["app"] = appId,
                        ["item"] = item.WorkshopId,
                        ["error"] = ex.GetType().Name + ": " + ex.Message,
                    });
                }

            }
        }

        var summary = new LibraryScanSummary(
            true,
            location.RootPath,
            location.Source,
            appIds.Count,
            itemCount,
            created,
            updated,
            issues,
            _clock.UtcNow - startedAt,
            protectedCount,
            protectFailed,
            skippedByPolicy,
            _timing is null || !autoProtect ? null : null);

        if (autoProtect && _timing is not null && protectedCount > 0)
        {
            await _timing.SaveAsync(protectedCount, _clock.UtcNow - protectStartedAt, cancellationToken).ConfigureAwait(false);
        }

        _logger.Info("library.scan", "资料库扫描完成", new Dictionary<string, object?>
        {
            ["root"] = summary.SteamRoot,
            ["apps"] = summary.AppCount,
            ["items"] = summary.ItemCount,
            ["created"] = summary.Created,
            ["updated"] = summary.Updated,
            ["issues"] = summary.Issues.Count,
            ["ms"] = (long)summary.Duration.TotalMilliseconds,
        });

        return summary;
    }

    /// <summary>
    /// 只写本阶段能确定的维度：订阅、文件。平台、完整性、保护一律保留原值（没有证据就不动）。
    /// 用户管理维度绝不覆盖 —— 用户点了"忽略"，扫描后还得是"忽略"。
    /// </summary>
    private static ModStateSnapshot MergeState(
        ModStateSnapshot? previous,
        long modId,
        WorkshopItemSnapshot item,
        DateTimeOffset now)
    {
        var subscription = item.Subscription.State switch
        {
            EvidenceState.Positive => SubscriptionState.Subscribed,
            EvidenceState.Negative => SubscriptionState.Unsubscribed,
            _ => SubscriptionState.Unknown,
        };

        var file = item.Install.State switch
        {
            EvidenceState.Positive => FileState.Present,
            EvidenceState.Negative => FileState.Missing,
            _ => FileState.Unknown,
        };

        return new ModStateSnapshot(
            modId,
            subscription,
            previous?.Platform ?? PlatformState.Unknown,
            file,
            previous?.Integrity ?? IntegrityState.Unverified,
            previous?.Protection ?? ProtectionState.Unprotected,
            previous?.UserManage ?? UserManageState.Tracked,
            now);
    }

    private async Task UpsertCopyAsync(long modId, WorkshopItemSnapshot item, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rootId = await _roots.FindIdByPathAsync(item.LibraryPath!, cancellationToken).ConfigureAwait(false);
        if (rootId is null)
        {
            return;
        }

        var copy = new ModCopy(
            0,
            modId,
            rootId.Value,
            item.RelativePath!,
            item.SizeBytes ?? 0,
            true,
            FileState.Present,
            IntegrityState.Unverified,
            ProtectionState.Unprotected,
            now);

        await _copies.UpsertAsync(copy, cancellationToken).ConfigureAwait(false);
    }
}
