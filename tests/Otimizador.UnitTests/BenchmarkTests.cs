using NSubstitute;
using Otimizador.Application.Benchmarking;
using Otimizador.Application.Optimization;
using Otimizador.Domain.Benchmarking;
using Otimizador.Infrastructure.Benchmarking;

namespace Otimizador.UnitTests;

public class BenchmarkTests
{
    [Fact]
    public void Quadros_constantes_dao_fps_e_frametime_exatos()
    {
        var statistics = FrameStatistics.From([.. Enumerable.Range(0, 1001).Select(index => index * 10d)]);

        Assert.Equal(10, statistics.FpsPerSecond.Count);
        Assert.All(statistics.FpsPerSecond, fps => Assert.Equal(100, fps));
        Assert.All(statistics.FrameTimes, time => Assert.Equal(10, time, 6));
        Assert.All(statistics.OnePercentLow, fps => Assert.Equal(100, fps, 6));
    }

    [Fact]
    public void Um_por_cento_low_reflete_os_quadros_lentos()
    {
        var times = new List<double> { 0 };
        for (var index = 1; index <= 100; index++)
        {
            times.Add(times[^1] + (index == 50 ? 50 : 10));
        }

        Assert.Equal(20, FrameStatistics.From(times).OnePercentLow.Single(), 6);
    }

    [Fact]
    public void Poucos_quadros_nao_geram_um_por_cento_low()
    {
        Assert.Empty(FrameStatistics.From([0, 10, 20]).OnePercentLow);
        Assert.Empty(FrameStatistics.From([]).FrameTimes);
    }

    [Theory]
    [InlineData(100, 120, 5, MetricDirection.HigherIsBetter, ComparisonVerdict.Improved)]
    [InlineData(100, 80, 5, MetricDirection.HigherIsBetter, ComparisonVerdict.Worsened)]
    [InlineData(100, 80, 5, MetricDirection.LowerIsBetter, ComparisonVerdict.Improved)]
    [InlineData(100, 80, 5, MetricDirection.Neutral, ComparisonVerdict.Changed)]
    [InlineData(100, 110, 15, MetricDirection.HigherIsBetter, ComparisonVerdict.WithinVariation)]
    [InlineData(100, 102, 0, MetricDirection.HigherIsBetter, ComparisonVerdict.WithinVariation)]
    public void So_afirma_mudanca_acima_da_variacao(
        double before, double after, double deviation, MetricDirection direction, ComparisonVerdict expected) =>
        Assert.Equal(expected, BenchmarkComparer.Compare(Run(before, deviation, direction), Run(after, deviation, direction)).Single().Verdict);

    [Fact]
    public void Processos_diferentes_nao_sao_comparaveis() =>
        Assert.Equal(ComparisonVerdict.NotComparable, BenchmarkComparer.Compare(
            Run(100, 1, MetricDirection.HigherIsBetter), Run(200, 1, MetricDirection.HigherIsBetter) with { ProcessName = "outro" }).Single().Verdict);

    [Fact]
    public void Evento_de_apresentacao_ignora_consulta_de_estado()
    {
        byte[] present = [.. BitConverter.GetBytes(0x1234UL), .. BitConverter.GetBytes(0U)];
        byte[] test = [.. BitConverter.GetBytes(0x1234UL), .. BitConverter.GetBytes(1U)];

        Assert.Equal(0x1234UL, PerformanceTraceManager.ReadPresent(present, 8, hasTestFlag: true));
        Assert.Null(PerformanceTraceManager.ReadPresent(test, 8, hasTestFlag: true));
        Assert.Null(PerformanceTraceManager.ReadPresent([1, 2], 8, hasTestFlag: true));
    }

    [Fact]
    public async Task Recusa_do_uac_mantem_as_metricas_do_sistema_e_explica_a_falta_de_fps()
    {
        var probe = Substitute.For<IResourceProbe>();
        probe.Read().Returns(new ResourceSample(10, null, 40, 5, 1));
        var probes = Substitute.For<IResourceProbeFactory>();
        probes.Create().Returns(probe);
        var privileges = Substitute.For<IPrivilegeManager>();
        privileges.OpenSessionAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<IElevatedSession>(new ElevationDeniedException()));
        var repository = Substitute.For<IBenchmarkRepository>();
        var runner = new BenchmarkRunner(
            probes, Substitute.For<ILatencyProbe>(), Substitute.For<IFrameTracer>(), privileges, repository, TimeProvider.System);

        var run = await runner.RunAsync(
            TimeSpan.FromSeconds(5), new RunningProcess(1, "jogo", "Jogo"), null, TestContext.Current.CancellationToken);

        Assert.Null(run.Metrics.Single(metric => metric.Key == "fps").Mean);
        Assert.Contains("permissão", run.Metrics.Single(metric => metric.Key == "fps").UnavailableReason!, StringComparison.Ordinal);
        Assert.Equal((10d, 5), (run.Metrics.Single(metric => metric.Key == "cpu").Mean!.Value, run.Metrics.Single(metric => metric.Key == "cpu").SampleCount));
        await repository.Received(1).AddAsync(run, Arg.Any<CancellationToken>());
    }

    private static BenchmarkRun Run(double mean, double deviation, MetricDirection direction) => new(
        Guid.NewGuid(), TestData.Now, TimeSpan.FromSeconds(30), "jogo", [new MetricResult("m", "M", "u", direction, mean, deviation, 30, null)]);
}
