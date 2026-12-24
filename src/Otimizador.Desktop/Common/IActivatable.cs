namespace Otimizador.Desktop.Common;

/// <summary>Página que atualiza seus dados ao ser aberta.</summary>
public interface IActivatable
{
    Task ActivateAsync();
}
