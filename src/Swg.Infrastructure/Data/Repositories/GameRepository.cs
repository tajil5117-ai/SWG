using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Data.Repositories;

public sealed class GameRepository(SwgDatabase database) : IGameRepository
{
    public Task UpsertManyAsync(IReadOnlyList<InstalledGame> games, CancellationToken cancellationToken)
    {
        if (games.Count == 0)
        {
            return Task.CompletedTask;
        }

        return database.WriteAsync(async (connection, transaction, token) =>
        {
            foreach (var game in games)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT INTO game (app_id, name, library_path, install_dir, size_bytes, last_updated, last_seen_at,
                                      playtime_minutes, last_played, cover_path)
                    VALUES ($app_id, $name, $library_path, $install_dir, $size_bytes, $last_updated, $seen,
                            $playtime, $last_played, $cover)
                    ON CONFLICT(app_id) DO UPDATE SET
                        name = excluded.name,
                        library_path = excluded.library_path,
                        install_dir = excluded.install_dir,
                        size_bytes = excluded.size_bytes,
                        last_updated = excluded.last_updated,
                        last_seen_at = excluded.last_seen_at,
                        playtime_minutes = excluded.playtime_minutes,
                        last_played = excluded.last_played,
                        cover_path = excluded.cover_path;
                    """;
                command.Parameters.AddWithValue("$app_id", game.AppId);
                command.Parameters.AddWithValue("$name", game.Name);
                command.Parameters.AddWithValue("$library_path", game.LibraryPath);
                command.Parameters.AddWithValue("$install_dir", (object?)game.InstallDir ?? DBNull.Value);
                command.Parameters.AddWithValue("$size_bytes", (object?)game.SizeOnDisk ?? DBNull.Value);
                command.Parameters.AddWithValue("$last_updated", (object?)(game.LastUpdated?.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")) ?? DBNull.Value);
                command.Parameters.AddWithValue("$seen", game.LastSeenAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'"));
                command.Parameters.AddWithValue("$playtime", (object?)game.PlaytimeMinutes ?? DBNull.Value);
                command.Parameters.AddWithValue("$last_played", (object?)game.LastPlayed?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") ?? DBNull.Value);
                command.Parameters.AddWithValue("$cover", (object?)game.CoverPath ?? DBNull.Value);
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            return 0;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<InstalledGame>> ListAsync(CancellationToken cancellationToken)
        => database.WriteAsync<IReadOnlyList<InstalledGame>>(async (connection, transaction, token) =>
        {
            var list = new List<InstalledGame>();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT app_id, name, library_path, install_dir, size_bytes, last_updated, playtime_minutes, last_played, cover_path FROM game ORDER BY name;";
            using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new InstalledGame(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetInt64(4),
                    reader.IsDBNull(5) ? null : DateTimeOffset.Parse(reader.GetString(5), System.Globalization.CultureInfo.InvariantCulture),
                    DateTimeOffset.UtcNow,
                    reader.IsDBNull(6) ? null : reader.GetInt64(6),
                    reader.IsDBNull(7) ? null : DateTimeOffset.Parse(reader.GetString(7), System.Globalization.CultureInfo.InvariantCulture),
                    reader.IsDBNull(8) ? null : reader.GetString(8)));
            }

            return list;
        }, cancellationToken);
}
