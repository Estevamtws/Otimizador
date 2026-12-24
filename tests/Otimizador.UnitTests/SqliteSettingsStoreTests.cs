using Microsoft.Data.Sqlite;
using Otimizador.Application.Settings;
using Otimizador.Infrastructure.Persistence;

namespace Otimizador.UnitTests;

/// <summary>Usa um arquivo SQLite real em uma pasta temporária exclusiva do teste.</summary>
public sealed class SqliteSettingsStoreTests : IAsyncLifetime
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("otimizador-testes-");
    private readonly SqliteDatabase _database;
    private readonly SqliteSettingsStore _store;

    public SqliteSettingsStoreTests()
    {
        _database = new SqliteDatabase(Path.Combine(_directory.FullName, "teste.db"));
        _store = new SqliteSettingsStore(_database, TimeProvider.System);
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
    public async Task Inicializacao_pode_ser_repetida()
    {
        await _store.ChangeAsync(new SettingChange("a", "1", "teste"), Token);

        await _database.InitializeAsync(Token);

        Assert.Equal("1", await _store.GetAsync("a", Token));
    }

    [Fact]
    public async Task Alteracao_registra_valor_anterior_e_novo()
    {
        await _store.ChangeAsync(new SettingChange("a", "1", "primeira"), Token);
        await _store.ChangeAsync(new SettingChange("a", "2", "segunda"), Token);

        var history = await _store.GetRecentAsync(10, Token);

        Assert.Equal("2", await _store.GetAsync("a", Token));
        Assert.Equal(["segunda", "primeira"], history.Select(record => record.Description));
        Assert.Equal(("1", "2"), (history[0].PreviousValue, history[0].NewValue));
        Assert.Null(history[1].PreviousValue);
        Assert.Equal(TimeSpan.Zero, history[0].Timestamp.Offset);
    }

    [Fact]
    public async Task Falha_no_historico_desfaz_a_alteracao()
    {
        await ExecuteAsync("CREATE TRIGGER falha BEFORE INSERT ON operations BEGIN SELECT RAISE(ABORT, 'falha'); END");

        await Assert.ThrowsAsync<SqliteException>(() => _store.ChangeAsync(new SettingChange("a", "1", "teste"), Token));

        Assert.Null(await _store.GetAsync("a", Token));
    }

    [Fact]
    public async Task Historico_nao_pode_ser_editado()
    {
        await _store.ChangeAsync(new SettingChange("a", "1", "teste"), Token);

        await Assert.ThrowsAsync<SqliteException>(() => ExecuteAsync("UPDATE operations SET new_value = '9'"));
    }

    [Fact]
    public async Task Banco_de_versao_mais_nova_e_recusado()
    {
        await ExecuteAsync("PRAGMA user_version = 999");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _database.InitializeAsync(Token));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = await _database.OpenAsync(Token);
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // SQL constante definido nos próprios testes.
        command.CommandText = sql;
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync(Token);
    }
}
