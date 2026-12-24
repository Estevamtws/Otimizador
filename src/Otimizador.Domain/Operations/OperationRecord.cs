namespace Otimizador.Domain.Operations;

/// <summary>
/// Registro imutável de uma alteração feita pelo aplicativo. O valor anterior é guardado
/// para permitir a reversão.
/// </summary>
public sealed record OperationRecord(
    long Id,
    DateTimeOffset Timestamp,
    string Category,
    string Description,
    string Target,
    string? PreviousValue,
    string? NewValue);
