namespace Swg.Domain.Model;

/// <summary>
/// NTFS 文件身份：卷序列号 + 文件索引 + 创建时间。
/// 硬链接的多个路径共享同一身份，所以"是不是同一个文件"只能靠它判断，
/// 不能靠路径字符串、大小或修改时间（三条都不可靠）。
/// 只比索引还不够：NTFS 会复用 MFT 记录号，删掉一个名字再新建同名文件时，
/// 新文件可能拿到同一个索引（实测本机就会复用），必须把创建时间也算进去。
/// </summary>
public readonly record struct FileIdentity(
    uint VolumeSerialNumber,
    ulong FileIndex,
    ulong CreationTimeUtc)
{
    public bool IsEmpty => VolumeSerialNumber == 0 && FileIndex == 0;

    public override string ToString() => $"{VolumeSerialNumber:X8}:{FileIndex:X16}:{CreationTimeUtc:X16}";
}
