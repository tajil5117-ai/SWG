using Swg.Application.Abstractions;

namespace Swg.Application.Workshop;

/// <summary>
/// 结果值在库里一律用下划线写法（not_found / network_error），
/// 不跟着 C# 枚举名走——否则大小写与命名风格一变，历史数据就读不回来了。
/// </summary>
public static class CatalogText
{
    public static string ToStorage(CatalogOutcome outcome) => outcome switch
    {
        CatalogOutcome.Found => "found",
        CatalogOutcome.NotFound => "not_found",
        CatalogOutcome.RateLimited => "rate_limited",
        CatalogOutcome.NetworkError => "network_error",
        CatalogOutcome.ParseError => "parse_error",
        _ => "unknown",
    };

    public static CatalogOutcome Parse(string? value) => value switch
    {
        "found" => CatalogOutcome.Found,
        "not_found" => CatalogOutcome.NotFound,
        "rate_limited" => CatalogOutcome.RateLimited,
        "parse_error" => CatalogOutcome.ParseError,
        _ => CatalogOutcome.NetworkError,
    };
}
