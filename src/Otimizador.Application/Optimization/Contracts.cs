using Otimizador.Domain.Optimization;

namespace Otimizador.Application.Optimization;

public enum OutputKind
{
    Command,
    Standard,
    Error,
    Information,
}

/// <summary>Destino da saída em tempo real. Pode ser chamado de qualquer thread.</summary>
public interface IOperationOutput
{
    void Write(OutputKind kind, string text);
}

/// <summary>Operação do catálogo. A execução deve passar sempre por <see cref="OptimizationEngine"/>.</summary>
public interface IOptimizationOperation
{
    OperationDescriptor Descriptor { get; }

    /// <summary>Pré-requisitos específicos; os comuns são verificados pelo motor.</summary>
    PrerequisiteResult CheckPrerequisites(OperationContext context);

    /// <summary>Lê o estado atual e descreve as alterações, sem modificar o sistema.</summary>
    Task<OperationPreview> PreviewAsync(OperationContext context, CancellationToken cancellationToken);

    Task ApplyAsync(OperationContext context, string originalState, IOperationOutput output, CancellationToken cancellationToken);

    /// <summary>Confere, por uma nova leitura, se o resultado está em vigor.</summary>
    Task<ValidationResult> ValidateAsync(OperationContext context, string originalState, CancellationToken cancellationToken);

    /// <summary>Restaura o estado original, que deve ser validado antes do uso.</summary>
    Task RollbackAsync(string originalState, IOperationOutput output, CancellationToken cancellationToken);
}

/// <summary>Lista controlada: só existe o que foi compilado no aplicativo.</summary>
public interface IOperationCatalog
{
    /// <summary>Operações na ordem em que devem ser executadas.</summary>
    IReadOnlyList<IOptimizationOperation> Operations { get; }

    /// <exception cref="KeyNotFoundException">O identificador não pertence ao catálogo.</exception>
    IOptimizationOperation Find(string operationId);
}

public interface IWindowsEnvironment
{
    int Build { get; }

    bool IsOrganizationManaged { get; }
}

public interface IExecutionRepository
{
    Task AddAsync(ExecutionRecord record, CancellationToken cancellationToken = default);

    Task CompleteAsync(Guid id, ExecutionStatus status, string? message, DateTimeOffset finishedAt, CancellationToken cancellationToken = default);

    Task<ExecutionRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Execuções mais recentes primeiro.</summary>
    Task<IReadOnlyList<ExecutionRecord>> GetRecentAsync(int limit, CancellationToken cancellationToken = default);
}

public interface IPrivilegeManager
{
    bool IsElevated { get; }

    /// <summary>Pede elevação ao Windows e abre um processo auxiliar restrito ao catálogo.</summary>
    /// <exception cref="ElevationDeniedException">O usuário recusou a solicitação.</exception>
    Task<IElevatedSession> OpenSessionAsync(CancellationToken cancellationToken);
}

/// <summary>Canal com o processo elevado. Aceita identificadores do catálogo, nunca comandos livres.</summary>
public interface IElevatedSession : IAsyncDisposable
{
    Task ApplyAsync(string operationId, OperationContext context, string originalState, IOperationOutput output, CancellationToken cancellationToken);

    Task RollbackAsync(string operationId, string originalState, IOperationOutput output, CancellationToken cancellationToken);

    Task RunTerminalCommandAsync(string commandLine, IOperationOutput output, CancellationToken cancellationToken);

    /// <summary>Instantes de apresentação de quadros do processo, em milissegundos.</summary>
    Task<IReadOnlyList<double>> CaptureFramesAsync(int processId, TimeSpan duration, CancellationToken cancellationToken);
}

public sealed class ElevationDeniedException : Exception
{
    public ElevationDeniedException()
        : base("A permissão de administrador não foi concedida.")
    {
    }

    public ElevationDeniedException(string message)
        : base(message)
    {
    }

    public ElevationDeniedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
