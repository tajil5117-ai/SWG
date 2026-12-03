namespace Swg.Application.Abstractions;

/// <summary>平台探测结果的分类。任何一种"没拿到确定答案"的情况都不能当成下架证据。</summary>
public enum ProbeOutcome
{
    /// <summary>页面正常，条目存在。</summary>
    Available,

    /// <summary>页面明确回执"不存在/已删除"。</summary>
    NotAvailable,

    /// <summary>请求超时。</summary>
    Timeout,

    /// <summary>网络层错误（DNS、连接被拒、证书失败等）。</summary>
    NetworkError,

    /// <summary>拿到了响应但无法看懂（限流页、维护页、结构变化）。</summary>
    ParseError,

    /// <summary>被拒绝（403/429 等），可能是风控，不构成证据。</summary>
    Blocked,
}

/// <summary>一次平台探测的结果。只有 Available / NotAvailable 能作为证据。</summary>
public sealed record ProbeResult(ProbeOutcome Outcome, int? HttpStatus, string? Note)
{
    public bool IsEvidence => Outcome is ProbeOutcome.Available or ProbeOutcome.NotAvailable;
}

/// <summary>
/// 平台状态探测端口：只允许对公开页面发 GET，不登录、不模拟身份、不绕过权限
/// （《06 技术架构》§8.3）。
/// </summary>
public interface IWorkshopProbeGateway
{
    ProbeResult Probe(long appId, long workshopId, CancellationToken cancellationToken = default);
}
