using System.IO;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.FileSystem;

/// <summary>改名/移动的唯一实现。目标已存在必须失败，绝不覆盖。</summary>
public sealed class FileMoveGateway : IFileMoveGateway
{
    public bool TryMove(string sourcePath, string targetPath, out string? errorCode)
    {
        errorCode = null;

        try
        {
            File.Move(sourcePath, targetPath, overwrite: false);
            return true;
        }
        catch (IOException)
        {
            errorCode = File.Exists(targetPath) ? "target_exists" : "io_error";
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            errorCode = "access_denied";
            return false;
        }
    }
}
