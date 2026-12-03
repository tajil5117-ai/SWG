using System.IO;
using Microsoft.Data.Sqlite;
using Swg.Infrastructure.Data.Migrations;

namespace Swg.Infrastructure.Data;

/// <summary>
/// 数据库入口：负责建目录、跑迁移、按约定开连接、串行化写入（《06 技术架构》§6.1）。
/// 1 个写连接串行 + N 个读连接；所有批量写在显式事务内。
/// </summary>
public sealed class SwgDatabase(DatabaseOptions options, IReadOnlyList<Migration>? migrations = null)
    : IAsyncDisposable, IDisposable
{
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private int _schemaVersion;
    private bool _disposed;

    public DatabaseOptions Options { get; } = options;

    public IReadOnlyList<Migration> Migrations { get; } = migrations ?? MigrationCatalog.FromAssembly();

    public int SchemaVersion => Volatile.Read(ref _schemaVersion);

    /// <summary>
    /// 初始化：建目录 → 迁移前备份现有库（swg.db.bak-&lt;版本&gt;）→ 按序迁移。
    /// 备份失败不阻断启动，但会写日志（由调用方决定），迁移失败则回滚并抛出。
    /// </summary>
    public async Task<MigrationOutcome> InitializeAsync(
        CancellationToken cancellationToken = default,
        Action<string>? warn = null)
    {
        Directory.CreateDirectory(Options.Directory);

        var current = await new MigrationRunner(Open, Migrations)
            .GetCurrentVersionAsync(cancellationToken)
            .ConfigureAwait(false);

        if (current > 0 && File.Exists(Options.DatabasePath))
        {
            var backup = $"{Options.DatabasePath}.bak-{current:000}";
            try
            {
                File.Copy(Options.DatabasePath, backup, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warn?.Invoke($"迁移前备份失败（不阻断启动）：{ex.Message}");
            }
        }

        var outcome = await new MigrationRunner(Open, Migrations).RunAsync(cancellationToken).ConfigureAwait(false);
        Volatile.Write(ref _schemaVersion, outcome.ToVersion);
        return outcome;
    }

    /// <summary>开一个连接并套用连接级 PRAGMA（foreign_keys / busy_timeout / synchronous）。</summary>
    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Options.DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true,
        }.ToString());

        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText =
            $"""
             PRAGMA foreign_keys = ON;
             PRAGMA busy_timeout = {Options.BusyTimeoutMs};
             PRAGMA journal_mode = WAL;
             PRAGMA synchronous = NORMAL;
             """;
        command.ExecuteNonQuery();

        return connection;
    }

    /// <summary>写入串行化：同一时刻只允许一个写事务，避免 SQLITE_BUSY 抖动。</summary>
    /// <summary>
    /// 写入串行化：同一时刻只允许一个写事务，避免 SQLITE_BUSY 抖动。
    /// Microsoft.Data.Sqlite 的“异步”方法底层仍是同步 IO，直接在界面线程调用会把窗口钉住，
    /// 所以整段事务丢到线程池上跑，调用方 await 回来时线程是自由的。
    /// </summary>
    public async Task<T> WriteAsync<T>(
        Func<SqliteConnection, SqliteTransaction, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                await using var connection = Open();
                await using var transaction = (SqliteTransaction)await connection
                    .BeginTransactionAsync(cancellationToken)
                    .ConfigureAwait(false);

                try
                {
                    var result = await work(connection, transaction, cancellationToken).ConfigureAwait(false);
                    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                    return result;
                }
                catch
                {
                    await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    throw;
                }
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            _writeGate.Dispose();
            SqliteConnection.ClearAllPools();
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 容器（Microsoft.Extensions.DependencyInjection）默认按同步方式释放单例，
    /// 所以这里必须同时实现 IDisposable，否则退出时会抛被全局异常钩子捕到。
    /// </summary>
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}
