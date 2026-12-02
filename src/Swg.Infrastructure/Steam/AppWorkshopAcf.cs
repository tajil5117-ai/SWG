using System.Globalization;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Steam;

/// <summary>ACF 里单个物品的条目。字段缺失一律保留 null，由上层判定为未知，不做默认值填充。</summary>
public sealed record WorkshopItemEntry(
    long WorkshopId,
    long? SizeBytes,
    DateTimeOffset? TimeUpdated,
    string? Manifest,
    SubscriptionEvidence Subscription);

/// <summary>一个 appworkshop_&lt;appid&gt;.acf 文件的解析结果。</summary>
public sealed record AppWorkshopAcf(
    long AppId,
    long? InstalledCount,
    IReadOnlyDictionary<long, WorkshopItemEntry> Items);

/// <summary>
/// appworkshop_&lt;appid&gt;.acf 解析器。
/// 只读取订阅与安装证据；不调 Steam API，不访问网络。
/// 规则（《01》§3、《02》§2）：目录存在≠已订阅；ACF 缺失/损坏≠未订阅，一律未知。
/// </summary>
public static class AppWorkshopAcfParser
{
    public static AppWorkshopAcf Parse(string text)
    {
        var root = VdfParser.Parse(text);
        return FromNode(root);
    }

    public static AppWorkshopAcf ParseFile(string path)
    {
        var root = VdfParser.ParseFile(path);
        return FromNode(root);
    }

    public static AppWorkshopAcf FromNode(VdfNode root)
    {
        var app = root.GetChild("AppWorkshop") ?? root;
        var appId = ParseLong(app.GetValue("appid")) ?? 0;
        var installedCount = ParseLong(app.GetValue("WorkshopItemsInstalledCount"));

        var details = app.GetChild("WorkshopItemDetails");
        var installed = app.GetChild("WorkshopItemsInstalled");

        var ids = new SortedSet<long>();
        if (details is not null)
        {
            foreach (var key in details.Children.Keys)
            {
                if (ParseLong(key) is { } id)
                {
                    ids.Add(id);
                }
            }
        }

        if (installed is not null)
        {
            foreach (var key in installed.Children.Keys)
            {
                if (ParseLong(key) is { } id)
                {
                    ids.Add(id);
                }
            }
        }

        var items = new Dictionary<long, WorkshopItemEntry>();
        foreach (var id in ids)
        {
            var detail = details?.GetChild(id.ToString(CultureInfo.InvariantCulture));
            var install = installed?.GetChild(id.ToString(CultureInfo.InvariantCulture));

            var entry = detail ?? install;
            if (entry is null)
            {
                continue;
            }

            items[id] = new WorkshopItemEntry(
                id,
                ParseLong(entry.GetValue("size")),
                ParseUnixSeconds(entry.GetValue("timeupdated")),
                entry.GetValue("manifest"),
                DeriveSubscription(detail, install));
        }

        return new AppWorkshopAcf(appId, installedCount, items);
    }

    /// <summary>
    /// subscribedby 是 Steam 客户端写入的 JSON 映射，形如 {"76561197960287930":"1699999999"}。
    /// 空集合 {} 表示没有任何订阅者 —— 这是"取消订阅"的证据；字段缺失或无法解析则只能是未知。
    /// </summary>
    /// <summary>
    /// subscribedby 在不同 Steam 版本里至少有两种写法（2026-12 真机实测）：
    ///   1) JSON 映射：{"76561197960287930":"1699999999"}  —— 文档里假设的格式；
    ///   2) 裸账号 ID："1622802612"                        —— 客户端实际写出的格式。
    /// 空值/空集合说明没有订阅者；字段缺失或写成 0 时只能是未知，绝不猜成"已订阅"。
    /// </summary>
    private static SubscriptionEvidence DeriveSubscription(VdfNode? detail, VdfNode? install)
    {
        if (detail is null)
        {
            return SubscriptionEvidence.Unknown(
                install is null ? "ACF 中无该物品条目" : "只有安装记录、没有订阅明细，订阅状态未知");
        }

        var raw = detail.GetValue("subscribedby");
        if (raw is null)
        {
            return SubscriptionEvidence.Unknown("订阅明细缺少 subscribedby 字段");
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            return SubscriptionEvidence.Unknown("subscribedby 为空字符串");
        }

        if (trimmed is "{}" or "{ }")
        {
            return SubscriptionEvidence.NotSubscribed("subscribedby 为空集合，无订阅者");
        }

        if (trimmed[0] == '{')
        {
            return trimmed.Contains(':', StringComparison.Ordinal)
                ? SubscriptionEvidence.Subscribed("subscribedby 含订阅者映射")
                : SubscriptionEvidence.Unknown("subscribedby 集合为空但格式不标准");
        }

        if (trimmed == "0" || trimmed == "0.0")
        {
            return SubscriptionEvidence.Unknown("subscribedby 为 0，无法判断订阅状态");
        }

        if (long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var accountId) && accountId > 0)
        {
            return SubscriptionEvidence.Subscribed("subscribedby 记录了订阅者账号 ID");
        }

        return SubscriptionEvidence.Unknown("subscribedby 格式无法识别");
    }

    private static long? ParseLong(string? value)
        => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;

    private static DateTimeOffset? ParseUnixSeconds(string? value)
    {
        if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
        {
            return null;
        }

        return DateTimeOffset.FromUnixTimeSeconds(seconds);
    }
}
