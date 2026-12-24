using System.Text.Json;
using Otimizador.Domain.Optimization;

namespace Otimizador.Application.Optimization;

/// <summary>Acesso a uma única configuração. <c>null</c> significa que o valor não existe.</summary>
public interface ISettingAccessor
{
    string Target { get; }

    Task<string?> ReadAsync(CancellationToken cancellationToken);

    Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken);

    /// <summary>Protege a escrita contra estados corrompidos ou adulterados.</summary>
    bool IsValid(string? value);

    /// <summary>Indica se o valor atual já produz o efeito desejado, mesmo que esteja apenas no padrão.</summary>
    bool IsEquivalent(string? current, string desired) => current == desired;

    /// <summary>Texto para a prévia.</summary>
    string Describe(string? value);
}

/// <summary>Operação que leva uma ou mais configurações a um valor definido e sabe restaurá-las.</summary>
public sealed class SettingOperation(
    OperationDescriptor descriptor,
    IReadOnlyList<(ISettingAccessor Accessor, string Desired)> settings,
    Func<PrerequisiteResult>? prerequisites = null) : IOptimizationOperation
{
    public OperationDescriptor Descriptor { get; } = descriptor;

    public PrerequisiteResult CheckPrerequisites(OperationContext context) => prerequisites?.Invoke() ?? PrerequisiteResult.Met;

    public async Task<OperationPreview> PreviewAsync(OperationContext context, CancellationToken cancellationToken)
    {
        var state = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        var changes = new List<PlannedChange>();
        foreach (var (accessor, desired) in settings)
        {
            var current = await accessor.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (!accessor.IsValid(current))
            {
                throw new InvalidOperationException($"Valor atual inesperado em {accessor.Target}: {current}");
            }

            state[accessor.Target] = current;
            changes.Add(new PlannedChange(accessor.Target, accessor.Describe(current), accessor.Describe(desired)));
        }

        var serialized = JsonSerializer.Serialize(state);
        var applied = settings.All(setting => setting.Accessor.IsEquivalent(state[setting.Accessor.Target], setting.Desired));
        return new OperationPreview(changes, serialized, applied, serialized);
    }

    public async Task ApplyAsync(
        OperationContext context, string originalState, IOperationOutput output, CancellationToken cancellationToken)
    {
        foreach (var (accessor, desired) in settings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.Write(OutputKind.Standard, $"{accessor.Target} = {accessor.Describe(desired)}");
            await accessor.WriteAsync(desired, output, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<ValidationResult> ValidateAsync(
        OperationContext context, string originalState, CancellationToken cancellationToken)
    {
        foreach (var (accessor, desired) in settings)
        {
            var current = await accessor.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (!accessor.IsEquivalent(current, desired))
            {
                return new ValidationResult(false, $"{accessor.Target} está em \"{accessor.Describe(current)}\"");
            }
        }

        return new ValidationResult(true, "Valor confirmado por nova leitura");
    }

    public async Task RollbackAsync(string originalState, IOperationOutput output, CancellationToken cancellationToken)
    {
        if (!Descriptor.IsReversible)
        {
            throw new InvalidOperationException("Operação sem rollback.");
        }

        var state = JsonSerializer.Deserialize<Dictionary<string, string?>>(originalState)
            ?? throw new InvalidDataException("Estado original vazio.");

        // Valida tudo antes de escrever qualquer valor.
        foreach (var (accessor, _) in settings)
        {
            if (!state.TryGetValue(accessor.Target, out var original) || !accessor.IsValid(original))
            {
                throw new InvalidDataException($"Estado original inválido para {accessor.Target}.");
            }
        }

        foreach (var (accessor, _) in settings)
        {
            var original = state[accessor.Target];
            output.Write(OutputKind.Standard, $"{accessor.Target} = {accessor.Describe(original)}");
            await accessor.WriteAsync(original, output, cancellationToken).ConfigureAwait(false);
            var current = await accessor.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (current != original)
            {
                throw new InvalidOperationException($"{accessor.Target} não voltou ao valor original.");
            }
        }
    }
}
