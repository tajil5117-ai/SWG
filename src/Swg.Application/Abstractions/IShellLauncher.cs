namespace Swg.Application.Abstractions;

/// <summary>用系统外壳打开目录或网页；失败如实返回原因，不猜。</summary>
public interface IShellLauncher
{
    bool TryOpenDirectory(string path, out string? error);

    /// <summary>只放行 http/https，其他协议一律拒绝。</summary>
    bool TryOpenUrl(string url, out string? error);
}
