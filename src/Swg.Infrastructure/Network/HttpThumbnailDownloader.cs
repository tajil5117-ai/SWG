using System.IO;
using System.Net.Http;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Network;

/// <summary>
/// 工坊预览图下载：只接受 http/https、只认 image/*，落地先写 .tmp 再改名，
/// 免得半截图片被界面当成真图；任何失败都转成原因字符串，不抛。
/// </summary>
public sealed class HttpThumbnailDownloader(IFileMoveGateway mover) : IThumbnailDownloader
{
    private const long MinimumBytes = 1024;

    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(20),
    };

    public async Task<ThumbnailDownload> DownloadAsync(
        string url,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return new ThumbnailDownload(false, 0, "不是 http(s) 地址");
        }

        var temp = destinationPath + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var response = await Client
                .GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new ThumbnailDownload(false, 0, $"HTTP {(int)response.StatusCode}");
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (mediaType is not null && !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                return new ThumbnailDownload(false, 0, $"返回的不是图片：{mediaType}");
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            if (bytes.Length < MinimumBytes)
            {
                return new ThumbnailDownload(false, bytes.Length, "图片太小，多半不是真图");
            }

            // 先落 .tmp 再经移动网关顶上正式路径：中途断网/崩溃不会留下半张图冒充成功。
            await File.WriteAllBytesAsync(temp, bytes, cancellationToken).ConfigureAwait(false);
            if (!mover.TryMove(temp, destinationPath, out var moveError))
            {
                if (File.Exists(destinationPath))
                {
                    return new ThumbnailDownload(true, bytes.LongLength, null);
                }

                return new ThumbnailDownload(false, bytes.LongLength, $"落地失败：{moveError}");
            }

            return new ThumbnailDownload(true, bytes.LongLength, null);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TaskCanceledException or IOException or NotSupportedException)
        {
            return new ThumbnailDownload(false, 0, exception.Message);
        }
    }

}
