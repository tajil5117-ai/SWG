using Swg.Domain.Model;

namespace Swg.Application.Abstractions;

/// <summary>
/// 自动保护的范围策略：模组级 > 游戏级 > 全局默认（默认允许）。
/// 被明确关掉的，扫描时不建链，也不写任何保护状态——只是"这次不保护"，不是"保护失败"。
/// </summary>
public interface IProtectionPolicy
{
    Task<bool> IsAutoProtectAllowedAsync(long appId, string workshopId, CancellationToken ct = default);

    Task SetAsync(ProtectionPolicyScope scope, string targetKey, bool enabled, CancellationToken ct = default);

    /// <summary>删掉这条策略，恢复为"跟随上一级"（模组 → 游戏 → 默认允许）。</summary>
    Task RemoveAsync(ProtectionPolicyScope scope, string targetKey, CancellationToken ct = default);

    Task<IReadOnlyDictionary<string, bool>> ListAsync(ProtectionPolicyScope scope, CancellationToken ct = default);
}

public enum ProtectionPolicyScope
{
    Game,
    Mod,
}

/// <summary>上次自动保护实测速度，用来给用户一个"大概要多久"的预估，而不是拍脑袋。</summary>
public interface IProtectionTimingStore
{
    Task<double?> GetSecondsPerModAsync(CancellationToken ct = default);

    Task SaveAsync(int mods, TimeSpan elapsed, CancellationToken ct = default);
}
