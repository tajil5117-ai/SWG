namespace Swg.Application.Abstractions;

/// <summary>
/// 一次哈希的结果。Stable=false 表示"读的过程中文件变了"，这种哈希不能当校验依据。
/// </summary>
public sealed record HashOutcome(bool Success, string? Sha256, long SizeBytes, bool Stable, string? Error)
{
    public static HashOutcome Ok(string sha256, long size) => new(true, sha256, size, true, null);

    public static HashOutcome Unstable(string sha256, long size) => new(true, sha256, size, false, "读取过程中文件发生变化");

    public static HashOutcome Failed(string error) => new(false, null, 0, false, error);
}

public interface IFileHasher
{
    HashOutcome TryHash(string fullPath);
}
