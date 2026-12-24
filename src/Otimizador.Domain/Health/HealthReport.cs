namespace Otimizador.Domain.Health;

public enum HealthStatus
{
    /// <summary>Não houve leitura suficiente para avaliar.</summary>
    Unknown,
    Healthy,
    Warning,
    Critical,
}

public sealed record HealthFinding(HealthStatus Status, string Message);

/// <param name="Status">Pior situação encontrada entre os itens avaliados.</param>
/// <param name="Findings">Somente os itens que pedem atenção, do mais grave para o menos grave.</param>
/// <param name="NotEvaluated">Itens sem leitura, que portanto não entraram na avaliação.</param>
public sealed record HealthReport(
    HealthStatus Status,
    IReadOnlyList<HealthFinding> Findings,
    IReadOnlyList<string> NotEvaluated);
