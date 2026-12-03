using System.IO;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.FileSystem;

/// <summary>目录枚举与建目录。只读枚举 + 建目录，删除和覆盖不在这个类里。</summary>
public sealed class FileTree : IFileTree
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
    };

    public bool FileExists(string fullPath)
        => File.Exists(fullPath);

    public bool DirectoryExists(string fullPath)
        => Directory.Exists(fullPath);

    public string? ReadAllText(string fullPath)
    {
        try
        {
            return File.Exists(fullPath) ? File.ReadAllText(fullPath) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }


    public IReadOnlyList<FileTreeEntry> ListFiles(string rootPath)
    {
        if (!Directory.Exists(rootPath))
        {
            return [];
        }

        var result = new List<FileTreeEntry>();
        foreach (var path in Directory.EnumerateFiles(rootPath, "*", Options))
        {
            var relative = Path.GetRelativePath(rootPath, path);
            long size;
            try
            {
                size = new FileInfo(path).Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            result.Add(new FileTreeEntry(relative, size));
        }

        result.Sort(static (a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        return result;
    }

    public void EnsureDirectory(string fullPath) => Directory.CreateDirectory(fullPath);

    public string? EnsureFirstWritable(IReadOnlyList<string> candidates, out string? lastError)
    {
        lastError = null;
        foreach (var candidate in candidates)
        {
            try
            {
                Directory.CreateDirectory(candidate);
                return candidate;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or NotSupportedException or ArgumentException)
            {
                // 换下一个候选；全部失败时由调用方如实记录，不假装成功。
                lastError = $"{candidate} → {ex.GetType().Name}: {ex.Message}";
            }
        }

        return null;
    }
}
