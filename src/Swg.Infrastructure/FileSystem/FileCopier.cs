using System.IO;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.FileSystem;

/// <summary>复制文件。目标已存在直接失败，绝不覆盖。</summary>
public sealed class FileCopier : IFileCopyGateway
{
    public bool TryCopy(string sourcePath, string targetPath, out string? errorCode)
    {
        if (File.Exists(targetPath))
        {
            errorCode = "target_exists";
            return false;
        }

        try
        {
            File.Copy(sourcePath, targetPath, overwrite: false);
            errorCode = null;
            return true;
        }
        catch (FileNotFoundException)
        {
            errorCode = "source_missing";
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            errorCode = "path_missing";
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            errorCode = "access_denied";
            return false;
        }
        catch (IOException)
        {
            errorCode = "io_error";
            return false;
        }
    }
}
