using Otimizador.Domain.Monitoring;

namespace Otimizador.Application.Monitoring;

/// <summary>Coleta uma amostra do sistema. Falhas de um componente viram leituras indisponíveis.</summary>
public interface IMetricsSampler
{
    SystemSnapshot Sample();
}

public interface ISystemInfoProvider
{
    SystemInfo GetSystemInfo();
}

public interface IMonitoringService
{
    /// <summary>Disparado a cada amostra, em uma thread de segundo plano.</summary>
    event EventHandler<SnapshotEventArgs>? SnapshotCollected;

    TimeSpan Interval { get; set; }

    /// <summary>Cópia do histórico recente, em ordem cronológica.</summary>
    IReadOnlyList<SystemSnapshot> GetHistory();

    /// <summary>Coleta continuamente até o cancelamento.</summary>
    Task RunAsync(CancellationToken cancellationToken);
}

public sealed class SnapshotEventArgs(SystemSnapshot snapshot) : EventArgs
{
    public SystemSnapshot Snapshot { get; } = snapshot;
}
