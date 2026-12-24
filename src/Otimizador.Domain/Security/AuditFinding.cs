namespace Otimizador.Domain.Security;

public enum AuditSeverity
{
    Low,
    Medium,
    High,
    Critical,
}

public enum AuditStatus
{
    Passed,
    NeedsAttention,
    Unknown,
}

/// <param name="Severity">Gravidade caso a verificação não passe.</param>
/// <param name="Evidence">Valor lido do sistema ou motivo de não haver leitura.</param>
/// <param name="OperationId">Operação do catálogo que corrige o item, quando existir.</param>
public sealed record AuditFinding(
    string Title,
    AuditStatus Status,
    AuditSeverity Severity,
    string Evidence,
    string Recommendation,
    string? OperationId = null);
