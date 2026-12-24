using Otimizador.Domain.Monitoring;

namespace Otimizador.Infrastructure.Monitoring;

internal sealed record PerformanceReadings(
    Reading CpuUsage, Reading GpuUsage, Reading DiskActivity, Reading DiskRead, Reading DiskWrite);

internal interface IPerformanceCounterReader
{
    PerformanceReadings Read();
}

internal sealed class PerformanceCounterReader : IPerformanceCounterReader, IDisposable
{
    private const string Missing = "Contador não disponível neste Windows";

    private readonly PdhQuery _query = new();
    private readonly nint? _cpu;
    private readonly nint? _gpu;
    private readonly nint? _diskIdle;
    private readonly nint? _diskRead;
    private readonly nint? _diskWrite;
    private readonly nint? _diskLatency;

    public PerformanceCounterReader()
    {
        // "% Processor Utility" é a métrica exibida pelo Gerenciador de Tarefas.
        _cpu = _query.TryAdd(@"\Processor Information(_Total)\% Processor Utility")
            ?? _query.TryAdd(@"\Processor Information(_Total)\% Processor Time");
        _gpu = _query.TryAdd(@"\GPU Engine(*)\Utilization Percentage");
        _diskIdle = _query.TryAdd(@"\PhysicalDisk(*)\% Idle Time");
        _diskRead = _query.TryAdd(@"\PhysicalDisk(*)\Disk Read Bytes/sec");
        _diskWrite = _query.TryAdd(@"\PhysicalDisk(*)\Disk Write Bytes/sec");
        _diskLatency = _query.TryAdd(@"\PhysicalDisk(_Total)\Avg. Disk sec/Transfer");
        _query.Collect();
    }

    public PerformanceReadings Read()
    {
        if (!_query.Collect())
        {
            var failed = Reading.Unavailable("Falha ao coletar contadores de desempenho");
            return new PerformanceReadings(failed, failed, failed, failed, failed);
        }

        return new PerformanceReadings(
            Aggregate(_cpu, CounterAggregation.CpuUsage),
            Aggregate(_gpu, CounterAggregation.BusiestGpuEngine),
            Aggregate(_diskIdle, CounterAggregation.BusiestDisk),
            Aggregate(_diskRead, CounterAggregation.Sum),
            Aggregate(_diskWrite, CounterAggregation.Sum));
    }

    /// <summary>Milissegundos por transferência na última coleta; ausente se não houve transferências.</summary>
    public Reading ReadDiskLatency() => Aggregate(_diskLatency, samples =>
        samples is [{ Value: > 0 } sample] ? Reading.Of(sample.Value * 1000) : Reading.Unavailable("Sem transferências no intervalo"));

    public void Dispose() => _query.Dispose();

    private static Reading Aggregate(nint? counter, Func<IReadOnlyList<CounterSample>, Reading> aggregate) =>
        counter is { } handle ? aggregate(PdhQuery.Read(handle)) : Reading.Unavailable(Missing);
}
