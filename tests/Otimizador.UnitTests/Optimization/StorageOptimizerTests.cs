using NSubstitute;
using Otimizador.Application.Terminal;
using Otimizador.Infrastructure.Optimization;

namespace Otimizador.UnitTests.Optimization;

/// <summary>Usa apenas pastas criadas pelo próprio teste.</summary>
public sealed class StorageOptimizerTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("otimizador-testes-");
    private readonly RecordingOutput _output = new();
    private readonly string _temp;
    private readonly string _quarantine;
    private readonly StorageOptimizer _storage;

    public StorageOptimizerTests()
    {
        _temp = _root.CreateSubdirectory("temp").FullName;
        _quarantine = Path.Combine(_root.FullName, "quarentena");
        _storage = new StorageOptimizer(new StorageLocations(_temp, _quarantine), Substitute.For<ICommandExecutor>());
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DateTime Cutoff => DateTime.UtcNow - StorageOptimizer.MinimumAge;

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public async Task Move_so_os_antigos_e_restaura_no_mesmo_lugar()
    {
        var old = CreateFile(@"sub\antigo.txt", 30);
        var recent = CreateFile("recente.txt", 1);
        var id = Guid.NewGuid();

        await _storage.QuarantineAsync(id, Cutoff, _output, Token);

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
        Assert.Equal(1, _storage.MeasureQuarantine().Count);

        await _storage.RestoreAsync(id, _output, Token);

        Assert.Equal("conteúdo", await File.ReadAllTextAsync(old, Token));
        Assert.False(_storage.QuarantineExists(id));
    }

    [Fact]
    public async Task Arquivo_em_uso_permanece()
    {
        var path = CreateFile("aberto.txt", 30);
        await using var handle = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

        await _storage.QuarantineAsync(Guid.NewGuid(), Cutoff, _output, Token);

        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task Restauracao_nao_sobrescreve_arquivo_novo()
    {
        var path = CreateFile("a.txt", 30);
        var id = Guid.NewGuid();
        await _storage.QuarantineAsync(id, Cutoff, _output, Token);
        await File.WriteAllTextAsync(path, "novo", Token);

        await _storage.RestoreAsync(id, _output, Token);

        Assert.Equal("novo", await File.ReadAllTextAsync(path, Token));
        Assert.True(_storage.QuarantineExists(id));
    }

    [Fact]
    public async Task Manifesto_adulterado_nao_grava_fora_da_pasta_temporaria()
    {
        CreateFile("a.txt", 30);
        var id = Guid.NewGuid();
        await _storage.QuarantineAsync(id, Cutoff, _output, Token);
        var outside = Path.Combine(_root.FullName, "fora.txt");
        var manifest = Path.Combine(_quarantine, id.ToString("D"), "manifest.jsonl");
        await File.WriteAllTextAsync(
            manifest, System.Text.Json.JsonSerializer.Serialize(new { StoredName = "0.bin", OriginalPath = Path.Combine(_temp, "..", "fora.txt") }), Token);

        await _storage.RestoreAsync(id, _output, Token);

        Assert.False(File.Exists(outside));
    }

    [Fact]
    public async Task Esvaziar_apaga_so_quarentenas_do_aplicativo()
    {
        CreateFile("a.txt", 30);
        await _storage.QuarantineAsync(Guid.NewGuid(), Cutoff, _output, Token);
        var foreign = Directory.CreateDirectory(Path.Combine(_quarantine, "outra-pasta"));

        _storage.EmptyQuarantine(_output, Token);

        Assert.Equal(0, _storage.MeasureQuarantine().Count);
        Assert.True(Directory.Exists(foreign.FullName));
    }

    private string CreateFile(string relativePath, int ageInDays)
    {
        var path = Path.Combine(_temp, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "conteúdo");
        var time = DateTime.UtcNow.AddDays(-ageInDays);
        File.SetCreationTimeUtc(path, time);
        File.SetLastWriteTimeUtc(path, time);
        return path;
    }
}
