using System.Globalization;
using System.Text.Json;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;
using Otimizador.Domain.Optimization;

namespace Otimizador.Infrastructure.Optimization;

internal sealed record StorageLocations(string TemporaryDirectory, string QuarantineDirectory);

/// <summary>
/// Quarentena de arquivos temporários antigos e TRIM. Arquivos são movidos, não apagados; o espaço só é
/// liberado quando o usuário esvazia a quarentena.
/// </summary>
internal sealed class StorageOptimizer(StorageLocations locations, ICommandExecutor commands)
{
    public static readonly TimeSpan MinimumAge = TimeSpan.FromDays(7);

    private const string ManifestName = "manifest.jsonl";

    // Não segue links simbólicos nem junções: eles podem apontar para fora da pasta temporária.
    private static readonly EnumerationOptions Enumeration = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
    };

    public (int Count, long Bytes) MeasureOldFiles(DateTime cutoffUtc)
    {
        var files = GetOldFiles(cutoffUtc).ToList();
        return (files.Count, files.Sum(file => file.Length));
    }

    public (int Count, long Bytes) MeasureQuarantine()
    {
        var directory = new DirectoryInfo(locations.QuarantineDirectory);
        if (!directory.Exists)
        {
            return (0, 0);
        }

        var files = directory.EnumerateFiles("*.bin", Enumeration).ToList();
        return (files.Count, files.Sum(file => file.Length));
    }

    /// <summary>Move os arquivos. Cada um é anotado no manifesto antes de ser movido.</summary>
    public async Task<int> QuarantineAsync(
        Guid id, DateTime cutoffUtc, IOperationOutput output, CancellationToken cancellationToken)
    {
        var folder = GetFolder(id);
        Directory.CreateDirectory(folder);
        var moved = 0;
        var skipped = 0;
        var index = 0;
        await using var manifest = new StreamWriter(Path.Combine(folder, ManifestName), append: false) { AutoFlush = true };
        foreach (var file in GetOldFiles(cutoffUtc).ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = new ManifestEntry($"{index++}.bin", file.FullName);
            await manifest.WriteLineAsync(JsonSerializer.Serialize(entry)).ConfigureAwait(false);
            try
            {
                file.MoveTo(Path.Combine(folder, entry.StoredName));
                moved++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Em uso ou sem permissão: fica onde está.
                skipped++;
            }
        }

        output.Write(OutputKind.Standard, $"{moved} arquivo(s) movido(s) para a quarentena, {skipped} em uso ou sem acesso mantido(s)");
        return moved;
    }

    public bool QuarantineExists(Guid id) => File.Exists(Path.Combine(GetFolder(id), ManifestName));

    /// <summary>Devolve os arquivos ao local de origem, sem sobrescrever os que já existirem.</summary>
    public async Task RestoreAsync(Guid id, IOperationOutput output, CancellationToken cancellationToken)
    {
        var folder = GetFolder(id);
        if (!QuarantineExists(id))
        {
            throw new InvalidOperationException("A quarentena desta execução já foi esvaziada.");
        }

        var restored = 0;
        var kept = 0;
        foreach (var line in await File.ReadAllLinesAsync(Path.Combine(folder, ManifestName), cancellationToken).ConfigureAwait(false))
        {
            var entry = JsonSerializer.Deserialize<ManifestEntry>(line) ?? throw new InvalidDataException("Manifesto inválido.");
            var stored = Path.Combine(folder, Path.GetFileName(entry.StoredName));
            if (!File.Exists(stored))
            {
                continue;
            }

            var original = Path.GetFullPath(entry.OriginalPath);
            if (!IsInside(original, locations.TemporaryDirectory) || File.Exists(original))
            {
                kept++;
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(original)!);
            File.Move(stored, original);
            restored++;
        }

        output.Write(OutputKind.Standard, $"{restored} arquivo(s) restaurado(s)");
        if (kept > 0)
        {
            output.Write(OutputKind.Error, $"{kept} arquivo(s) mantido(s) na quarentena: já existe outro no local de origem");
        }
        else
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Apaga definitivamente as quarentenas criadas pelo aplicativo.</summary>
    public void EmptyQuarantine(IOperationOutput output, CancellationToken cancellationToken)
    {
        var root = new DirectoryInfo(locations.QuarantineDirectory);
        foreach (var folder in root.Exists ? root.GetDirectories() : [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Guid.TryParse(folder.Name, out _) && File.Exists(Path.Combine(folder.FullName, ManifestName)))
            {
                folder.Delete(recursive: true);
                output.Write(OutputKind.Standard, $"Quarentena {folder.Name} apagada");
            }
        }
    }

    /// <summary>Envia TRIM ao volume do sistema.</summary>
    public async Task RetrimAsync(IOperationOutput output, CancellationToken cancellationToken)
    {
        var request = new CommandRequest("defrag", [GetSystemDrive(), "/L", "/U", "/V"]) { Timeout = TimeSpan.FromMinutes(30) };
        var exitCode = await commands.RunAsync(request, output, cancellationToken).ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"defrag terminou com código {exitCode}.");
        }
    }

    public static string GetSystemDrive() => Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');

    private IEnumerable<FileInfo> GetOldFiles(DateTime cutoffUtc)
    {
        var directory = new DirectoryInfo(locations.TemporaryDirectory);
        return directory.Exists
            ? directory.EnumerateFiles("*", Enumeration)
                .Where(file => file.LastWriteTimeUtc < cutoffUtc && file.CreationTimeUtc < cutoffUtc)
                .Where(file => !IsInside(file.FullName, locations.QuarantineDirectory))
            : [];
    }

    private string GetFolder(Guid id) => Path.Combine(locations.QuarantineDirectory, id.ToString("D", CultureInfo.InvariantCulture));

    private static bool IsInside(string path, string directory) => path.StartsWith(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private sealed record ManifestEntry(string StoredName, string OriginalPath);
}

