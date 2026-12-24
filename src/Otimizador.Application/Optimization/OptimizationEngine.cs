using Microsoft.Extensions.Logging;
using Otimizador.Domain.Optimization;

namespace Otimizador.Application.Optimization;

public sealed record ExecutionResult(string OperationId, string Title, ExecutionStatus Status, string Message);

/// <summary>
/// Único caminho para alterar o sistema: prévia → autorização → backup → aplicação → validação → registro.
/// Uma falha desfaz a operação atual e interrompe as seguintes.
/// </summary>
public sealed partial class OptimizationEngine(
    IOperationCatalog catalog,
    BackupManager backup,
    RollbackManager rollback,
    IExecutionRepository repository,
    IPrivilegeManager privileges,
    IWindowsEnvironment environment,
    TimeProvider timeProvider,
    ILogger<OptimizationEngine> logger) : IDisposable
{
    /// <summary>Depois deste prazo a prévia precisa ser refeita.</summary>
    public static readonly TimeSpan PlanValidity = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _executing = new(1, 1);

    public void Dispose() => _executing.Dispose();

    /// <summary>Monta a prévia sem modificar o sistema.</summary>
    public async Task<OptimizationPlan> PlanAsync(
        string profile, IReadOnlyCollection<string> operationIds, int? targetProcessId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operationIds);
        var requested = operationIds.Select(catalog.Find).Select(operation => operation.Descriptor.Id).ToHashSet();
        var context = new OperationContext(environment.Build, environment.IsOrganizationManaged, targetProcessId);
        var items = new List<PlanItem>();
        foreach (var operation in catalog.Operations.Where(operation => requested.Contains(operation.Descriptor.Id)))
        {
            items.Add(await PlanItemAsync(operation, context, cancellationToken).ConfigureAwait(false));
        }

        return new OptimizationPlan(profile, context, items, timeProvider.GetUtcNow());
    }

    public async Task<IReadOnlyList<ExecutionResult>> ExecuteAsync(
        AuthorizedPlan authorized, IOperationOutput output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(authorized);
        ArgumentNullException.ThrowIfNull(output);
        if (!await _executing.WaitAsync(0, CancellationToken.None).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Já existe uma execução em andamento.");
        }

        try
        {
            if (authorized.IsConsumed)
            {
                throw new InvalidOperationException("Esta autorização já foi usada. Gere uma nova prévia.");
            }

            if (timeProvider.GetUtcNow() - authorized.Plan.CreatedAt > PlanValidity)
            {
                throw new InvalidOperationException("A prévia expirou. Gere uma nova antes de aplicar.");
            }

            authorized.IsConsumed = true;
            var results = new List<ExecutionResult>();
            await using var elevation = new ElevationScope(privileges);
            foreach (var item in authorized.Items)
            {
                var result = await ExecuteItemAsync(authorized.Plan, item, elevation, output, cancellationToken).ConfigureAwait(false);
                results.Add(result);
                if (result.Status != ExecutionStatus.Applied)
                {
                    break;
                }
            }

            return results;
        }
        finally
        {
            _executing.Release();
        }
    }

    private async Task<PlanItem> PlanItemAsync(
        IOptimizationOperation operation, OperationContext context, CancellationToken cancellationToken)
    {
        var prerequisites = PrerequisiteChecker.Check(operation, context);
        if (!prerequisites.IsMet)
        {
            return new PlanItem(operation, PlanItemStatus.Blocked, null, prerequisites.Reason);
        }

        try
        {
            var preview = await operation.PreviewAsync(context, cancellationToken).ConfigureAwait(false);
            return new PlanItem(
                operation, preview.IsAlreadyApplied ? PlanItemStatus.AlreadyApplied : PlanItemStatus.Ready, preview, null);
        }
#pragma warning disable CA1031 // Sem leitura do estado original não há backup possível; a operação fica bloqueada.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogPreviewFailed(logger, exception, operation.Descriptor.Id);
            return new PlanItem(operation, PlanItemStatus.Blocked, null, $"Não foi possível ler o estado atual: {exception.Message}");
        }
    }

    private async Task<ExecutionResult> ExecuteItemAsync(
        OptimizationPlan plan, PlanItem item, ElevationScope elevation, IOperationOutput output, CancellationToken cancellationToken)
    {
        var descriptor = item.Descriptor;
        if (cancellationToken.IsCancellationRequested)
        {
            return new ExecutionResult(descriptor.Id, descriptor.Title, ExecutionStatus.Cancelled, "Cancelada antes de iniciar");
        }

        // O sistema pode ter mudado entre a prévia e a autorização.
        var current = await PlanItemAsync(item.Operation, plan.Context, cancellationToken).ConfigureAwait(false);
        if (current.Status != PlanItemStatus.Ready || current.Preview!.Fingerprint != item.Preview!.Fingerprint)
        {
            return new ExecutionResult(descriptor.Id, descriptor.Title, ExecutionStatus.Failed,
                current.BlockedReason ?? "O sistema mudou depois da prévia. Gere uma nova antes de aplicar.");
        }

        output.Write(OutputKind.Information, $"Iniciando: {descriptor.Title}");
        var record = await backup.SaveAsync(plan.Profile, item, cancellationToken).ConfigureAwait(false);

        IElevatedSession? session;
        try
        {
            session = await elevation.GetForAsync(item.Operation, cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Nada foi alterado ainda; basta registrar.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            var status = exception is OperationCanceledException ? ExecutionStatus.Cancelled : ExecutionStatus.Failed;
            return await CompleteAsync(record, status, exception.Message, output).ConfigureAwait(false);
        }

        try
        {
            await (session is null
                ? item.Operation.ApplyAsync(plan.Context, record.OriginalState, output, cancellationToken)
                : session.ApplyAsync(descriptor.Id, plan.Context, record.OriginalState, output, cancellationToken)).ConfigureAwait(false);
            var validation = await item.Operation.ValidateAsync(plan.Context, record.OriginalState, CancellationToken.None).ConfigureAwait(false);
            if (!validation.IsValid)
            {
                throw new InvalidOperationException($"A validação não confirmou o resultado: {validation.Message}");
            }

            LogApplied(logger, descriptor.Id, record.Id);
            return await CompleteAsync(record, ExecutionStatus.Applied, validation.Message, output).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Qualquer falha durante a aplicação precisa acionar o rollback.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogApplyFailed(logger, exception, descriptor.Id, record.Id);
            output.Write(OutputKind.Error, exception.Message);
            var cancelled = exception is OperationCanceledException;
            var reason = cancelled ? "Cancelada pelo usuário" : exception.Message;
            if (!descriptor.IsReversible)
            {
                return await CompleteAsync(
                    record, cancelled ? ExecutionStatus.Cancelled : ExecutionStatus.Failed, reason, output).ConfigureAwait(false);
            }

            var reverted = await rollback.RollbackAsync(
                record, item.Operation, elevation, ExecutionStatus.RevertedAfterFailure, output, CancellationToken.None).ConfigureAwait(false);
            return new ExecutionResult(
                descriptor.Id, descriptor.Title,
                reverted.Outcome == RollbackOutcome.Reverted ? ExecutionStatus.RevertedAfterFailure : ExecutionStatus.RollbackFailed,
                $"{reason}. {reverted.Message}");
        }
    }

    private async Task<ExecutionResult> CompleteAsync(
        ExecutionRecord record, ExecutionStatus status, string message, IOperationOutput output)
    {
        await repository.CompleteAsync(record.Id, status, message, timeProvider.GetUtcNow(), CancellationToken.None).ConfigureAwait(false);
        output.Write(status == ExecutionStatus.Applied ? OutputKind.Information : OutputKind.Error, $"{record.Title}: {message}");
        return new ExecutionResult(record.OperationId, record.Title, status, message);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Operação {OperationId} aplicada ({ExecutionId})")]
    private static partial void LogApplied(ILogger logger, string operationId, Guid executionId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao aplicar {OperationId} ({ExecutionId})")]
    private static partial void LogApplyFailed(ILogger logger, Exception exception, string operationId, Guid executionId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falha na prévia de {OperationId}")]
    private static partial void LogPreviewFailed(ILogger logger, Exception exception, string operationId);
}
