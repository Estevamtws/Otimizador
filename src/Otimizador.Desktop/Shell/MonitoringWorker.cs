using Microsoft.Extensions.Hosting;
using Otimizador.Application.Monitoring;

namespace Otimizador.Desktop.Shell;

/// <summary>Executa o monitoramento durante a vida do aplicativo.</summary>
internal sealed class MonitoringWorker(IMonitoringService monitoring) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => monitoring.RunAsync(stoppingToken);
}
