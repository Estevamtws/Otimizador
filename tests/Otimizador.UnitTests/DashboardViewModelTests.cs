using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Otimizador.Application.Monitoring;
using Otimizador.Application.Settings;
using Otimizador.Desktop.Common;
using Otimizador.Desktop.Dashboard;
using Otimizador.Domain.Health;
using Otimizador.Domain.Monitoring;

namespace Otimizador.UnitTests;

public sealed class DashboardViewModelTests : IDisposable
{
    private readonly IMonitoringService _monitoring = Substitute.For<IMonitoringService>();
    private readonly ISettingsStore _store = Substitute.For<ISettingsStore>();
    private readonly DashboardViewModel _viewModel;

    public DashboardViewModelTests()
    {
        _monitoring.Interval = MonitoringPreferences.DefaultInterval;
        _monitoring.GetHistory().Returns([]);
        var infoProvider = Substitute.For<ISystemInfoProvider>();
        infoProvider.GetSystemInfo().Returns(new SystemInfo("PC", "Windows 11", "Processador X", 8, [], false));
        _viewModel = new DashboardViewModel(
            _monitoring, new MonitoringPreferences(_store, _monitoring), infoProvider,
            new ImmediateDispatcher(), NullLogger<DashboardViewModel>.Instance);
    }

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public async Task Amostra_atualiza_cards_volumes_e_estado()
    {
        await _viewModel.SystemInfoLoading;

        Publish(TestData.Snapshot(memory: Reading.Percent(96)));

        Assert.Equal("20%", Card(MetricKind.Cpu).ValueText);
        Assert.Equal("Processador X", Card(MetricKind.Cpu).Detail);
        Assert.Equal("4,0 GB de 10,0 GB em uso", Card(MetricKind.Memory).Detail);
        Assert.Equal("Leitura 2,0 KB/s, gravação 0 B/s", Card(MetricKind.Storage).Detail);
        Assert.Equal(HealthStatus.Critical, _viewModel.HealthStatus);
        Assert.Equal("Sistema (C:)", Assert.Single(_viewModel.Volumes).Name);
    }

    [Fact]
    public void Leitura_ausente_mostra_o_motivo_e_nunca_zero()
    {
        Publish(TestData.Snapshot(cpu: TestData.Missing, cpuTemperature: TestData.Missing));

        var card = Card(MetricKind.Cpu);
        Assert.Equal(DisplayFormat.Missing, card.ValueText);
        Assert.Equal("sem sensor", card.Detail);
        Assert.Contains("sem sensor", card.Temperature, StringComparison.Ordinal);
        Assert.Equal("Sem leituras no período", _viewModel.ChartSummary);
    }

    [Fact]
    public void Resumo_considera_somente_o_periodo_selecionado()
    {
        Publish(
            TestData.Snapshot(TestData.Now, cpu: Reading.Percent(100)),
            TestData.Snapshot(TestData.Now.AddMinutes(2), cpu: Reading.Percent(10)),
            TestData.Snapshot(TestData.Now.AddMinutes(2.5), cpu: Reading.Percent(30)));
        Assert.Equal("Média 20%, máximo 30%", _viewModel.ChartSummary);

        _viewModel.SelectedWindow = _viewModel.Windows[1];

        Assert.Equal("Média 47%, máximo 100%", _viewModel.ChartSummary);
    }

    [Fact]
    public void Falha_ao_salvar_intervalo_restaura_a_selecao()
    {
        _store.ChangeAsync(Arg.Any<SettingChange>(), Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("falha"));

        _viewModel.SelectedInterval = _viewModel.Intervals[2];

        Assert.Equal(_viewModel.Intervals[0], _viewModel.SelectedInterval);
        Assert.NotNull(_viewModel.ErrorMessage);
    }

    [Fact]
    public void Periodo_sem_coleta_aparece_como_lacuna_no_grafico()
    {
        var start = TestData.Now.LocalDateTime;

        var points = UsageChart.CreatePoints([(start, 10), (start.AddSeconds(5), 20), (start.AddMinutes(2), 30)]);

        Assert.Equal([10, 20, null, 30], points.Select(point => point.Value));
    }

    private MetricCardViewModel Card(MetricKind kind) => _viewModel.Cards.Single(card => card.Kind == kind);

    private void Publish(params SystemSnapshot[] history)
    {
        _monitoring.GetHistory().Returns(history);
        _monitoring.SnapshotCollected += Raise.EventWith(new SnapshotEventArgs(history[^1]));
    }

    private sealed class ImmediateDispatcher : IUiDispatcher
    {
        public void Post(Action action) => action();
    }
}
