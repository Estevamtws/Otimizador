using System.Windows;
using System.Windows.Controls;

namespace Otimizador.Desktop.Dashboard;

public partial class DashboardView : UserControl
{
    private const double StackedWidth = 860;

    public DashboardView()
    {
        InitializeComponent();
        SizeChanged += (_, args) => ArrangeDetails(args.NewSize.Width < StackedWidth);
    }

    /// <summary>Em janelas estreitas, a coluna lateral desce para baixo do gráfico.</summary>
    private void ArrangeDetails(bool stacked)
    {
        SideColumn.Width = new GridLength(stacked ? 0 : 320);
        Grid.SetColumn(SidePanel, stacked ? 0 : 1);
        Grid.SetRow(SidePanel, stacked ? 1 : 0);
        SidePanel.Margin = stacked ? new Thickness(0, 12, 0, 0) : new Thickness(12, 0, 0, 0);
    }
}
