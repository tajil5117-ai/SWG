using Swg.Application.Abstractions;
using Swg.Application.Protection;
using Swg.Infrastructure.FileSystem;
using Swg.Infrastructure.Windows;
using Xunit;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// 硬链接保护的核心安全性质：身份判定靠句柄不靠路径、目标已存在绝不覆盖、
/// 重复执行幂等、原件永不被动。
/// 这些用例在真实 NTFS 上跑真硬链接（假实现证明不了任何事）。
/// </summary>
public sealed class HardLinkProtectionTests
{
    private readonly string _root = TestPaths.NewDirectory("hardlink");
    private readonly FileIdentityProbe _identity = new();
    private readonly HardLinkGateway _links;

    public HardLinkProtectionTests() => _links = new HardLinkGateway(_identity);

    [Fact]
    public void 硬链接与原件共享文件身份而复制件不共享()
    {
        var original = Write("a.txt", "hello");
        var copy = Path.Combine(_root, "copy.txt");
        File.Copy(original, copy);
        var link = Path.Combine(_root, "link.txt");
        Assert.True(_links.TryCreate(link, original).Created);

        Assert.Equal(_identity.TryGet(original), _identity.TryGet(link));
        Assert.NotEqual(_identity.TryGet(original), _identity.TryGet(copy));
        Assert.True(_identity.IsSameFile(original, link));
        Assert.False(_identity.IsSameFile(original, copy));
    }

    [Fact]
    public void 建链后改动内容两边同时可见说明这不是独立备份()
    {
        var original = Write("b.txt", "v1");
        var link = Path.Combine(_root, "b-link.txt");
        Assert.True(_links.TryCreate(link, original).Created);

        File.WriteAllText(original, "v2");
        Assert.Equal("v2", File.ReadAllText(link));
    }

    [Fact]
    public void 目标已存在时拒绝建链且不覆盖()
    {
        var original = Write("c.txt", "source");
        var occupied = Write("c-occupied.txt", "keep me");

        var result = _links.TryCreate(occupied, original);

        Assert.False(result.Created);
        Assert.Equal("target_exists", result.ErrorCode);
        Assert.Equal("keep me", File.ReadAllText(occupied));
    }

    [Fact]
    public void 跨卷建链必须失败而不是假装成功()
    {
        var original = Write("d.txt", "x");
        var otherVolume = Path.Combine("Z:", "swg-never-exists", "d.txt");

        var result = _links.TryCreate(otherVolume, original);

        Assert.False(result.Created);
        Assert.NotNull(result.ErrorCode);
    }

