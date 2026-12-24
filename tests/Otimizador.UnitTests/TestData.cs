using Otimizador.Domain.Monitoring;

namespace Otimizador.UnitTests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);

    public static readonly Reading Missing = Reading.Unavailable("sem sensor");

    public static SystemSnapshot Snapshot(
        DateTimeOffset? time = null,
        Reading? cpu = null,
        Reading? cpuTemperature = null,
        Reading? memory = null,
        Reading? storageTemperature = null,
        double volumeFreePercent = 50) => new(
            time ?? Now,
            new CpuMetrics(cpu ?? Reading.Percent(20), cpuTemperature ?? Reading.Of(50)),
            new GpuMetrics(Reading.Percent(10), Reading.Of(45)),
            new MemoryMetrics(memory ?? Reading.Percent(40), 4UL << 30, 10UL << 30),
            new StorageMetrics(
                Reading.Percent(5), Reading.Of(2048), Reading.Of(0), storageTemperature ?? Reading.Of(40),
                [new VolumeMetrics("C:", "Sistema", 1000, (long)(volumeFreePercent * 10))]));
}
