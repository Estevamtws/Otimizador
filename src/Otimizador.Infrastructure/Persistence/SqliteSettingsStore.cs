using System.Globalization;
using Microsoft.Data.Sqlite;
using Otimizador.Application.Settings;
using Otimizador.Domain.Operations;

namespace Otimizador.Infrastructure.Persistence;

public sealed class SqliteSettingsStore(SqliteDatabase database, TimeProvider timeProvider) : ISettingsStore, IOperationHistory
{
    private const string Category = "Configuração";

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ReadAsync(connection, null, key, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationRecord> ChangeAsync(SettingChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction();
        var previous = await ReadAsync(connection, transaction, change.Key, cancellationToken).ConfigureAwait(false);
        var timestamp = timeProvider.GetUtcNow();

        await using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = """
                INSERT INTO settings (key, value) VALUES ($key, $value)
                ON CONFLICT (key) DO UPDATE SET value = excluded.value
                """;
            update.Parameters.AddWithValue("$key", change.Key);
            update.Parameters.AddWithValue("$value", change.Value);
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO operations (timestamp_utc, category, description, target, previous_value, new_value)
            VALUES ($timestamp, $category, $description, $target, $previous, $new)
            RETURNING id
            """;
        insert.Parameters.AddWithValue("$timestamp", timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        insert.Parameters.AddWithValue("$category", Category);
        insert.Parameters.AddWithValue("$description", change.Description);
        insert.Parameters.AddWithValue("$target", change.Key);
        insert.Parameters.AddWithValue("$previous", (object?)previous ?? DBNull.Value);
        insert.Parameters.AddWithValue("$new", change.Value);
        var id = (long)(await insert.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new OperationRecord(id, timestamp, Category, change.Description, change.Key, previous, change.Value);
    }

    public async Task<IReadOnlyList<OperationRecord>> GetRecentAsync(int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, timestamp_utc, category, description, target, previous_value, new_value
            FROM operations ORDER BY id DESC LIMIT $limit
            """;
        command.Parameters.AddWithValue("$limit", limit);

        var records = new List<OperationRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            records.Add(new OperationRecord(
                reader.GetInt64(0),
                DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return records;
    }

    private static async Task<string?> ReadAsync(
        SqliteConnection connection, SqliteTransaction? transaction, string key, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT value FROM settings WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
    }
}
