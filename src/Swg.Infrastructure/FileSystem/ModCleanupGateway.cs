using System.IO;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.FileSystem;

/// <summary>
/// 整目录移动/删除的唯一实现。
/// 移动要求目标不存在；删除是递归删除，调用前必须已经拿到用户确认。
/// </summary>
public sealed class ModCleanupGateway : IModCleanupGateway
{
    public bool TryMoveDirectory(string sourcePath, string targetPath, out string? errorCode)
    {
        errorCode = null;

        try
        {
            if (Directory.Exists(targetPath))
            {
                errorCode = "target_exists";
                return false;
            }

            Directory.Move(sourcePath, targetPath);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            errorCode = "source_missing";
            return false;
        }
        catch (IOException ex)
        {
            errorCode = ex.HResult == unchecked((int)0x80070011) ? "cross_volume" : "io_error";
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            errorCode = "access_denied";
            return false;
        }
    }

    public bool TryDeleteDirectory(string path, out string? errorCode)
    {
        errorCode = null;

        try
        {
            if (!Directory.Exists(path))
            {
                errorCode = "source_missing";
                return false;
            }

            Directory.Delete(path, recursive: true);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            errorCode = "source_missing";
            return false;
        }
        catch (IOException)
        {
            errorCode = "in_use";
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            errorCode = "access_denied";
            return false;
        }
    }
}
