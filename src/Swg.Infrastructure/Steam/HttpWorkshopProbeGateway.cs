using System.Net;
using System.Net.Http;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Steam;

/// <summary>
/// 公开页面探测：只对 `steamcommunity.com/sharedfiles/filedetails` 发 GET，
/// 不登录、不带 Cookie、不模拟身份、不重试轰炸（《06 技术架构》§8.3）。
/// 任何"说不准"的情况都返回 Unknow 类结果，绝不推断成下架。
/// </summary>
public sealed class HttpWorkshopProbeGateway : IWorkshopProbeGateway, IDisposable
{
    private const string Endpoint = "https://steamcommunity.com/sharedfiles/filedetails/?id=";

    private readonly HttpClient _client;
    private readonly bool _ownsClient;

    public HttpWorkshopProbeGateway(HttpClient? client = null, TimeSpan? timeout = null)
    {
        _client = client ?? new HttpClient();
        _ownsClient = client is null;
        Timeout = timeout ?? TimeSpan.FromSeconds(10);
        if (_ownsClient)
        {
            _client.Timeout = Timeout;
            _client.DefaultRequestHeaders.UserAgent.ParseAdd("SWG/0.1 (local guardian; read-only probe)");
        }
    }

    public TimeSpan Timeout { get; }

    public ProbeResult Probe(long appId, long workshopId, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = _client
                .GetAsync(Endpoint + workshopId.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellationToken)
                .GetAwaiter()
                .GetResult();

            var status = (int)response.StatusCode;
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                return new ProbeResult(ProbeOutcome.Blocked, status, "被拒绝，可能是风控或限流");
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new ProbeResult(ProbeOutcome.NotAvailable, status, "HTTP 404");
            }

            if (!response.IsSuccessStatusCode)
            {
                return new ProbeResult(ProbeOutcome.ParseError, status, "非预期状态码");
            }

            var body = response.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
            return Classify(status, body);
        }
        catch (TaskCanceledException)
        {
            return new ProbeResult(ProbeOutcome.Timeout, null, $"超过 {Timeout.TotalSeconds:0} 秒未响应");
        }
        catch (HttpRequestException ex)
        {
            return new ProbeResult(ProbeOutcome.NetworkError, null, ex.Message);
        }
    }

    /// <summary>把页面正文分成"存在 / 明确不存在 / 看不懂"三类，看不懂不算证据。</summary>
    public static ProbeResult Classify(int status, string body)
    {
        if (body.Contains("workshopItemTitle", StringComparison.Ordinal)
            || body.Contains("workshopItemPublisher", StringComparison.Ordinal))
        {
            return new ProbeResult(ProbeOutcome.Available, status, null);
        }

        string[] removedMarkers =
        [
            "此项目已被删除",
            "该物品已被删除",
            "This item has been removed",
            "The item you have requested is no longer available",
            "no longer available",
        ];

        foreach (var marker in removedMarkers)
        {
            if (body.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return new ProbeResult(ProbeOutcome.NotAvailable, status, marker);
            }
        }

        return new ProbeResult(ProbeOutcome.ParseError, status, "页面结构无法识别");
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }
}
