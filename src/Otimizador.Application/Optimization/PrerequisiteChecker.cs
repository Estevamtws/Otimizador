using Otimizador.Domain.Optimization;

namespace Otimizador.Application.Optimization;

/// <summary>Pré-requisitos comuns, verificados na prévia, antes da execução e no processo elevado.</summary>
public static class PrerequisiteChecker
{
    public static PrerequisiteResult Check(IOptimizationOperation operation, OperationContext context)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);
        var descriptor = operation.Descriptor;
        if (!descriptor.Compatibility.Supports(context.WindowsBuild))
        {
            return PrerequisiteResult.NotMet($"Requer {descriptor.Compatibility}");
        }

        if (descriptor.IsOrganizationScope && context.IsOrganizationManaged)
        {
            return PrerequisiteResult.NotMet("Computador gerenciado por uma organização: fale com a equipe de TI");
        }

        return operation.CheckPrerequisites(context);
    }
}
