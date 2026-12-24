namespace Otimizador.Application.Optimization;

/// <summary>Seleção de operações do catálogo. Um perfil não executa nada: ele só pré-seleciona a prévia.</summary>
public sealed record OptimizationProfile(string Id, string Name, string Description, IReadOnlyList<string> OperationIds)
{
    public override string ToString() => Name;

    public bool IsCustom => OperationIds.Count == 0;
}
