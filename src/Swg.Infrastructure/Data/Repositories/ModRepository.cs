using Microsoft.Data.Sqlite;
using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Data.Repositories;

/// <summary>模组档案与六维状态的手写 SQL 仓储（《06 技术架构》§6.2 / §9）。</summary>
public sealed class ModRepository(SwgDatabase database) : IModRepository
{
    public Task<long> UpsertAsync(Mod mod, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            if (!string.IsNullOrWhiteSpace(mod.WorkshopId) && mod.AppId is { } appId)
            {
                await using var update = connection.CreateCommand();
                update.Transaction = transaction;
                update.CommandText =
                    """
                    UPDATE mod SET name = $name, author = $author, source = $source,
                                   identity_confidence = $confidence,
                                   user_tag = $tag, user_note = $note, user_hidden = $hidden,
                                   display_name = COALESCE($displayName, display_name),
                                   icon_path = COALESCE($iconPath, icon_path),
                                   user_display_name = COALESCE($userDisplayName, user_display_name)
                    WHERE app_id = $appId AND workshop_id = $workshopId
                    RETURNING id;
                    """;
                BindMod(update, mod);
                update.Parameters.AddWithValue("$appId", appId);
                update.Parameters.AddWithValue("$workshopId", mod.WorkshopId);

                var updated = await update.ExecuteScalarAsync(token).ConfigureAwait(false);
                if (updated is not null and not DBNull)
                {
                    return Convert.ToInt64(updated);
                }
            }

            await using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText =
                """
                INSERT INTO mod(app_id, workshop_id, name, author, source, identity_confidence,
                                first_seen_at, user_tag, user_note, user_hidden, display_name, icon_path,
                                user_display_name)
                VALUES ($appId, $workshopId, $name, $author, $source, $confidence,
                        $firstSeen, $tag, $note, $hidden, $displayName, $iconPath, $userDisplayName)
                RETURNING id;
                """;
            BindMod(insert, mod);
            insert.Parameters.AddWithValue("$appId", (object?)mod.AppId ?? DBNull.Value);
            insert.Parameters.AddWithValue("$workshopId", (object?)mod.WorkshopId ?? DBNull.Value);
            insert.Parameters.AddWithValue("$firstSeen", SqliteText.Utc(mod.FirstSeenAt));

            var id = await insert.ExecuteScalarAsync(token).ConfigureAwait(false);
            return Convert.ToInt64(id);
        }, cancellationToken);

    public async Task<Mod?> FindByWorkshopIdAsync(
        long appId,
        string workshopId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectModSql + " WHERE app_id = $appId AND workshop_id = $workshopId;";
        command.Parameters.AddWithValue("$appId", appId);
        command.Parameters.AddWithValue("$workshopId", workshopId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadMod(reader) : null;
    }

    public async Task<ModStateSnapshot?> GetStateAsync(long modId, CancellationToken cancellationToken = default)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT mod_id, subscription, platform, file, integrity, protection, user_manage, updated_at
            FROM mod_state WHERE mod_id = $modId;
            """;
        command.Parameters.AddWithValue("$modId", modId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new ModStateSnapshot(
            reader.GetInt64(0),
            SqliteText.Subscription(reader.GetString(1)),
            SqliteText.Platform(reader.GetString(2)),
            SqliteText.File(reader.GetString(3)),
            SqliteText.Integrity(reader.GetString(4)),
            SqliteText.Protection(reader.GetString(5)),
            SqliteText.UserManage(reader.GetString(6)),
            SqliteText.ParseUtc(reader.GetString(7)));
    }

    public Task SaveStateAsync(ModStateSnapshot state, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO mod_state(mod_id, subscription, platform, file, integrity, protection, user_manage, updated_at)
                VALUES ($modId, $subscription, $platform, $file, $integrity, $protection, $userManage, $updatedAt)
                ON CONFLICT(mod_id) DO UPDATE SET
                    subscription = excluded.subscription,
                    platform = excluded.platform,
                    file = excluded.file,
                    integrity = excluded.integrity,
                    protection = excluded.protection,
                    user_manage = excluded.user_manage,
                    updated_at = excluded.updated_at;
                """;
            command.Parameters.AddWithValue("$modId", state.ModId);
            command.Parameters.AddWithValue("$subscription", SqliteText.Of(state.Subscription));
            command.Parameters.AddWithValue("$platform", SqliteText.Of(state.Platform));
            command.Parameters.AddWithValue("$file", SqliteText.Of(state.File));
            command.Parameters.AddWithValue("$integrity", SqliteText.Of(state.Integrity));
            command.Parameters.AddWithValue("$protection", SqliteText.Of(state.Protection));
            command.Parameters.AddWithValue("$userManage", SqliteText.Of(state.UserManage));
            command.Parameters.AddWithValue("$updatedAt", SqliteText.Utc(state.UpdatedAt));

            return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }, cancellationToken);

    public async Task<IReadOnlyList<ModWithState>> ListAsync(
        int limit,
        CancellationToken cancellationToken = default)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT m.id, m.app_id, m.workshop_id, m.name, m.author, m.source, m.identity_confidence,
                   m.first_seen_at, m.user_tag, m.user_note, m.user_hidden,
                   m.display_name, m.icon_path, m.user_display_name,
                   s.mod_id, s.subscription, s.platform, s.file, s.integrity, s.protection, s.user_manage, s.updated_at
            FROM mod m
            LEFT JOIN mod_state s ON s.mod_id = m.id
            ORDER BY m.id
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var rows = new List<ModWithState>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var mod = ReadMod(reader, offset: 0);
            ModStateSnapshot? state = null;
            if (!reader.IsDBNull(14))
            {
                state = new ModStateSnapshot(
                    reader.GetInt64(14),
                    SqliteText.Subscription(reader.GetString(15)),
                    SqliteText.Platform(reader.GetString(16)),
                    SqliteText.File(reader.GetString(17)),
                    SqliteText.Integrity(reader.GetString(18)),
                    SqliteText.Protection(reader.GetString(19)),
                    SqliteText.UserManage(reader.GetString(20)),
                    SqliteText.ParseUtc(reader.GetString(21)));
            }

            rows.Add(new ModWithState(mod, state));
        }

        return rows;
    }

    public Task SetUserDisplayNameAsync(long modId, string? name, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE mod SET user_display_name = $name WHERE id = $mod";
            command.Parameters.AddWithValue("$name", string.IsNullOrWhiteSpace(name) ? DBNull.Value : name.Trim());
            command.Parameters.AddWithValue("$mod", modId);
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    public Task UpdateIconPathAsync(long modId, string? iconPath, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE mod SET icon_path = $path WHERE id = $mod";
            command.Parameters.AddWithValue("$path", string.IsNullOrWhiteSpace(iconPath) ? DBNull.Value : iconPath);
            command.Parameters.AddWithValue("$mod", modId);
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    private const string SelectModSql =
        """
        SELECT id, app_id, workshop_id, name, author, source, identity_confidence,
               first_seen_at, user_tag, user_note, user_hidden, display_name, icon_path,
               user_display_name
        FROM mod
        """;

    private static void BindMod(SqliteCommand command, Mod mod)
    {
        command.Parameters.AddWithValue("$name", mod.Name);
        command.Parameters.AddWithValue("$author", (object?)mod.Author ?? DBNull.Value);
        command.Parameters.AddWithValue("$source", SqliteText.Of(mod.Source));
        command.Parameters.AddWithValue("$confidence", SqliteText.Of(mod.IdentityConfidence));
        command.Parameters.AddWithValue("$tag", (object?)mod.UserTag ?? DBNull.Value);
        command.Parameters.AddWithValue("$note", (object?)mod.UserNote ?? DBNull.Value);
        command.Parameters.AddWithValue("$hidden", mod.UserHidden ? 1 : 0);
        command.Parameters.AddWithValue("$displayName", (object?)mod.DisplayName ?? DBNull.Value);
        command.Parameters.AddWithValue("$iconPath", (object?)mod.IconPath ?? DBNull.Value);
        command.Parameters.AddWithValue("$userDisplayName", (object?)mod.UserDisplayName ?? DBNull.Value);
    }

    private static Mod ReadMod(SqliteDataReader reader, int offset = 0) => new(
        Id: reader.GetInt64(offset),
        AppId: reader.IsDBNull(offset + 1) ? null : reader.GetInt64(offset + 1),
        WorkshopId: reader.IsDBNull(offset + 2) ? null : reader.GetString(offset + 2),
        Name: reader.GetString(offset + 3),
        Author: reader.IsDBNull(offset + 4) ? null : reader.GetString(offset + 4),
        Source: SqliteText.Source(reader.GetString(offset + 5)),
        IdentityConfidence: SqliteText.Confidence(reader.GetString(offset + 6)),
        FirstSeenAt: SqliteText.ParseUtc(reader.GetString(offset + 7)),
        UserTag: reader.IsDBNull(offset + 8) ? null : reader.GetString(offset + 8),
        UserNote: reader.IsDBNull(offset + 9) ? null : reader.GetString(offset + 9),
        UserHidden: reader.GetInt64(offset + 10) != 0,
        DisplayName: reader.IsDBNull(offset + 11) ? null : reader.GetString(offset + 11),
        IconPath: reader.IsDBNull(offset + 12) ? null : reader.GetString(offset + 12),
        UserDisplayName: reader.IsDBNull(offset + 13) ? null : reader.GetString(offset + 13));
}
