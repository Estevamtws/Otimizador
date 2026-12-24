using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace Otimizador.Desktop.Optimization;

public partial class OptimizationView : UserControl
{
    public OptimizationView() => InitializeComponent();

    private void OnReferenceClicked(object sender, RequestNavigateEventArgs e)
    {
        // Os endereços são constantes do catálogo, todos https.
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        e.Handled = true;
    }
}
