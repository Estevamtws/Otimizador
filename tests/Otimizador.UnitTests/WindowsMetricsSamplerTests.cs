using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Otimizador.Domain.Monitoring;
using Otimizador.Infrastructure.Monitoring;

namespace Otimizador.UnitTests;

public class WindowsMetricsSamplerTests
{
    [Fact]
    public void Falha_de_uma_fonte_nao_afeta_as_demais()
    {
        var performance = Substitute.For<IPerformanceCounterReader>();
        performance.Read().Returns(_ => throw new InvalidOperationException("PDH"));
        var memory = Substitute.For<IMemoryReader>();
        memory.Read().Returns(new MemoryMetrics(Reading.Percent(40), 4, 10));
        var volumes = Substitute.For<IVolumeReader>();
        volumes.Read().Returns([new VolumeMetrics("C:", "", 100, 50)]);
        var temperatures = Substitute.For<ITemperatureReader>();
        temperatures.Read().Returns(new TemperatureReadings(Reading.Of(50), Reading.Of(51), Reading.Of(52)));
        var sampler = new WindowsMetricsSampler(
            performance, memory, volumes, temperatures, TimeProvider.System, NullLogger<WindowsMetricsSampler>.Instance);

        var snapshot = sampler.Sample();

        Assert.False(snapshot.Cpu.UsagePercent.IsAvailable);
        Assert.NotNull(snapshot.Cpu.UsagePercent.UnavailableReason);
        Assert.Equal(50, snapshot.Cpu.TemperatureCelsius.Value);
        Assert.Equal(40, snapshot.Memory.UsagePercent.Value);
        Assert.Single(snapshot.Storage.Volumes);
    }
}