/// <summary>Limpeza reversível: a prévia define a data de corte e o identificador da quarentena.</summary>
internal sealed class TemporaryFilesOperation(
    OperationDescriptor descriptor, StorageOptimizer storage, TimeProvider timeProvider) : IOptimizationOperation
{
    public OperationDescriptor Descriptor { get; } = descriptor;

    public PrerequisiteResult CheckPrerequisites(OperationContext context) => PrerequisiteResult.Met;

    public Task<OperationPreview> PreviewAsync(OperationContext context, CancellationToken cancellationToken) => Task.Run(() =>
    {
        var state = new State(Guid.NewGuid(), (timeProvider.GetUtcNow() - StorageOptimizer.MinimumAge).UtcDateTime);
        var (count, bytes) = storage.MeasureOldFiles(state.CutoffUtc);
        var change = new PlannedChange(
            "Arquivos temporários com mais de 7 dias",
            string.Create(CultureInfo.CurrentCulture, $"{count} arquivo(s), {bytes / 1048576d:0.0} MB"),
            "Movidos para a quarentena; o espaço só é liberado ao esvaziá-la");

        // A quantidade pode variar até a execução; o que o usuário autoriza é a regra e a data de corte.
        return new OperationPreview([change], JsonSerializer.Serialize(state), count == 0, string.Empty);
    }, cancellationToken);

    public Task ApplyAsync(
        OperationContext context, string originalState, IOperationOutput output, CancellationToken cancellationToken)
    {
        var state = Parse(originalState);
        return storage.QuarantineAsync(state.Id, state.CutoffUtc, output, cancellationToken);
    }

    public Task<ValidationResult> ValidateAsync(
        OperationContext context, string originalState, CancellationToken cancellationToken) =>
        Task.FromResult(storage.QuarantineExists(Parse(originalState).Id)
            ? new ValidationResult(true, "Quarentena criada com manifesto")
            : new ValidationResult(false, "A quarentena desta execução já foi esvaziada"));

    public Task RollbackAsync(string originalState, IOperationOutput output, CancellationToken cancellationToken) =>
        storage.RestoreAsync(Parse(originalState).Id, output, cancellationToken);

    private static State Parse(string originalState) =>
        JsonSerializer.Deserialize<State>(originalState) ?? throw new InvalidDataException("Estado original vazio.");

    private sealed record State(Guid Id, DateTime CutoffUtc);
}
