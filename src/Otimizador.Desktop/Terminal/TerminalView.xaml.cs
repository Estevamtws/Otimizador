using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace Otimizador.Desktop.Terminal;

public partial class TerminalView : UserControl
{
    private INotifyCollectionChanged? _lines;

    public TerminalView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        CommandInput.Focus();
        _lines = (DataContext as TerminalViewModel)?.Output.Lines;
        if (_lines is not null)
        {
            _lines.CollectionChanged += OnLinesChanged;
        }

        ScrollToEnd();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_lines is not null)
        {
            _lines.CollectionChanged -= OnLinesChanged;
        }
    }

    // Adiado e agrupado pela prioridade, para rolar uma vez por lote de linhas.
    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(ScrollToEnd, System.Windows.Threading.DispatcherPriority.Background);

    private void ScrollToEnd()
    {
        if (OutputList.Items.Count > 0)
        {
            OutputList.ScrollIntoView(OutputList.Items[^1]);
        }
    }
}
