namespace Otimizador.Domain.Optimization;

public enum RiskLevel
{
    Low,
    Medium,
    High,
}

public enum OperationCategory
{
    Storage,
    Network,
    Power,
    Gaming,
    Interface,
    Services,
    Integrity,
    Security,
    Backup,
}

public enum RestartRequirement
{
    None,
    SignOut,
    Restart,
}

/// <summary>Faixa de compilações do Windows em que a operação é aplicável.</summary>
public sealed record WindowsCompatibility(int MinimumBuild)
{
    /// <summary>Windows 10 22H2, última versão do Windows 10.</summary>
    public static readonly WindowsCompatibility Windows10AndLater = new(19045);

    public bool Supports(int build) => build >= MinimumBuild;

    public override string ToString() =>
        MinimumBuild >= 22000 ? $"Windows 11 (build {MinimumBuild} ou superior)" : $"Windows 10 e 11 (build {MinimumBuild} ou superior)";
}

/// <summary>Ficha técnica obrigatória de uma operação.</summary>
public sealed record OperationDescriptor
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required OperationCategory Category { get; init; }

    public required string TechnicalDescription { get; init; }

    public required string Justification { get; init; }

    public required RiskLevel Risk { get; init; }

    public required string RiskDescription { get; init; }

    public required bool RequiresAdministrator { get; init; }

    public required string ExecutionMethod { get; init; }

    /// <summary>Como desfazer, ou <c>null</c> se a operação não puder ser desfeita.</summary>
    public required string? RollbackMethod { get; init; }

    /// <summary>Documentação que sustenta a operação.</summary>
    public required Uri Reference { get; init; }

    public WindowsCompatibility Compatibility { get; init; } = WindowsCompatibility.Windows10AndLater;

    public RestartRequirement Restart { get; init; } = RestartRequirement.None;

    /// <summary>
    /// Configuração de sistema que pertence à equipe de TI em computadores gerenciados.
    /// Nesses computadores a operação é bloqueada.
    /// </summary>
    public bool IsOrganizationScope { get; init; }

    /// <summary>Verdadeiro para diagnósticos, que apenas leem o sistema.</summary>
    public bool IsReadOnly { get; init; }

    public bool IsReversible => RollbackMethod is not null;

    /// <summary>Alterações sem rollback exigem uma confirmação própria.</summary>
    public bool RequiresAcknowledgement => !IsReversible && !IsReadOnly;
}
