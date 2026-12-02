using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Windows;

/// <summary>
/// 用 Win32 句柄取文件身份（卷序列号 + 文件索引）。
/// 不靠名称、大小、修改时间——那些都会骗人；硬链接的多个路径共享同一身份。
/// </summary>
public sealed class FileIdentityProbe : IFileIdentityProbe
{
    private const uint FileReadAttributes = 0x0080;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint FileShareDelete = 0x00000004;
    private const uint OpenExisting = 3;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint FileFlagOpenReparsePoint = 0x00200000;

    public FileIdentity? TryGet(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return null;
        }

        var handle = CreateFileW(
            fullPath,
            FileReadAttributes,
            FileShareRead | FileShareWrite | FileShareDelete,
            IntPtr.Zero,
            OpenExisting,
            FileFlagBackupSemantics | FileFlagOpenReparsePoint,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        using (handle)
        {
            if (!GetFileInformationByHandle(handle, out var info))
            {
                return null;
            }

            var index = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
            var created = ((ulong)info.CreationTimeHigh << 32) | info.CreationTimeLow;
            var identity = new FileIdentity(info.VolumeSerialNumber, index, created);
            return identity.IsEmpty ? null : identity;
        }
    }

    public string? GetVolumeRoot(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return null;
        }

        string root;
        try
        {
            root = Path.GetPathRoot(Path.GetFullPath(fullPath)) ?? string.Empty;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        return string.IsNullOrEmpty(root) ? null : root;
    }

    public bool IsSameFile(string firstPath, string secondPath)
    {
        var first = TryGet(firstPath);
        var second = TryGet(secondPath);
        return first is not null && second is not null && first.Value == second.Value;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle hFile, out ByHandleFileInformation lpFileInformation);

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public uint CreationTimeLow;
        public uint CreationTimeHigh;
        public uint LastAccessTimeLow;
        public uint LastAccessTimeHigh;
        public uint LastWriteTimeLow;
        public uint LastWriteTimeHigh;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }
}
