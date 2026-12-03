using Swg.Application.Abstractions;
using Swg.Infrastructure.Data;

namespace Swg.Infrastructure.Data.Repositories;

/// <summary>setting 表当 key-value 用：界面开关这类小配置不值得单开表。</summary>
public sealed class SettingStore(SwgDatabase database) : IUserSettings
{
    public async Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken cancellationToken = default)
    {
        var raw = await database.WriteAsync<string?>(async (connection, transaction, token) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT value FROM setting WHERE key = $k";
            command.Parameters.AddWithValue("$k", key);
            return (string?)await command.ExecuteScalarAsync(token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        return raw switch
        {
            null => fallback,
            "1" => true,
            "0" => false,
            _ => bool.TryParse(raw, out var parsed) ? parsed : fallback,
        };
    }

    public Task SetBoolAsync(string key, bool value, CancellationToken cancellationToken = default)
        => database.WriteAsync<bool>(async (connection, transaction, token) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO setting (key, value, updated_at) VALUES ($k, $v, $t)
                ON CONFLICT(key) DO UPDATE SET value = $v, updated_at = $t;
                """;
            command.Parameters.AddWithValue("$k", key);
            command.Parameters.AddWithValue("$v", value ? "1" : "0");
            command.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, cancellationToken);
}
