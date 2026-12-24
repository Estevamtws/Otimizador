using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Otimizador.Application.Benchmarking;
using Otimizador.Application.Monitoring;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;
using Otimizador.Desktop.Benchmarking;
using Otimizador.Desktop.Common;
using Otimizador.Desktop.Dashboard;
using Otimizador.Desktop.History;
using Otimizador.Desktop.Optimization;
using Otimizador.Desktop.Security;
using Otimizador.Desktop.Shell;
using Otimizador.Desktop.Terminal;
using Otimizador.Infrastructure;
using Otimizador.Infrastructure.Elevation;
using Otimizador.Infrastructure.Optimization;
using Otimizador.Infrastructure.Persistence;
using Serilog;

namespace Otimizador.Desktop;

/// <summary>Raiz de composição: configura log, dependências e ciclo de vida.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001", Justification = "O WPF não descarta Application; os recursos são liberados em OnExit.")]
public partial class App : System.Windows.Application
{
    private const string InstanceName = @"Local\Otimizador.Desktop";

    /// <summary>Abre direto no Histórico; usado pelo atalho que o desinstalador aciona.</summary>
    private const string RestoreArgument = "--restaurar";

    private static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Otimizador");

    private Mutex? _instance;
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ConfigureCulture();

        if (ElevatedWorker.TryGetPipeName(e.Args, out var pipeName))
        {
            await RunElevatedWorkerAsync(pipeName);
            return;
        }

        _instance = new Mutex(initiallyOwned: false, InstanceName, out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("O Otimizador já está aberto.", "Otimizador", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        ConfigureLogging();
        try
        {
            _host = BuildHost();
            await _host.Services.GetRequiredService<SqliteDatabase>().InitializeAsync();
            await _host.Services.GetRequiredService<MonitoringPreferences>().LoadAsync();

            MainWindow = _host.Services.GetRequiredService<MainWindow>();
            MainWindow.Show();
            if (e.Args.Contains(RestoreArgument))
            {
                _host.Services.GetRequiredService<MainViewModel>().ShowHistory();
            }

            await _host.StartAsync();
        }
#pragma warning disable CA1031 // Fronteira do aplicativo: registra, informa o usuário e encerra.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Log.Fatal(exception, "Falha ao iniciar");
            MessageBox.Show(
                $"Não foi possível iniciar o Otimizador.\n\n{exception.Message}\n\nDetalhes em {Path.Combine(DataDirectory, "logs")}",
                "Otimizador", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            // Fora do contexto da interface, para que as continuações não esperem por esta thread.
            Task.Run(() => _host.StopAsync(TimeSpan.FromSeconds(5))).GetAwaiter().GetResult();
            _host.Dispose();
        }

        Log.CloseAndFlush();
        _instance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>
    /// Processo auxiliar aberto pelo UAC: sem janela, atende um canal e termina com ele. Não grava log em arquivo,
    /// porque um processo elevado não deve escrever em pastas que o usuário comum controla.
    /// </summary>
    private async Task RunElevatedWorkerAsync(string pipeName)
    {
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(TimeProvider.System);
            services.AddOperationCatalog(DataDirectory);
            await using var provider = services.BuildServiceProvider();
            var worker = provider.GetRequiredService<ElevatedWorker>();
            await Task.Run(() => worker.RunAsync(pipeName, CancellationToken.None));
            Shutdown();
        }
#pragma warning disable CA1031 // Fronteira do processo auxiliar; o aplicativo percebe o canal fechado e registra.
        catch (Exception)
#pragma warning restore CA1031
        {
            Shutdown(1);
        }
    }

    private static IHost BuildHost()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Services.AddSerilog();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddInfrastructure(DataDirectory);
        builder.Services.AddSingleton<IMonitoringService, MonitoringService>();
        builder.Services.AddSingleton<MonitoringPreferences>();
        builder.Services.AddHostedService<MonitoringWorker>();
        builder.Services.AddSingleton<IUiDispatcher, WpfDispatcher>();
        builder.Services.AddSingleton<BackupManager>();
        builder.Services.AddSingleton<RollbackManager>();
        builder.Services.AddSingleton<OptimizationEngine>();
        builder.Services.AddSingleton(OptimizationProfiles.All);
        builder.Services.AddSingleton<BenchmarkRunner>();
        builder.Services.AddSingleton<TerminalService>();
        builder.Services.AddSingleton<TerminalOutput>();
        builder.Services.AddSingleton<IExportFilePicker, ExportFilePicker>();
        builder.Services.AddSingleton<DashboardViewModel>();
        builder.Services.AddSingleton<OptimizationViewModel>();
        builder.Services.AddSingleton<BenchmarkViewModel>();
        builder.Services.AddSingleton<TerminalViewModel>();
        builder.Services.AddSingleton<HistoryViewModel>();
        builder.Services.AddSingleton<SecurityViewModel>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        return builder.Build();
    }

    private static void ConfigureCulture()
    {
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
    }

    private void ConfigureLogging()
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
            .WriteTo.File(
                Path.Combine(DataDirectory, "logs", "otimizador-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                formatProvider: CultureInfo.InvariantCulture)
            .CreateLogger();

        // O registro ocorre antes do encerramento. A exceção não é engolida: o estado pode estar corrompido.
        DispatcherUnhandledException += (_, args) => Log.Fatal(args.Exception, "Erro não tratado na interface");
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Fatal(args.ExceptionObject as Exception, "Erro não tratado");
            Log.CloseAndFlush();
        };
        TaskScheduler.UnobservedTaskException += (_, args) => Log.Error(args.Exception, "Exceção de tarefa não observada");
    }
}
