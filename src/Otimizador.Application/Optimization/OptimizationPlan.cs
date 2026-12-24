using Otimizador.Domain.Optimization;

namespace Otimizador.Application.Optimization;

public enum PlanItemStatus
{
    Ready,
    AlreadyApplied,
    Blocked,
}

public sealed record PlanItem(
    IOptimizationOperation Operation, PlanItemStatus Status, OperationPreview? Preview, string? BlockedReason)
{
    public OperationDescriptor Descriptor => Operation.Descriptor;
}

/// <summary>Prévia de um conjunto de operações. Não pode ser executada sem <see cref="Authorize"/>.</summary>
public sealed class OptimizationPlan
{
    internal OptimizationPlan(string profile, OperationContext context, IReadOnlyList<PlanItem> items, DateTimeOffset createdAt)
    {
        Profile = profile;
        Context = context;
        Items = items;
        CreatedAt = createdAt;
    }

    public string Profile { get; }

    public OperationContext Context { get; }

    public IReadOnlyList<PlanItem> Items { get; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>Registra a decisão do usuário.</summary>
    /// <param name="approvedIds">Operações aprovadas depois da prévia.</param>
    /// <param name="acknowledgedIds">Operações irreversíveis cujo risco foi confirmado individualmente.</param>
    public AuthorizedPlan Authorize(IReadOnlyCollection<string> approvedIds, IReadOnlyCollection<string> acknowledgedIds)
    {
        ArgumentNullException.ThrowIfNull(approvedIds);
        ArgumentNullException.ThrowIfNull(acknowledgedIds);
        var approved = Items.Where(item => approvedIds.Contains(item.Descriptor.Id)).ToList();
        if (approved.Count == 0 || approved.Count != approvedIds.Distinct().Count())
        {
            throw new InvalidOperationException("A autorização deve citar somente operações presentes na prévia.");
        }

        if (approved.FirstOrDefault(item => item.Status != PlanItemStatus.Ready) is { } notReady)
        {
            throw new InvalidOperationException($"A operação \"{notReady.Descriptor.Title}\" não está pronta para execução.");
        }

        if (approved.FirstOrDefault(item =>
            item.Descriptor.RequiresAcknowledgement && !acknowledgedIds.Contains(item.Descriptor.Id)) is { } unconfirmed)
        {
            throw new InvalidOperationException($"\"{unconfirmed.Descriptor.Title}\" não pode ser desfeita e exige confirmação própria.");
        }

        return new AuthorizedPlan(this, approved);
    }
}

/// <summary>Plano aprovado pelo usuário; só pode ser obtido por <see cref="OptimizationPlan.Authorize"/>.</summary>
public sealed class AuthorizedPlan
{
    internal AuthorizedPlan(OptimizationPlan plan, IReadOnlyList<PlanItem> items)
    {
        Plan = plan;
        Items = items;
    }

    public OptimizationPlan Plan { get; }

    public IReadOnlyList<PlanItem> Items { get; }

    internal bool IsConsumed { get; set; }
}
