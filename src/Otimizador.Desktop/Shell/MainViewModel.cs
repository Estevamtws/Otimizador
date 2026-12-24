using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Otimizador.Desktop.Benchmarking;
using Otimizador.Desktop.Common;
using Otimizador.Desktop.Dashboard;
using Otimizador.Desktop.History;
using Otimizador.Desktop.Optimization;
using Otimizador.Desktop.Security;
using Otimizador.Desktop.Terminal;

namespace Otimizador.Desktop.Shell;

public sealed record NavigationItem(string Title, string Glyph, object Page);

public sealed partial class MainViewModel : ObservableObject
{
    private readonly ILogger<MainViewModel> _logger;

    public MainViewModel(
        DashboardViewModel dashboard,
        OptimizationViewModel optimization,
        BenchmarkViewModel benchmark,
        TerminalViewModel terminal,
        HistoryViewModel history,
        SecurityViewModel security,
        ILogger<MainViewModel> logger)
    {
        _logger = logger;
        Items =
        [
            new("Painel", "\uE9D9", dashboard),
            new("Otimização", "\uE945", optimization),
            new("Benchmark", "\uE9D2", benchmark),
            new("Terminal", "\uE756", terminal),
            new("Histórico", "\uE81C", history),
            new("Segurança", "\uEA18", security),
            Planned("Modo jogo", "\uE7FC", "Fase 3",
                "Detecção automática de jogos em execução",
                "Perfis por jogo",
                "Aplicação ao abrir o jogo e restauração ao fechar"),
            Planned("Configurações", "\uE713", "Fase 5",
                "Consulta às mudanças de preferências",
                "Gerenciamento de logs"),
        ];
        _selectedItem = Items[0];
    }

    public IReadOnlyList<NavigationItem> Items { get; }

    [ObservableProperty]
    private NavigationItem _selectedItem;

    /// <summary>Menu reduzido a ícones em janelas estreitas.</summary>
    [ObservableProperty]
    private bool _isNavigationCompact;

    public string SessionLabel { get; } = Environment.IsPrivilegedProcess ? "Administrador" : "Usuário padrão";

    public string SessionDescription { get; } = Environment.IsPrivilegedProcess
        ? "O aplicativo está em execução com privilégios de administrador."
        : "O aplicativo está em execução sem privilégios de administrador.";

    /// <summary>Usado pelo desinstalador para oferecer a restauração.</summary>
    public void ShowHistory() => SelectedItem = Items.First(item => item.Page is HistoryViewModel);

    partial void OnSelectedItemChanged(NavigationItem value)
    {
        if (value.Page is IActivatable page)
        {
            _ = ActivateAsync(page);
        }
    }

    private async Task ActivateAsync(IActivatable page)
    {
        try
        {
            await page.ActivateAsync();
        }
#pragma warning disable CA1031 // Uma página com falha não pode encerrar o aplicativo.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogActivationFailed(_logger, exception, page.GetType().Name);
        }
    }

    private static NavigationItem Planned(string title, string glyph, string phase, params string[] scope) =>
        new(title, glyph, new PlannedModuleViewModel(title, phase, scope));

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao abrir a página {Page}")]
    private static partial void LogActivationFailed(ILogger logger, Exception exception, string page);
}
