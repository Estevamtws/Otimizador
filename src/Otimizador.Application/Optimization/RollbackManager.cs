using Microsoft.Extensions.Logging;
using Otimizador.Domain.Optimization;

namespace Otimizador.Application.Optimization;

public enum RollbackOutcome
{
    Reverted,

    /// <summary>O valor foi alterado por outro programa depois da execução; nada foi modificado.</summary>
    ChangedExternally,
    Failed,
}

public sealed record RollbackResult(RollbackOutcome Outcome, string Message);

public sealed partial class RollbackManager(
    IOperationCatalog catalog,
    IExecutionRepository repository,
    IPrivilegeManager privileges,
    IWindowsEnvironment environment,
    TimeProvider timeProvider,
    ILogger<RollbackManager> logger)
{
    /// <summary>Desfaz uma execução registrada.</summary>
    /// <param name="overwriteExternalChanges">Restaura mesmo que o valor tenha mudado depois da execução.</param>
    public async Task<RollbackResult> RollbackAsync(
        Guid executionId, bool overwriteExternalChanges, IOperationOutput output, CancellationToken cancellationToken)
    {
        var record = await repository.GetAsync(executionId, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("Execução não encontrada.");
        if (!record.CanRollback)
        {
            return new RollbackResult(RollbackOutcome.Failed, "Esta execução não pode ser desfeita.");
        }

        var operation = catalog.Find(record.OperationId);
        var context = new OperationContext(environment.Build, environment.IsOrganizationManaged);

        // Uma execução interrompida pode ter parado antes de alterar; nesse caso não há o que comparar.
        if (!overwriteExternalChanges && record.Status == ExecutionStatus.Applied)
        {
            var validation = await operation.ValidateAsync(context, record.OriginalState, cancellationToken).ConfigureAwait(false);
            if (!validation.IsValid)
            {
                return new RollbackResult(RollbackOutcome.ChangedExternally, validation.Message);
            }
        }

        await using var elevation = new ElevationScope(privileges);
        return await RollbackAsync(record, operation, elevation, ExecutionStatus.Reverted, output, cancellationToken).ConfigureAwait(false);
    }

    internal async Task<RollbackResult> RollbackAsync(
        ExecutionRecord record,
        IOptimizationOperation operation,
        ElevationScope elevation,
        ExecutionStatus successStatus,
        IOperationOutput output,
        CancellationToken cancellationToken)
    {
        output.Write(OutputKind.Information, $"Restaurando estado original: {record.Title}");
        try
        {
            var session = await elevation.GetForAsync(operation, cancellationToken).ConfigureAwait(false);
            await (session is null
                ? operation.RollbackAsync(record.OriginalState, output, cancellationToken)
                : session.RollbackAsync(record.OperationId, record.OriginalState, output, cancellationToken)).ConfigureAwait(false);
            const string message = "Estado original restaurado";
            await CompleteAsync(record.Id, successStatus, message).ConfigureAwait(false);
            output.Write(OutputKind.Information, message);
            return new RollbackResult(RollbackOutcome.Reverted, message);
        }
#pragma warning disable CA1031 // O resultado do rollback precisa ser registrado seja qual for a falha.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogRollbackFailed(logger, exception, record.OperationId, record.Id);
            var message = $"Falha ao restaurar: {exception.Message}";
            output.Write(OutputKind.Error, message);

            // Uma recusa de elevação não muda nada: a execução continua aplicada e pode ser desfeita depois.
            if (exception is not ElevationDeniedException)
            {
                await CompleteAsync(record.Id, ExecutionStatus.RollbackFailed, message).ConfigureAwait(false);
            }

            return new RollbackResult(RollbackOutcome.Failed, message);
        }
    }

    // O registro final não deve ser perdido por cancelamento.
    private Task CompleteAsync(Guid id, ExecutionStatus status, string message) =>
        repository.CompleteAsync(id, status, message, timeProvider.GetUtcNow(), CancellationToken.None);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha no rollback de {OperationId} ({ExecutionId})")]
    private static partial void LogRollbackFailed(ILogger logger, Exception exception, string operationId, Guid executionId);
}
