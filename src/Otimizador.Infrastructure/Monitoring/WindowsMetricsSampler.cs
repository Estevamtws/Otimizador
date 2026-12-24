using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Otimizador.Application.Monitoring;
using Otimizador.Domain.Monitoring;

namespace Otimizador.Infrastructure.Monitoring;

/// <summary>Monta a amostra a partir das fontes. A falha de uma fonte não afeta as demais.</summary>
internal sealed partial class WindowsMetricsSampler(
    IPerformanceCounterReader performance,
    IMemoryReader memory,
    IVolumeReader volumes,
    ITemperatureReader temperatures,
    TimeProvider timeProvider,
    ILogger<WindowsMetricsSampler> logger) : IMetricsSampler
{
    private static readonly Reading Failed = Reading.Unavailable("Falha na leitura; consulte o log");

    private readonly ConcurrentDictionary<string, bool> _failing = new();

    public SystemSnapshot Sample()
    {
        var counters = Guard("contadores", performance.Read,
            new PerformanceReadings(Failed, Failed, Failed, Failed, Failed));
        var memoryMetrics = Guard("memória", memory.Read, new MemoryMetrics(Failed, 0, 0));
        var volumeMetrics = Guard("volumes", volumes.Read, []);
        var temperature = Guard("temperaturas", temperatures.Read, new TemperatureReadings(Failed, Failed, Failed));

        return new SystemSnapshot(
            timeProvider.GetUtcNow(),
            new CpuMetrics(counters.CpuUsage, temperature.Cpu),
            new GpuMetrics(counters.GpuUsage, temperature.Gpu),
            memoryMetrics,
            new StorageMetrics(
                counters.DiskActivity, counters.DiskRead, counters.DiskWrite, temperature.Storage, volumeMetrics));
    }

    private T Guard<T>(string source, Func<T> read, T fallback)
    {
        try
        {
            var result = read();
            _failing.TryRemove(source, out _);
            return result;
        }
#pragma warning disable CA1031 // Isola a falha de cada fonte; o motivo vai para o log e para a interface.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            // Registra só a primeira falha consecutiva, para não encher o log a cada segundo.
            if (_failing.TryAdd(source, true))
            {
                LogSourceFailed(logger, exception, source);
            }

            return fallback;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falha na fonte de métricas {Source}")]
    private static partial void LogSourceFailed(ILogger logger, Exception exception, string source);
}
