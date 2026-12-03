using Swg.Application.Abstractions;
using Swg.Infrastructure.Data;

namespace Swg.Infrastructure.Data.Repositories;

/// <summary>保护策略与实测速度都存在 setting 表里：一张 key-value 足够，不为两条记录再开表。</summary>
public sealed class ProtectionPolicyStore(SwgDatabase database) : IProtectionPolicy, IProtectionTimingStore
{
    private const string GamePrefix = "protection.game.";
    private const string ModPrefix = "protection.mod.";
    private const string SpeedKey = "protection.lastRun.secondsPerMod";

    public async Task<bool> IsAutoProtectAllowedAsync(long appId, string workshopId, CancellationToken ct = default)
    {
        var mod = await ReadAsync(ModPrefix + workshopId, ct).ConfigureAwait(false);
        if (mod is not null)
        {
            return mod != "0";
        }

        var game = await ReadAsync(GamePrefix + appId.ToString(System.Globalization.CultureInfo.InvariantCulture), ct).ConfigureAwait(false);
        return game != "0";
    }

    public Task SetAsync(ProtectionPolicyScope scope, string targetKey, bool enabled, CancellationToken ct = default)
        => WriteAsync(Prefix(scope) + targetKey, enabled ? "1" : "0", ct);

    public Task RemoveAsync(ProtectionPolicyScope scope, string targetKey, CancellationToken ct = default)
        => database.WriteAsync<bool>(async (connection, transaction, token) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM setting WHERE key = $k";
            command.Parameters.AddWithValue("$k", Prefix(scope) + targetKey);
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, ct);

    public async Task<IReadOnlyDictionary<string, bool>> ListAsync(ProtectionPolicyScope scope, CancellationToken ct = default)
    {
        var prefix = Prefix(scope);
        return await database.WriteAsync<IReadOnlyDictionary<string, bool>>(async (connection, transaction, token) =>
        {
            var result = new Dictionary<string, bool>(StringComparer.Ordinal);
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT key, value FROM setting WHERE key LIKE $p";
            command.Parameters.AddWithValue("$p", prefix + "%");
            using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                result[reader.GetString(0)[prefix.Length..]] = reader.GetString(1) != "0";
            }

            return result;
        }, ct).ConfigureAwait(false);
    }

    public async Task<double?> GetSecondsPerModAsync(CancellationToken ct = default)
    {
        var raw = await ReadAsync(SpeedKey, ct).ConfigureAwait(false);
        return double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : null;
    }

    public async Task SaveAsync(int mods, TimeSpan elapsed, CancellationToken ct = default)
    {
        if (mods <= 0)
        {
            return;
        }

        var perMod = elapsed.TotalSeconds / mods;
        await WriteAsync(SpeedKey, perMod.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), ct).ConfigureAwait(false);
    }

    private static string Prefix(ProtectionPolicyScope scope) => scope == ProtectionPolicyScope.Game ? GamePrefix : ModPrefix;

    private Task<string?> ReadAsync(string key, CancellationToken ct)
        => database.WriteAsync<string?>(async (connection, transaction, token) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT value FROM setting WHERE key = $k";
            command.Parameters.AddWithValue("$k", key);
            return (string?)await command.ExecuteScalarAsync(token).ConfigureAwait(false);
        }, ct);

    private Task WriteAsync(string key, string value, CancellationToken ct)
        => database.WriteAsync<bool>(async (connection, transaction, token) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO setting(key, value, updated_at) VALUES ($k, $v, $now)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at
                """;
            command.Parameters.AddWithValue("$k", key);
            command.Parameters.AddWithValue("$v", value);
            command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture));
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, ct);
}
