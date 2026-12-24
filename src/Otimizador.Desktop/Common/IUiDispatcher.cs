namespace Otimizador.Desktop.Common;

/// <summary>Encaminha trabalho para a thread da interface; permite testar os view models sem WPF.</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

internal sealed class WpfDispatcher : IUiDispatcher
{
    public void Post(Action action) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(action);
}
