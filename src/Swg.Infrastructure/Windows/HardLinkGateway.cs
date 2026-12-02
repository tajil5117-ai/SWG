using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Windows;

/// <summary>CreateHardLinkW 的薄封装：只在同卷建链，绝不覆盖已有路径。</summary>
public sealed class HardLinkGateway(IFileIdentityProbe identity) : IHardLinkGateway
{
    public HardLinkResult TryCreate(string linkPath, string targetPath)
    {
        if (File.Exists(linkPath))
        {
            return HardLinkResult.Fail("target_exists", "目标路径已存在，未覆盖");
        }

        if (!CreateHardLinkW(linkPath, targetPath, IntPtr.Zero))
        {
            var error = Marshal.GetLastWin32Error();
            return HardLinkResult.Fail(MapError(error), new Win32Exception(error).Message);
        }

        return HardLinkResult.Ok();
    }

    public bool IsHardLinkTo(string linkPath, string targetPath)
    {
        if (string.Equals(Path.GetFullPath(linkPath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return identity.IsSameFile(linkPath, targetPath);
    }

    private static string MapError(int error) => error switch
    {
        1 => "not_supported",
        2 => "source_missing",
        3 => "path_missing",
        5 => "access_denied",
        17 => "cross_volume",
        80 or 183 => "target_exists",
        87 => "invalid_parameter",
        _ => $"win32_{error}",
    };

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
}
