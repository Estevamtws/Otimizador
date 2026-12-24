using Microsoft.Extensions.Logging;
using Otimizador.Domain.Monitoring;

namespace Otimizador.Application.Monitoring;

public sealed partial class MonitoringService(
    IMetricsSampler sampler,
    TimeProvider timeProvider,
    ILogger<MonitoringService> logger) : IMonitoringService
{
    /// <summary>Período mantido em memória para gráficos e avaliação de saúde.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly List<SystemSnapshot> _history = [];
    private long _intervalTicks = MonitoringPreferences.DefaultInterval.Ticks;

    public event EventHandler<SnapshotEventArgs>? SnapshotCollected;

    public TimeSpan Interval
    {
        get => TimeSpan.FromTicks(Interlocked.Read(ref _intervalTicks));
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            Interlocked.Exchange(ref _intervalTicks, value.Ticks);
        }
    }

    public IReadOnlyList<SystemSnapshot> GetHistory()
    {
        lock (_gate)
        {
            return [.. _history];
        }
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            CollectOnce();
            try
            {
                await Task.Delay(Interval, timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    internal void CollectOnce()
    {
        // Uma amostra com falha não pode encerrar o monitoramento.
        try
        {
            var snapshot = sampler.Sample();
            lock (_gate)
            {
                _history.Add(snapshot);
                _history.RemoveAll(item => item.Timestamp < snapshot.Timestamp - Retention);
            }

            SnapshotCollected?.Invoke(this, new SnapshotEventArgs(snapshot));
        }
#pragma warning disable CA1031
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogSampleFailed(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao coletar amostra do sistema")]
    private static partial void LogSampleFailed(ILogger logger, Exception exception);
}