    [Fact]
    public void 保护目录按卷拼接且拒绝落在steamapps内()
    {
        Assert.Equal(@"E:\SWG-Protection\1623730\123", ProtectionRootResolver.Resolve(@"E:\", 1623730, 123));
        Assert.Null(ProtectionRootResolver.Resolve(@"E:\SteamLibrary\steamapps\common", 1, 1));
        Assert.Null(ProtectionRootResolver.Resolve(null, 1, 1));
        Assert.Null(ProtectionRootResolver.Resolve(@"E:\", 0, 1));
        Assert.True(ProtectionRootResolver.IsInsideSteamApps(@"E:\Steam\steamapps\workshop"));
    }

    [Fact]
    public void 建保护幂等且第二次全部跳过()
    {
        var source = TestPaths.NewDirectory("hardlink-source");
        Directory.CreateDirectory(Path.Combine(source, "sub"));
        File.WriteAllText(Path.Combine(source, "one.txt"), "1");
        File.WriteAllText(Path.Combine(source, "sub", "two.txt"), "22");

        var repository = new FakeProtectionRepository();
        var service = new ProtectionService(_identity, _links, new FileTree(), repository, new FixedClock(), new NullLogger());

        // 保护根优先落卷根（\SWG-Protection\...）。仓库放在可写卷上时确实会落到那里，
        // 所以用一组不会和真实模组重号的 ID，并在断言后清掉本次创建的目录。
        const long appId = 990001;
        const long workshopId = 990003;
        var dataRoot = TestPaths.NewDirectory("hardlink-data");
        try
        {
            var first = service.Protect(7, appId, workshopId, source, dataRoot);
            var second = service.Protect(7, appId, workshopId, source, dataRoot);

            Assert.NotNull(first.RootPath);
            Assert.Equal(2, first.Linked);
            Assert.Equal(2, second.Total);
            Assert.Equal(0, second.Linked);
            Assert.Equal(2, second.Skipped);
            Assert.True(File.Exists(Path.Combine(source, "one.txt")));
            // 重复运行不制造第二条记录（同一模组同一位置只保留一条），但文件级结果仍然是"两个都跳过"。
            Assert.Single(repository.Added);
            Assert.Equal("hard_link", repository.Added[0].Kind);
            Assert.Equal(2, repository.Added[0].FileCount);
        }
        finally
        {
            CleanupProtectionRoots(dataRoot, appId, workshopId);
        }
    }

    [Fact]
    public void 保护路径被占用时不覆盖也不计入保护()
    {
        var source = TestPaths.NewDirectory("hardlink-occupied-source");
        File.WriteAllText(Path.Combine(source, "keep.txt"), "source-bytes");

        var repository = new FakeProtectionRepository();
        var service = new ProtectionService(_identity, _links, new FileTree(), repository, new FixedClock(), new NullLogger());

        var dataRoot = TestPaths.NewDirectory("hardlink-occupied-data");
        var first = service.Protect(8, 1623730, 777, source, dataRoot);
        Assert.Equal(1, first.Linked);

        // 模拟"保护路径被别的文件占了"：先删掉链接名（原件不受影响），再放一份独立文件。
        // 注意：不能直接改写硬链接——那会连原件一起改，这正是"硬链接不是独立备份"的实证。
        var protectionRoot = first.RootPath!;
        var protectedFile = Path.Combine(protectionRoot, "keep.txt");
        File.Delete(protectedFile);
        File.WriteAllText(protectedFile, "someone-else");
        Assert.False(_links.IsHardLinkTo(protectedFile, Path.Combine(source, "keep.txt")));

        var second = service.Protect(8, 1623730, 777, source, dataRoot);

        Assert.Equal(0, second.Linked);
        Assert.Equal(1, second.Failed);
        Assert.Equal("someone-else", File.ReadAllText(protectedFile));
        Assert.Equal("source-bytes", File.ReadAllText(Path.Combine(source, "keep.txt")));
    }

    [Fact]
    public void 原件目录不存在时只报原因不写任何保护记录()
    {
        var repository = new FakeProtectionRepository();
        var service = new ProtectionService(_identity, _links, new FileTree(), repository, new FixedClock(), new NullLogger());

        var summary = service.Protect(9, 1623730, 999, Path.Combine(_root, "missing"), TestPaths.NewDirectory("hardlink-missing-data"));

        Assert.Equal(0, summary.Total);
        Assert.Empty(repository.Added);
        Assert.Contains(summary.Issues, issue => issue.Contains("不存在", StringComparison.Ordinal));
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(_root);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>删掉本次测试可能建出来的保护目录：数据目录兜底，或卷根下的 SWG-Protection\app\ws。</summary>
    private static void CleanupProtectionRoots(string dataRoot, long appId, long workshopId)
    {
        var targets = new List<string> { Path.Combine(dataRoot, "Protection") };

        if (Path.GetPathRoot(Path.GetFullPath(dataRoot)) is { Length: > 0 } volumeRoot)
        {
            targets.Add(Path.Combine(volumeRoot, "SWG-Protection", appId.ToString(), workshopId.ToString()));
        }

        foreach (var path in targets)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private sealed class FakeProtectionRepository : IProtectionRepository
    {
        public List<ProtectionRecord> Added { get; } = [];
        public Task<IReadOnlyList<ProtectionRecord>> ListByKindAsync(string kind, int limit, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ProtectionRecord>>(Added.Where(r => r.Kind == kind).Take(limit).ToList());


        public Task<long> AddAsync(ProtectionRecord record, CancellationToken cancellationToken)
        {
            Added.Add(record);
            return Task.FromResult((long)Added.Count);
        }

        public Task<IReadOnlyList<ProtectionRecord>> ListByModAsync(long modId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ProtectionRecord>>(Added.Where(r => r.ModId == modId).ToList());

        public Task<bool> ExistsAsync(long modId, string kind, string relativePath, CancellationToken cancellationToken)
            => Task.FromResult(Added.Any(r => r.ModId == modId && r.Kind == kind && r.RelativePath == relativePath));

        public List<(long Id, string State, string? Reason)> Verifications { get; } = [];

        public Task UpdateVerifyAsync(long id, string verifyState, DateTimeOffset? failedAt, string? reason, CancellationToken cancellationToken)
        {
            Verifications.Add((id, verifyState, reason));
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 2, 15, 0, 0, TimeSpan.Zero);

        public DateTimeOffset LocalNow => UtcNow.ToLocalTime();
    }

    private sealed class NullLogger : IAppLogger
    {
        public void Write(LogEntry entry)
        {
        }

        public void Info(string @event, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Warn(string @event, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Error(string @event, string message, Exception? exception = null, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }
    }
}
