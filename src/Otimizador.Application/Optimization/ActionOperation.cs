using Otimizador.Domain.Optimization;

namespace Otimizador.Application.Optimization;

/// <summary>Ação sem estado a restaurar, como um diagnóstico ou a limpeza de um cache.</summary>
public sealed class ActionOperation : IOptimizationOperation
{
    private readonly Func<IReadOnlyList<PlannedChange>> _preview;
    private readonly Func<IOperationOutput, CancellationToken, Task> _run;
    private readonly Func<PrerequisiteResult>? _prerequisites;

    /// <param name="run">Deve lançar exceção se a ação não for concluída.</param>
    public ActionOperation(
        OperationDescriptor descriptor,
        Func<IReadOnlyList<PlannedChange>> preview,
        Func<IOperationOutput, CancellationToken, Task> run,
        Func<PrerequisiteResult>? prerequisites = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (descriptor.IsReversible)
        {
            throw new ArgumentException("Ações não têm rollback; use outro tipo de operação.", nameof(descriptor));
        }

        Descriptor = descriptor;
        _preview = preview;
        _run = run;
        _prerequisites = prerequisites;
    }

    public OperationDescriptor Descriptor { get; }

    public PrerequisiteResult CheckPrerequisites(OperationContext context) => _prerequisites?.Invoke() ?? PrerequisiteResult.Met;

    public Task<OperationPreview> PreviewAsync(OperationContext context, CancellationToken cancellationToken) =>
        Task.FromResult(new OperationPreview(_preview(), string.Empty, false, string.Empty));

    public Task ApplyAsync(
        OperationContext context, string originalState, IOperationOutput output, CancellationToken cancellationToken) =>
        _run(output, cancellationToken);

    public Task<ValidationResult> ValidateAsync(
        OperationContext context, string originalState, CancellationToken cancellationToken) =>
        Task.FromResult(new ValidationResult(true, "Concluída sem erro informado pelo Windows"));

    public Task RollbackAsync(string originalState, IOperationOutput output, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Operação sem rollback.");
}
