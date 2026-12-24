namespace Otimizador.Domain.Optimization;

/// <param name="WindowsBuild">Número da compilação do Windows.</param>
/// <param name="IsOrganizationManaged">Computador em domínio, Entra ID ou MDM.</param>
/// <param name="TargetProcessId">Processo escolhido pelo usuário para operações por processo.</param>
public sealed record OperationContext(int WindowsBuild, bool IsOrganizationManaged, int? TargetProcessId = null);

public sealed record PrerequisiteResult(bool IsMet, string? Reason)
{
    public static readonly PrerequisiteResult Met = new(true, null);

    public static PrerequisiteResult NotMet(string reason) => new(false, reason);
}

public sealed record PlannedChange(string Target, string Current, string Proposed);

/// <param name="Changes">Alterações apresentadas ao usuário.</param>
/// <param name="OriginalState">Estado necessário para o rollback, em formato próprio da operação.</param>
/// <param name="IsAlreadyApplied">O sistema já está no estado desejado.</param>
/// <param name="Fingerprint">Muda quando o sistema muda; garante que a prévia autorizada ainda vale.</param>
public sealed record OperationPreview(
    IReadOnlyList<PlannedChange> Changes,
    string OriginalState,
    bool IsAlreadyApplied,
    string Fingerprint);

public sealed record ValidationResult(bool IsValid, string Message);

public enum ExecutionStatus
{
    /// <summary>Iniciada e sem conclusão registrada; se o aplicativo foi fechado, foi interrompida.</summary>
    Started,
    Applied,
    Failed,
    Cancelled,
    Reverted,
    RevertedAfterFailure,
    RollbackFailed,
}

/// <summary>Registro de uma execução. O estado original é gravado antes de qualquer alteração.</summary>
public sealed record ExecutionRecord(
    Guid Id,
    string OperationId,
    string Title,
    string Profile,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    ExecutionStatus Status,
    IReadOnlyList<PlannedChange> Changes,
    string OriginalState,
    bool IsReversible,
    string? Message)
{
    public bool CanRollback =>
        IsReversible && Status is ExecutionStatus.Started or ExecutionStatus.Applied or ExecutionStatus.RollbackFailed;
}
