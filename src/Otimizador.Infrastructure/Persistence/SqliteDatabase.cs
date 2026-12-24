using Microsoft.Data.Sqlite;

namespace Otimizador.Infrastructure.Persistence;

/// <summary>Abre conexões e mantém o esquema atualizado.</summary>
public sealed class SqliteDatabase(string path)
{
    // Cada item leva o banco da versão N para a N+1. Nunca altere um item já publicado: adicione outro.
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE settings (
            key   TEXT PRIMARY KEY,
            value TEXT NOT NULL
        ) STRICT;

        CREATE TABLE operations (
            id             INTEGER PRIMARY KEY AUTOINCREMENT,
            timestamp_utc  TEXT NOT NULL,
            category       TEXT NOT NULL,
            description    TEXT NOT NULL,
            target         TEXT NOT NULL,
            previous_value TEXT,
            new_value      TEXT
        ) STRICT;

        CREATE TRIGGER operations_no_update BEFORE UPDATE ON operations
        BEGIN SELECT RAISE(ABORT, 'O histórico de operações é imutável'); END;
        """,
        """
        CREATE TABLE executions (
            id             TEXT PRIMARY KEY,
            operation_id   TEXT NOT NULL,
            title          TEXT NOT NULL,
            profile        TEXT NOT NULL,
            started_utc    TEXT NOT NULL,
            finished_utc   TEXT,
            status         TEXT NOT NULL,
            changes        TEXT NOT NULL,
            original_state TEXT NOT NULL,
            reversible     INTEGER NOT NULL,
            message        TEXT
        ) STRICT;

        CREATE TRIGGER executions_backup_immutable
        BEFORE UPDATE OF id, operation_id, title, profile, started_utc, changes, original_state, reversible ON executions
        BEGIN SELECT RAISE(ABORT, 'O backup de uma execução é imutável'); END;

        CREATE TABLE benchmarks (
            id          TEXT PRIMARY KEY,
            started_utc TEXT NOT NULL,
            run         TEXT NOT NULL
        ) STRICT;
        """,
    ];

    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = path,
        ForeignKeys = true,
    }.ToString();

    public static int CurrentVersion => Migrations.Length;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { } directory)
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var version = await GetVersionAsync(connection, cancellationToken).ConfigureAwait(false);
        if (version > CurrentVersion)
        {
            throw new InvalidOperationException(
                $"O banco de dados (versão {version}) foi criado por uma versão mais nova do aplicativo.");
        }

        for (; version < CurrentVersion; version++)
        {
            await using var transaction = connection.BeginTransaction();
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
#pragma warning disable CA2100 // SQL composto apenas por constantes deste arquivo; PRAGMA não aceita parâmetros.
            command.CommandText = $"{Migrations[version]} PRAGMA user_version = {version + 1};";
#pragma warning restore CA2100
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    internal static async Task<int> GetVersionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return Convert.ToInt32(
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
            System.Globalization.CultureInfo.InvariantCulture);
    }
}
