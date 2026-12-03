using System.Diagnostics;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Windows;

/// <summary>用系统外壳打开目录；路径不存在就如实返回失败。</summary>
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
}
