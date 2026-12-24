namespace Otimizador.Domain.Monitoring;

/// <summary>Estado do sistema em um instante.</summary>
public sealed record SystemSnapshot(
    DateTimeOffset Timestamp,
    CpuMetrics Cpu,
    GpuMetrics Gpu,
    MemoryMetrics Memory,
    StorageMetrics Storage);

public sealed record CpuMetrics(Reading UsagePercent, Reading TemperatureCelsius);

/// <param name="UsagePercent">Uso do mecanismo de GPU mais ocupado, considerando todos os adaptadores.</param>
/// <param name="TemperatureCelsius">Maior temperatura entre as GPUs com sensor disponível.</param>
public sealed record GpuMetrics(Reading UsagePercent, Reading TemperatureCelsius);

public sealed record MemoryMetrics(Reading UsagePercent, ulong UsedBytes, ulong TotalBytes);

/// <param name="ActivityPercent">Tempo ativo do disco físico mais ocupado.</param>
/// <param name="ReadBytesPerSecond">Leitura somada de todos os discos.</param>
/// <param name="WriteBytesPerSecond">Gravação somada de todos os discos.</param>
/// <param name="TemperatureCelsius">Maior temperatura entre os discos com sensor disponível.</param>
/// <param name="Volumes">Volumes fixos montados.</param>
public sealed record StorageMetrics(
    Reading ActivityPercent,
    Reading ReadBytesPerSecond,
    Reading WriteBytesPerSecond,
    Reading TemperatureCelsius,
    IReadOnlyList<VolumeMetrics> Volumes);

public sealed record VolumeMetrics(string Name, string Label, long TotalBytes, long FreeBytes)
{
    public double FreePercent => TotalBytes > 0 ? 100d * FreeBytes / TotalBytes : 0;

    public double UsedPercent => TotalBytes > 0 ? 100 - FreePercent : 0;
}
