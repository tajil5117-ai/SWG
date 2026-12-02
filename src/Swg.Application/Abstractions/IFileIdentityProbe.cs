using Swg.Domain.Model;

namespace Swg.Application.Abstractions;

public interface IFileIdentityProbe
{
    /// <summary>取文件身份；取不到（不存在、无权限、不是本地 NTFS）返回 null。</summary>
    FileIdentity? TryGet(string fullPath);

    /// <summary>卷根，例如 <c>D:\</c>。取不到返回 null。</summary>
    string? GetVolumeRoot(string fullPath);

    /// <summary>两个路径是否指向同一个文件（硬链接共享身份）。</summary>
    bool IsSameFile(string firstPath, string secondPath);
}
