using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Otimizador.Domain.Optimization;

namespace Otimizador.Application.Optimization;

/// <summary>Garante que o estado original esteja salvo antes de qualquer alteração.</summary>
public sealed class BackupManager(IExecutionRepository repository, TimeProvider timeProvider)
{
    private const int ExportLimit = 10_000;

    private static readonly JsonSerializerOptions ExportOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public async Task<ExecutionRecord> SaveAsync(string profile, PlanItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        var preview = item.Preview ?? throw new InvalidOperationException("Não há prévia para salvar.");
        var record = new ExecutionRecord(
            Guid.NewGuid(), item.Descriptor.Id, item.Descriptor.Title, profile, timeProvider.GetUtcNow(), null,
            ExecutionStatus.Started, preview.Changes, preview.OriginalState, item.Descriptor.IsReversible, null);
        await repository.AddAsync(record, cancellationToken).ConfigureAwait(false);
        return record;
    }

    /// <summary>Exporta os registros, com os valores originais, para um arquivo JSON legível.</summary>
    public async Task ExportAsync(Stream destination, CancellationToken cancellationToken = default)
    {
        var records = await repository.GetRecentAsync(ExportLimit, cancellationToken).ConfigureAwait(false);
        await JsonSerializer.SerializeAsync(destination, records, ExportOptions, cancellationToken).ConfigureAwait(false);
    }
}
