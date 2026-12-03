using System.IO;
using System.Security.Cryptography;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.FileSystem;

/// <summary>
/// SHA-256：读前读后各取一次元数据，两次不一致就标 Unstable——
/// 这种哈希不能当"校验通过"的依据，宁可不给结论。
/// </summary>
public sealed class FileHasher : IFileHasher
{
    public HashOutcome TryHash(string fullPath)
    {
        if (!File.Exists(fullPath))
        {
            return HashOutcome.Failed("file_missing");
        }

        FileInfo before;
        try
        {
            before = new FileInfo(fullPath);
            before.Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return HashOutcome.Failed("metadata_unavailable");
        }

        string hash;
        long size;
        try
        {
            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var sha = SHA256.Create();
            var digest = sha.ComputeHash(stream);
            hash = Convert.ToHexString(digest).ToLowerInvariant();
            size = stream.Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return HashOutcome.Failed("read_error");
        }

        try
        {
            var after = new FileInfo(fullPath);
            after.Refresh();
            var unchanged = after.Length == size && after.LastWriteTimeUtc == before.LastWriteTimeUtc;
            return unchanged ? HashOutcome.Ok(hash, size) : HashOutcome.Unstable(hash, size);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return HashOutcome.Unstable(hash, size);
        }
    }
}
