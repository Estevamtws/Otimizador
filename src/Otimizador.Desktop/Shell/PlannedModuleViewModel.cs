namespace Otimizador.Desktop.Shell;

/// <summary>Página de um módulo ainda não implementado. Informa o escopo, sem simular dados.</summary>
public sealed record PlannedModuleViewModel(string Title, string Phase, IReadOnlyList<string> Scope);
