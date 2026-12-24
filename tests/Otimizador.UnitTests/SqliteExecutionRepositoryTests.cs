using Microsoft.Data.Sqlite;
using Otimizador.Domain.Benchmarking;
using Otimizador.Domain.Optimization;
using Otimizador.Infrastructure.Persistence;

namespace Otimizador.UnitTests;

public sealed class SqliteExecutionRepositoryTests : IAsyncLifetime
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("otimizador-testes-");
    private readonly SqliteDatabase _database;
    private readonly SqliteExecutionRepository _executions;

    public SqliteExecutionRepositoryTests()
    {
        _database = new SqliteDatabase(Path.Combine(_directory.FullName, "teste.db"));
        _executions = new SqliteExecutionRepository(_database);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _database.InitializeAsync(Token);

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        _directory.Delete(recursive: true);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Execucao_e_gravada_concluida_e_lida()
    {
        var record = Record();
        await _executions.AddAsync(record, Token);
        await _executions.CompleteAsync(record.Id, ExecutionStatus.Applied, "ok", TestData.Now.AddSeconds(1), Token);

        var stored = await _executions.GetAsync(record.Id, Token);

        Assert.Equal(record.OriginalState, stored!.OriginalState);
        Assert.Equal(record.Changes, stored.Changes);
        Assert.Equal((ExecutionStatus.Applied, "ok"), (stored.Status, stored.Message));
        Assert.True(stored.CanRollback);
        Assert.Single(await _executions.GetRecentAsync(10, Token));
        Assert.Null(await _executions.GetAsync(Guid.NewGuid(), Token));
    }

    [Fact]
    public async Task Valor_original_salvo_nao_pode_ser_alterado()
    {
        await _executions.AddAsync(Record(), Token);
        await using var connection = await _database.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE executions SET original_state = 'x'";

        await Assert.ThrowsAsync<SqliteException>(() => command.ExecuteNonQueryAsync(Token));
    }

    [Fact]
    public async Task Benchmark_volta_igual_do_banco()
    {
        var repository = new SqliteBenchmarkRepository(_database);
        var run = new BenchmarkRun(Guid.NewGuid(), TestData.Now, TimeSpan.FromSeconds(30), null,
            [MetricResult.From("cpu", "CPU", "%", MetricDirection.Neutral, [1, 2, 3], "x")]);
        await repository.AddAsync(run, Token);

        var stored = (await repository.GetRecentAsync(5, Token)).Single();

        Assert.Equal((run.Id, run.StartedAt, run.Duration), (stored.Id, stored.StartedAt, stored.Duration));
        Assert.Equal(run.Metrics, stored.Metrics);
    }

    private static ExecutionRecord Record() => new(
        Guid.NewGuid(), "a", "A", "teste", TestData.Now, null, ExecutionStatus.Started,
        [new PlannedChange("valor", "0", "1")], """{"valor":"0"}""", true, null);
}
