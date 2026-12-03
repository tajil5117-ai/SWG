using System.Globalization;
using System.Net;
using System.Text.Json;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Steam;

/// <summary>
/// Steam Web API：ISteamRemoteStorage/GetPublishedFileDetails（GET 也能用 POST 表单，一次最多 100 条）。
/// 只读公开信息，不需要密钥、不登录、不模拟身份；任何非 200 都按“拿不到”处理，不猜。
/// </summary>
public sealed class SteamWorkshopCatalogGateway : IWorkshopCatalogGateway
{
    private const string Endpoint = "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/";

    private readonly HttpClient _http;
    private readonly TimeSpan _timeout;

    public SteamWorkshopCatalogGateway(HttpClient? http = null, TimeSpan? timeout = null)
    {
        _http = http ?? new HttpClient();
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
    }

    public async Task<CatalogBatch> LookupAsync(IReadOnlyList<long> workshopIds, CancellationToken cancellationToken = default)
    {
        if (workshopIds.Count == 0)
        {
            return new CatalogBatch([]);
        }

        var ids = workshopIds.Take(100).ToArray();
        var form = new List<KeyValuePair<string, string>>
        {
            new("itemcount", ids.Length.ToString(CultureInfo.InvariantCulture)),
        };
        for (var i = 0; i < ids.Length; i++)
        {
            form.Add(new($"publishedfileids[{i}]", ids[i].ToString(CultureInfo.InvariantCulture)));
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);

        try
        {
            using var content = new FormUrlEncodedContent(form);
            using var response = await _http.PostAsync(Endpoint, content, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new CatalogBatch(ids.Select(id => new CatalogEntry(id, CatalogOutcome.RateLimited, Detail: "HTTP 429")).ToList(), "HTTP 429");
            }

            if (!response.IsSuccessStatusCode)
            {
                var status = $"HTTP {(int)response.StatusCode}";
                return new CatalogBatch(ids.Select(id => new CatalogEntry(id, CatalogOutcome.NetworkError, Detail: status)).ToList(), status);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token).ConfigureAwait(false);
            return Parse(document, ids);
        }
        catch (OperationCanceledException)
        {
            return new CatalogBatch(ids.Select(id => new CatalogEntry(id, CatalogOutcome.NetworkError, Detail: "timeout")).ToList(), "timeout");
        }
        catch (HttpRequestException exception)
        {
            return new CatalogBatch(ids.Select(id => new CatalogEntry(id, CatalogOutcome.NetworkError, Detail: exception.Message)).ToList(), exception.Message);
        }
        catch (JsonException exception)
        {
            return new CatalogBatch(ids.Select(id => new CatalogEntry(id, CatalogOutcome.ParseError, Detail: exception.Message)).ToList(), exception.Message);
        }
    }

    public static CatalogBatch Parse(JsonDocument document, IReadOnlyList<long> requested)
    {
        if (!document.RootElement.TryGetProperty("response", out var response) ||
            !response.TryGetProperty("publishedfiledetails", out var details) ||
            details.ValueKind != JsonValueKind.Array)
        {
            return new CatalogBatch(requested.Select(id => new CatalogEntry(id, CatalogOutcome.ParseError, Detail: "缺少 response.publishedfiledetails")).ToList(), "缺少 response.publishedfiledetails");
        }

        var found = new Dictionary<long, CatalogEntry>();
        foreach (var item in details.EnumerateArray())
        {
            if (!item.TryGetProperty("publishedfileid", out var idNode) ||
                !long.TryParse(idNode.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                continue;
            }

            var result = item.TryGetProperty("result", out var resultNode) ? resultNode.GetInt32() : 0;
            if (result != 1)
            {
                // result=9 是“条目不可用”（删除/隐藏）；这是证据，不是判决。
                found[id] = new CatalogEntry(id, CatalogOutcome.NotFound, Detail: $"result={result}");
                continue;
            }

            found[id] = new CatalogEntry(
                id,
                CatalogOutcome.Found,
                Title: item.TryGetProperty("title", out var title) ? title.GetString() : null,
                PreviewUrl: item.TryGetProperty("preview_url", out var preview) ? preview.GetString() : null,
                Banned: item.TryGetProperty("banned", out var banned) && banned.ValueKind == JsonValueKind.True || (item.TryGetProperty("banned", out var banned2) && banned2.ValueKind == JsonValueKind.Number && banned2.GetInt32() != 0),
                Visibility: item.TryGetProperty("visibility", out var visibility) && visibility.ValueKind == JsonValueKind.Number ? visibility.GetInt32() : null,
                Subscriptions: item.TryGetProperty("subscriptions", out var subs) && subs.ValueKind == JsonValueKind.Number ? subs.GetInt64() : null);
        }

        var entries = requested
            .Select(id => found.TryGetValue(id, out var entry) ? entry : new CatalogEntry(id, CatalogOutcome.NotFound, Detail: "响应里没有这个 id"))
            .ToList();
        return new CatalogBatch(entries);
    }
}
