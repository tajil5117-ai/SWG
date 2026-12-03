using Swg.Application.Abstractions;
using Swg.Application.Workshop;
using Swg.Domain.Model;
using Swg.Infrastructure.Data;
using Swg.Infrastructure.Data.Repositories;

namespace Swg.Infrastructure.Tests;

public sealed class ThumbnailTests : IAsyncLifetime
{
    private string _directory = string.Empty;

    public ValueTask InitializeAsync()
    {
        _directory = TestPaths.NewDirectory("thumbnail");
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class MemorySettings : IUserSettings
    {
        public Dictionary<string, bool> Values { get; } = [];
        public int Writes { get; private set; }

        public Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken cancellationToken = default)
            => Task.FromResult(Values.TryGetValue(key, out var value) ? value : fallback);

        public Task SetBoolAsync(string key, bool value, CancellationToken cancellationToken = default)
        {
            Values[key] = value;
            Writes++;
            return Task.CompletedTask;
        }
    }

    private sealed class StubIconSource(params MissingIconRow[] rows) : IMissingIconSource
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<MissingIconRow>> ListMissingIconAsync(
            int limit,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<MissingIconRow>>(rows.Take(limit).ToArray());
        }
    }

    private sealed class StubDownloader : IThumbnailDownloader
    {
        public List<string> Requested { get; } = [];

        public bool Succeed { get; init; } = true;

        public Task<ThumbnailDownload> DownloadAsync(
            string url,
            string destinationPath,
            CancellationToken cancellationToken = default)
        {
            Requested.Add(url);
            if (!Succeed)
            {
                return Task.FromResult(new ThumbnailDownload(false, 0, "HTTP 404"));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            File.WriteAllBytes(destinationPath, new byte[2048]);
            return Task.FromResult(new ThumbnailDownload(true, 2048, null));
        }
    }

    private sealed class StubModRepository : IModRepository
    {
        public Dictionary<long, string?> Icons { get; } = [];

        public Task<IReadOnlyList<ModWithState>> ListAsync(int limit, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ModWithState>>([]);

        public Task<Mod?> FindByWorkshopIdAsync(long appId, string workshopId, CancellationToken cancellationToken = default)
            => Task.FromResult<Mod?>(null);

        public Task<long> UpsertAsync(Mod mod, CancellationToken cancellationToken = default)
            => Task.FromResult(0L);

        public Task<ModStateSnapshot?> GetStateAsync(long modId, CancellationToken cancellationToken = default)
            => Task.FromResult<ModStateSnapshot?>(null);

        public Task SaveStateAsync(ModStateSnapshot snapshot, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task UpdateIconPathAsync(long modId, string? iconPath, CancellationToken cancellationToken = default)
        {
            Icons[modId] = iconPath;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task 设置默认关闭写入后可以读回()
    {
        await using var database = new SwgDatabase(DatabaseOptions.ForDataRoot(_directory));
        await database.InitializeAsync(TestContext.Current.CancellationToken);
        var store = new SettingStore(database);

        Assert.False(await store.GetBoolAsync(SettingKeys.DownloadThumbnails, fallback: false, TestContext.Current.CancellationToken));

        await store.SetBoolAsync(SettingKeys.DownloadThumbnails, true, TestContext.Current.CancellationToken);
        Assert.True(await store.GetBoolAsync(SettingKeys.DownloadThumbnails, fallback: false, TestContext.Current.CancellationToken));

        await store.SetBoolAsync(SettingKeys.DownloadThumbnails, false, TestContext.Current.CancellationToken);
        Assert.False(await store.GetBoolAsync(SettingKeys.DownloadThumbnails, fallback: true, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task 开关关着时一张都不下载()
    {
        var source = new StubIconSource(new MissingIconRow(1, 646570, 2211001, "https://example.invalid/a.jpg"));
        var downloader = new StubDownloader();
        var service = new ModThumbnailService(
            source, new StubModRepository(), new MemorySettings(), downloader, NullLogger.Instance, _directory);

        var summary = await service.FillAsync(10, TestContext.Current.CancellationToken);

        Assert.False(summary.Enabled);
        Assert.Equal(0, source.Calls);
        Assert.Empty(downloader.Requested);
    }

    [Fact]
    public async Task 开关开着时逐张下载成功写回路径失败只记账()
    {
        var settings = new MemorySettings();
        settings.Values[SettingKeys.DownloadThumbnails] = true;
        var repository = new StubModRepository();
        var source = new StubIconSource(
            new MissingIconRow(11, 646570, 2211001, "https://example.invalid/a.jpg"),
            new MissingIconRow(12, 646570, 2211002, "https://example.invalid/b.jpg"));
        var service = new ModThumbnailService(
            source, repository, settings, new StubDownloader { Succeed = false }, NullLogger.Instance, _directory);

        var failed = await service.FillAsync(10, TestContext.Current.CancellationToken);

        Assert.True(failed.Enabled);
        Assert.Equal(2, failed.Attempted);
        Assert.Equal(0, failed.Downloaded);
        Assert.Equal(2, failed.Failed);
        Assert.Equal(2, failed.Issues.Count);
        Assert.Empty(repository.Icons);

        var success = await new ModThumbnailService(
            source, repository, settings, new StubDownloader(), NullLogger.Instance, _directory)
            .FillAsync(10, TestContext.Current.CancellationToken);

        Assert.Equal(2, success.Downloaded);
        Assert.Equal(0, success.Failed);
        Assert.All(repository.Icons.Values, path => Assert.True(File.Exists(path)));
        Assert.Equal(
            Path.Combine(_directory, "646570", "2211001.jpg"),
            repository.Icons[11]);
    }

    private sealed class NullLogger : IAppLogger
    {
        public static NullLogger Instance { get; } = new();

        public void Write(LogEntry entry)
        {
        }

        public void Info(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Warn(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Error(string eventName, string message, Exception? exception = null,
            IReadOnlyDictionary<string, object?>? fields = null)
        {
        }
    }
}
