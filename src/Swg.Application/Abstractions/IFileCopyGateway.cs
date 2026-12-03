namespace Swg.Application.Abstractions;

public interface IFileCopyGateway
{
    /// <summary>复制文件，目标已存在时失败（不覆盖）。</summary>
    bool TryCopy(string sourcePath, string targetPath, out string? errorCode);
}
