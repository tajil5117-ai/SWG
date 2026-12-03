namespace Swg.Application.Abstractions;

/// <summary>
/// 运行期可改的界面偏好。存 setting 表（key-value），和 appsettings.json 里的启动配置分开：
/// 前者用户点开关就变，后者要改文件重启。
/// </summary>
public interface IUserSettings
{
    Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken cancellationToken = default);

    Task SetBoolAsync(string key, bool value, CancellationToken cancellationToken = default);
}

/// <summary>setting 表的键名集中在这里，避免各处硬编码字符串拼错。</summary>
public static class SettingKeys
{
    /// <summary>是否允许从工坊预览图地址下载缩略图到本地缓存（默认关，联网行为由用户自己开）。</summary>
    public const string DownloadThumbnails = "ui.thumbnails.download";
}

/// <summary>从 URL 取一张图存到本地。失败只回报原因，不抛异常打断整批。</summary>
public sealed record ThumbnailDownload(bool Success, long Bytes, string? Error);

public interface IThumbnailDownloader
{
    Task<ThumbnailDownload> DownloadAsync(string url, string destinationPath, CancellationToken cancellationToken = default);
}
