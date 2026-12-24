using Otimizador.Application.Optimization;
using Otimizador.Domain.Benchmarking;

namespace Otimizador.Application.Benchmarking;

/// <summary>Mede o sistema sob a carga que o usuário estiver executando. Não gera carga artificial.</summary>
public sealed class BenchmarkRunner(
    IResourceProbeFactory probes,
    ILatencyProbe latency,
    IFrameTracer frames,
    IPrivilegeManager privileges,
    IBenchmarkRepository repository,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(1);

    /// <param name="process">Jogo ou aplicativo a medir em quadros; <c>null</c> mede só o sistema.</param>
    public async Task<BenchmarkRun> RunAsync(
        TimeSpan duration, RunningProcess? process, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.FromSeconds(5));
        var framesReason = "Nenhum processo selecionado";
        IElevatedSession? session = null;
        try
        {
            // A permissão é pedida antes, para que a janela do UAC não entre na medição.
            if (process is not null && !privileges.IsElevated)
            {
                try
                {
                    session = await privileges.OpenSessionAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (ElevationDeniedException exception)
                {
                    framesReason = exception.Message;
                    process = process with { Id = 0 };
                }
            }

            var startedAt = timeProvider.GetUtcNow();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var capture = process is null or { Id: 0 }
                ? Task.FromResult<IReadOnlyList<double>>([])
                : session?.CaptureFramesAsync(process.Id, duration, linked.Token) ?? frames.CaptureAsync(process.Id, duration, linked.Token);

            List<ResourceSample> samples;
            List<double> latencies;
            try
            {
                (samples, latencies) = await SampleAsync(duration, progress, linked.Token).ConfigureAwait(false);
            }
            catch
            {
                await linked.CancelAsync().ConfigureAwait(false);
                await ((Task)capture).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }

            IReadOnlyList<double> presents = [];
            try
            {
                presents = await capture.ConfigureAwait(false);
                if (process is { Id: not 0 })
                {
                    framesReason = "O processo não apresentou quadros por DXGI ou Direct3D 9 em quantidade suficiente";
                }
            }
#pragma warning disable CA1031 // A falha na captura de quadros não invalida as demais métricas; o motivo é informado.
            catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
            {
                framesReason = $"Falha na captura de quadros: {exception.Message}";
            }

            var run = new BenchmarkRun(Guid.NewGuid(), startedAt, duration, process?.Name,
                CreateMetrics(samples, latencies, FrameStatistics.From(presents), framesReason));
            await repository.AddAsync(run, cancellationToken).ConfigureAwait(false);
            return run;
        }
        finally
        {
            if (session is not null)
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task<(List<ResourceSample> Samples, List<double> Latencies)> SampleAsync(
        TimeSpan duration, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        using var probe = probes.Create();
        var samples = new List<ResourceSample>();
        var latencies = new List<double>();
        var count = (int)(duration / SampleInterval);
        using var timer = new PeriodicTimer(SampleInterval, timeProvider);
        while (samples.Count < count && await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            samples.Add(probe.Read());
            if (await latency.MeasureAsync(cancellationToken).ConfigureAwait(false) is { } value)
            {
                latencies.Add(value);
            }

            progress?.Report((double)samples.Count / count);
        }

        return (samples, latencies);
    }

    private static List<MetricResult> CreateMetrics(
        List<ResourceSample> samples, List<double> latencies, FrameStatistics frames, string framesReason)
    {
        const string noCounter = "Contador não disponível";
        return
        [
            MetricResult.From("fps", "FPS médio", "FPS", MetricDirection.HigherIsBetter, frames.FpsPerSecond, framesReason),
            MetricResult.From("fps-low", "1% low", "FPS", MetricDirection.HigherIsBetter, frames.OnePercentLow, framesReason),
            MetricResult.From("frametime", "Frametime médio", "ms", MetricDirection.LowerIsBetter, frames.FrameTimes, framesReason),
            MetricResult.From("latency", "Latência até o gateway", "ms", MetricDirection.LowerIsBetter, latencies, "O gateway não respondeu ao ping"),
            MetricResult.From("cpu", "Uso de CPU", "%", MetricDirection.Neutral, Values(sample => sample.Cpu), noCounter),
            MetricResult.From("gpu", "Uso de GPU", "%", MetricDirection.Neutral, Values(sample => sample.Gpu), noCounter),
            MetricResult.From("memory", "Uso de memória", "%", MetricDirection.LowerIsBetter, Values(sample => sample.Memory), noCounter),
            MetricResult.From("disk", "Tempo ativo do disco", "%", MetricDirection.Neutral, Values(sample => sample.DiskActivity), noCounter),
            MetricResult.From("disk-latency", "Latência do disco", "ms", MetricDirection.LowerIsBetter, Values(sample => sample.DiskLatency), noCounter),
        ];

        List<double> Values(Func<ResourceSample, double?> select) => [.. samples.Select(select).OfType<double>()];
    }
}
