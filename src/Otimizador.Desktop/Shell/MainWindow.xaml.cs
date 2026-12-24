using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Otimizador.Desktop.Shell;

public partial class MainWindow : Window
{
    private const double CompactNavigationWidth = 980;
    private const int UseImmersiveDarkMode = 20;

    public MainWindow(MainViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        SizeChanged += (_, args) => viewModel.IsNavigationCompact = args.NewSize.Width < CompactNavigationWidth;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Barra de título escura. Em versões antigas do Windows 10 a chamada falha e a barra fica clara.
        var enabled = 1;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, UseImmersiveDarkMode, ref enabled, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
