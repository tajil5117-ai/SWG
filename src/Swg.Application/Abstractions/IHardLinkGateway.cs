namespace Swg.Application.Abstractions;

public sealed record HardLinkResult(bool Created, string? ErrorCode, string? Message)
{
    public static HardLinkResult Ok() => new(true, null, null);

    public static HardLinkResult Fail(string errorCode, string message) => new(false, errorCode, message);
}

public interface IHardLinkGateway
{
    /// <summary>创建硬链接。目标已存在时不得覆盖，返回失败。</summary>
    HardLinkResult TryCreate(string linkPath, string targetPath);

    /// <summary>linkPath 是否与 targetPath 指向同一个文件（同为硬链接副本）。</summary>
    bool IsHardLinkTo(string linkPath, string targetPath);
}
