namespace Swg.Application.Abstractions;

public sealed record FileTreeEntry(string RelativePath, long SizeBytes);

public interface IFileTree
{
    /// <summary>文件是否存在。只读判断。</summary>
    bool FileExists(string fullPath);

    /// <summary>目录是否存在。只读判断，不做任何创建。</summary>
    bool DirectoryExists(string fullPath);

    /// <summary>列出目录下的文件（相对路径 + 大小）。跳过重解析点，避免跟随符号链接跑到目录树外。</summary>
    IReadOnlyList<FileTreeEntry> ListFiles(string rootPath);

    /// <summary>建目录（幂等）。只建目录，不删除、不覆盖任何文件。</summary>
    void EnsureDirectory(string fullPath);

    /// <summary>读文本文件；不存在或读失败返回 null（调用方据此判"不可读"，不要当成空文件）。</summary>
    string? ReadAllText(string fullPath);

    /// <summary>按顺序尝试建目录，返回第一个真的建成的路径；全部不可写返回 null，并给出最后一次失败原因。</summary>
    string? EnsureFirstWritable(IReadOnlyList<string> candidates, out string? lastError);
}
