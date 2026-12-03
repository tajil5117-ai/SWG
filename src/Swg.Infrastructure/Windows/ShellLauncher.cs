using System.Diagnostics;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Windows;

/// <summary>用系统外壳打开目录或网页；路径不存在、协议不对就如实返回失败。</summary>
public sealed class ShellLauncher : IShellLauncher
{
    public bool TryOpenDirectory(string path, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            error = "目录不存在";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            error = ex.Message;
            return false;
        }
    }

    public bool TryOpenUrl(string url, out string? error)
    {
        error = null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = "只支持 http/https 链接";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            error = ex.Message;
            return false;
        }
    }
}
