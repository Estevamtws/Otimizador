using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Otimizador.Application.Monitoring;

namespace Otimizador.UnitTests;

public class MonitoringServiceTests
{
    private readonly IMetricsSampler _sampler = Substitute.For<IMetricsSampler>();
    private readonly MonitoringService _service;

    public MonitoringServiceTests() =>
        _service = new MonitoringService(_sampler, TimeProvider.System, NullLogger<MonitoringService>.Instance);

    [Fact]
    public void Historico_descarta_amostras_alem_da_retencao()
    {
        var old = TestData.Snapshot(TestData.Now);
        var recent = TestData.Snapshot(TestData.Now + MonitoringService.Retention + TimeSpan.FromSeconds(1));
        _sampler.Sample().Returns(old, recent);

        _service.CollectOnce();
        _service.CollectOnce();

        Assert.Equal([recent], _service.GetHistory());
    }

    [Fact]
    public void Falha_em_uma_amostra_nao_interrompe_a_coleta()
    {
        var snapshot = TestData.Snapshot();
        _sampler.Sample().Returns(_ => throw new InvalidOperationException("sensor"), _ => snapshot);

        _service.CollectOnce();
        _service.CollectOnce();

        Assert.Equal([snapshot], _service.GetHistory());
    }

    [Fact]
    public async Task RunAsync_coleta_e_encerra_ao_cancelar()
    {
        _sampler.Sample().Returns(TestData.Snapshot());
        using var cancellation = new CancellationTokenSource();
        var collected = new TaskCompletionSource();
        _service.SnapshotCollected += (_, _) => collected.TrySetResult();

        var running = Task.Run(() => _service.RunAsync(cancellation.Token), TestContext.Current.CancellationToken);
        await collected.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();

        await running.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.NotEmpty(_service.GetHistory());
    }

    [Fact]
    public void Intervalo_precisa_ser_positivo() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => _service.Interval = TimeSpan.Zero);
}
