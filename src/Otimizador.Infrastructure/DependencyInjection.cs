using Microsoft.Extensions.DependencyInjection;
using Otimizador.Application.Benchmarking;
using Otimizador.Application.Monitoring;
using Otimizador.Application.Optimization;
using Otimizador.Application.Security;
using Otimizador.Application.Settings;
using Otimizador.Application.Terminal;
using Otimizador.Infrastructure.Benchmarking;
using Otimizador.Infrastructure.Elevation;
using Otimizador.Infrastructure.Execution;
using Otimizador.Infrastructure.Monitoring;
using Otimizador.Infrastructure.Optimization;
using Otimizador.Infrastructure.Persistence;
using Otimizador.Infrastructure.Security;

namespace Otimizador.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Tudo que o aplicativo usa: monitoramento, motor de otimização e armazenamento.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string dataDirectory)
    {
        services.AddSingleton<IPerformanceCounterReader, PerformanceCounterReader>();
        services.AddSingleton<IMemoryReader, MemoryReader>();
        services.AddSingleton<IVolumeReader, VolumeReader>();
        services.AddSingleton<ITemperatureReader, TemperatureReader>();
        services.AddSingleton<IMetricsSampler, WindowsMetricsSampler>();
        services.AddSingleton<ISystemInfoProvider, WindowsSystemInfoProvider>();

        services.AddSingleton(new SqliteDatabase(Path.Combine(dataDirectory, "otimizador.db")));
        services.AddSingleton<SqliteSettingsStore>();
        services.AddSingleton<ISettingsStore>(provider => provider.GetRequiredService<SqliteSettingsStore>());
        services.AddSingleton<IOperationHistory>(provider => provider.GetRequiredService<SqliteSettingsStore>());
        services.AddSingleton<IExecutionRepository, SqliteExecutionRepository>();
        services.AddSingleton<IBenchmarkRepository, SqliteBenchmarkRepository>();

        services.AddOperationCatalog(dataDirectory);
        services.AddSingleton<IPrivilegeManager, PrivilegeManager>();
        services.AddSingleton<ISecurityAuditor, SecurityAuditor>();
        services.AddSingleton<IResourceProbeFactory, ResourceProbeFactory>();
        services.AddSingleton<ILatencyProbe, GatewayLatencyProbe>();
        services.AddSingleton<IProcessCatalog, ProcessPriorityManager>();
        return services;
    }

    /// <summary>Somente o necessário ao processo elevado: catálogo, comandos e captura de quadros.</summary>
    public static IServiceCollection AddOperationCatalog(this IServiceCollection services, string dataDirectory)
    {
        services.AddSingleton(new StorageLocations(Path.GetTempPath(), Path.Combine(dataDirectory, "quarentena")));
        services.AddSingleton<ICommandExecutor, CommandExecutor>();
        services.AddSingleton<PowerShellExecutor>();
        services.AddSingleton<StorageOptimizer>();
        services.AddSingleton<NetworkOptimizer>();
        services.AddSingleton<SystemIntegrityChecker>();
        services.AddSingleton<DefenderPreferences>();
        services.AddSingleton<IOperationCatalog, WindowsOperationCatalog>();
        services.AddSingleton<IWindowsEnvironment, WindowsEnvironment>();
        services.AddSingleton(new TerminalCommandParser(TerminalCommands.All));
        services.AddSingleton<IFrameTracer, PerformanceTraceManager>();
        services.AddSingleton<ElevatedWorker>();
        return services;
    }
}
