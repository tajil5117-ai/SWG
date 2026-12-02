namespace Swg.Infrastructure.Tests;

/// <summary>
/// 测试数据一律落在仓库内 <c>artifacts/test-temp</c>，不碰 %TEMP%、不碰真实 Workshop 目录，
/// 也不依赖本机用户目录的写入权限（本机 %TEMP% 对测试进程不可写，已实测）。
/// </summary>
internal static class TestPaths
{
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    public static string NewDirectory(string category)
    {
        var path = Path.Combine(RepositoryRoot, "artifacts", "test-temp", category, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWG.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("未找到 SWG.slnx，无法定位仓库根目录");
    }
}
