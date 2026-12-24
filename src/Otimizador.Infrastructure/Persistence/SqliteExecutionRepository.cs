using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Otimizador.Application.Benchmarking;
using Otimizador.Application.Optimization;
using Otimizador.Domain.Benchmarking;
using Otimizador.Domain.Optimization;

namespace Otimizador.Infrastructure.Persistence;

public sealed class SqliteExecutionRepository(SqliteDatabase database) : IExecutionRepository
{
    private const string Columns =
        "id, operation_id, title, profile, started_utc, finished_utc, status, changes, original_state, reversible, message";

    public async Task AddAsync(ExecutionRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO executions
                (id, operation_id, title, profile, started_utc, finished_utc, status, changes, original_state, reversible, message)
            VALUES ($id, $operation, $title, $profile, $started, $finished, $status, $changes, $state, $reversible, $message)
            """;
        command.Parameters.AddWithValue("$id", record.Id.ToString());
        command.Parameters.AddWithValue("$operation", record.OperationId);
        command.Parameters.AddWithValue("$title", record.Title);
        command.Parameters.AddWithValue("$profile", record.Profile);
        command.Parameters.AddWithValue("$started", Format(record.StartedAt));
        command.Parameters.AddWithValue("$finished", record.FinishedAt is { } finished ? Format(finished) : DBNull.Value);
        command.Parameters.AddWithValue("$status", record.Status.ToString());
        command.Parameters.AddWithValue("$changes", JsonSerializer.Serialize(record.Changes));
        command.Parameters.AddWithValue("$state", record.OriginalState);
        command.Parameters.AddWithValue("$reversible", record.IsReversible ? 1 : 0);
        command.Parameters.AddWithValue("$message", (object?)record.Message ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task CompleteAsync(
        Guid id, ExecutionStatus status, string? message, DateTimeOffset finishedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE executions SET status = $status, message = $message, finished_utc = $finished WHERE id = $id";
        command.Parameters.AddWithValue("$status", status.ToString());
        command.Parameters.AddWithValue("$message", (object?)message ?? DBNull.Value);
        command.Parameters.AddWithValue("$finished", Format(finishedAt));
        command.Parameters.AddWithValue("$id", id.ToString());
        if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
        {
            throw new KeyNotFoundException("Execução não encontrada.");
        }
    }

    public async Task<ExecutionRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM executions WHERE id = $id";
        command.Parameters.AddWithValue("$id", id.ToString());
        return (await ReadAsync(command, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
    }

    public async Task<IReadOnlyList<ExecutionRecord>> GetRecentAsync(int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM executions ORDER BY rowid DESC LIMIT $limit";
        command.Parameters.AddWithValue("$limit", limit);
        return await ReadAsync(command, cancellationToken).ConfigureAwait(false);
    }

    internal static string Format(DateTimeOffset value) => value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    internal static DateTimeOffset Parse(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static async Task<List<ExecutionRecord>> ReadAsync(SqliteCommand command, CancellationToken cancellationToken)
    {
        var records = new List<ExecutionRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            records.Add(new ExecutionRecord(
                Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                Parse(reader.GetString(4)), reader.IsDBNull(5) ? null : Parse(reader.GetString(5)),
                Enum.Parse<ExecutionStatus>(reader.GetString(6)),
                JsonSerializer.Deserialize<List<PlannedChange>>(reader.GetString(7)) ?? [],
                reader.GetString(8), reader.GetInt64(9) != 0, reader.IsDBNull(10) ? null : reader.GetString(10)));
        }

        return records;
    }
}

public sealed class SqliteBenchmarkRepository(SqliteDatabase database) : IBenchmarkRepository
{
    public async Task AddAsync(BenchmarkRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO benchmarks (id, started_utc, run) VALUES ($id, $started, $run)";
        command.Parameters.AddWithValue("$id", run.Id.ToString());
        command.Parameters.AddWithValue("$started", SqliteExecutionRepository.Format(run.StartedAt));
        command.Parameters.AddWithValue("$run", JsonSerializer.Serialize(run));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BenchmarkRun>> GetRecentAsync(int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT run FROM benchmarks ORDER BY rowid DESC LIMIT $limit";
        command.Parameters.AddWithValue("$limit", limit);
        var runs = new List<BenchmarkRun>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            runs.Add(JsonSerializer.Deserialize<BenchmarkRun>(reader.GetString(0))!);
        }

        return runs;
    }
}
