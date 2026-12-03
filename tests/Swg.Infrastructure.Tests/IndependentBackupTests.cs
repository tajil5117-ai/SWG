using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Application.Backup;
using Swg.Infrastructure.Data;
using Swg.Infrastructure.Data.Repositories;
using Swg.Infrastructure.FileSystem;
using Swg.Domain.Model;
using Xunit;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// 独立备份的底线性质：复制是真复制、校验是真校验、失败是真失败。
/// 与硬链接用例配对看：那边证明"改写链接会改原件"，这边证明"备份不受原件影响"。
/// </summary>
public sealed class IndependentBackupTests : IAsyncLifetime
{
    private string _dataRoot = null!;
    private SwgDatabase _database = null!;
    private ProtectionRepository _repository = null!;
    private ModRepository _mods = null!;
    private readonly FileTree _tree = new();
    private readonly FileHasher _hasher = new();
    private readonly FileCopier _copier = new();

    public async ValueTask InitializeAsync()
    {
        _dataRoot = TestPaths.NewDirectory("backup-data");
        _database = new SwgDatabase(DatabaseOptions.ForDataRoot(_dataRoot));
        await _database.InitializeAsync(TestContext.Current.CancellationToken);
        _repository = new ProtectionRepository(_database);
        _mods = new ModRepository(_database);
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task 独立备份复制文件并在复制后逐个校验()
    {
        var source = NewSource("mod-a", ("a.txt", "alpha"), ("sub/b.txt", "beta"));
        var service = NewService();
        var modId = await EnsureModAsync(0, 1623730, 9001);

        var summary = service.Create(modId, 1623730, 9001, source, _dataRoot);

        Assert.True(summary.Created);
        Assert.Equal(2, summary.FileCount);
        Assert.Equal("verified", summary.VerifyState);
        Assert.True(File.Exists(Path.Combine(summary.RootPath!, "a.txt")));
        Assert.True(File.Exists(Path.Combine(summary.RootPath!, "sub", "b.txt")));
        Assert.True(File.Exists(Path.Combine(summary.RootPath!, "manifest.json")));

        var records = await _repository.ListByModAsync(modId, TestContext.Current.CancellationToken);
        Assert.Single(records);
        Assert.Equal("independent", records[0].Kind);
        Assert.Equal("verified", records[0].VerifyState);
        Assert.NotNull(records[0].VerifiedAt);
    }

    [Fact]
    public async Task 改写原件不影响备份而重新校验仍通过()
    {
        var source = NewSource("mod-b", ("a.txt", "original"));
        var service = NewService();
        var modId = await EnsureModAsync(0, 1623730, 9002);
        var summary = service.Create(modId, 1623730, 9002, source, _dataRoot);

        File.WriteAllText(Path.Combine(source, "a.txt"), "changed-after-backup");

        var records = await _repository.ListByModAsync(modId, TestContext.Current.CancellationToken);
        var state = service.Verify(records[0].Id, modId, summary.RootPath!, summary.ManifestSha256!);

        Assert.Equal("verified", state);
        Assert.Equal("original", File.ReadAllText(Path.Combine(summary.RootPath!, "a.txt")));
        Assert.Equal("changed-after-backup", File.ReadAllText(Path.Combine(source, "a.txt")));
    }

    [Fact]
    public async Task 备份内容被改后校验必须判失败并记录原因()
    {
        var source = NewSource("mod-c", ("a.txt", "trust-me"));
        var service = NewService();
        var modId = await EnsureModAsync(0, 1623730, 9003);
        var summary = service.Create(modId, 1623730, 9003, source, _dataRoot);

        File.WriteAllText(Path.Combine(summary.RootPath!, "a.txt"), "tampered");

        var records = await _repository.ListByModAsync(modId, TestContext.Current.CancellationToken);
        var state = service.Verify(records[0].Id, modId, summary.RootPath!, summary.ManifestSha256!);

        Assert.Equal("failed", state);

        var after = await _repository.ListByModAsync(modId, TestContext.Current.CancellationToken);
        Assert.Equal("failed", after[0].VerifyState);
        Assert.Equal("content_mismatch", after[0].VerifyReason);
        Assert.NotNull(after[0].VerifyFailedAt);
    }

    [Fact]
    public async Task 备份清单记录的是每个文件的真实哈希()
    {
        var source = NewSource("mod-d", ("a.txt", "hash-me"));
        var modId = await EnsureModAsync(0, 1623730, 9004);
        var summary = NewService().Create(modId, 1623730, 9004, source, _dataRoot);

        var manifest = JsonSerializer.Deserialize<SortedDictionary<string, string>>(
            File.ReadAllText(Path.Combine(summary.RootPath!, "manifest.json")))!;

        Assert.Single(manifest);
        Assert.Equal(_hasher.TryHash(Path.Combine(source, "a.txt")).Sha256, manifest["a.txt"]);
    }

    [Fact]
    public void 哈希读不到文件时给出失败而不是空结论()
    {
        var missing = _hasher.TryHash(Path.Combine(_dataRoot, "nope.bin"));
        Assert.False(missing.Success);
        Assert.Equal("file_missing", missing.Error);

        var path = Path.Combine(_dataRoot, "ok.bin");
        File.WriteAllText(path, "abc");
        var first = _hasher.TryHash(path);
        var second = _hasher.TryHash(path);
        Assert.True(first.Success);
        Assert.True(first.Stable);
        Assert.Equal(first.Sha256, second.Sha256);
    }

    [Fact]
    public void 复制目标已存在时拒绝覆盖()
    {
        var source = Path.Combine(_dataRoot, "src.txt");
        var target = Path.Combine(_dataRoot, "dst.txt");
        File.WriteAllText(source, "one");
        File.WriteAllText(target, "two");

        var copied = _copier.TryCopy(source, target, out var error);

        Assert.False(copied);
        Assert.Equal("target_exists", error);
        Assert.Equal("two", File.ReadAllText(target));
    }

    [Fact]
    public async Task 基线落库后能读回最新一份()
    {
        var repository = new BaselineRepository(_database);
        await repository.CreateAsync(
            "v1",
            [
                (21, new BaselineFileEntry("a.txt", "hash-a", 10)),
                (21, new BaselineFileEntry("b.txt", "hash-b", 20)),
                (22, new BaselineFileEntry("c.txt", "hash-c", 30)),
            ],
            "首份基线",
            TestContext.Current.CancellationToken);

        var latest = await repository.ListLatestAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, latest.Count);
        Assert.Equal(1, await repository.CountAsync(TestContext.Current.CancellationToken));
        Assert.Contains(latest, entry => entry.ModId == 22 && entry.File.RelativePath == "c.txt");
    }

    private async Task<long> EnsureModAsync(long modId, long appId, long workshopId)
    {
        var mod = new Mod(
            modId,
            appId,
            workshopId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            $"模组 {workshopId}",
            null,
            ModSource.Workshop,
            IdentityConfidence.Confirmed,
            DateTimeOffset.UtcNow,
            null,
            null,
            false);
        return await _mods.UpsertAsync(mod, TestContext.Current.CancellationToken);
    }

    private string NewSource(string name, params (string Path, string Content)[] files)
    {
        var root = TestPaths.NewDirectory(name);
        foreach (var (relative, content) in files)
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        return root;
    }

    private IndependentBackupService NewService()
        => new(_tree, _hasher, _copier, _repository, new FixedClock(), new NullLogger());

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 2, 15, 30, 0, TimeSpan.Zero);

        public DateTimeOffset LocalNow => UtcNow.ToLocalTime();
    }

    private sealed class NullLogger : IAppLogger
    {
        public void Write(LogEntry entry)
        {
        }

        public void Info(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Warn(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Error(string eventName, string message, Exception? exception = null, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }
    }
}
