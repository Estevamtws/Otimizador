using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Otimizador.Application.Monitoring;
using Otimizador.Application.Settings;

namespace Otimizador.UnitTests;

public class MonitoringPreferencesTests
{
    private readonly ISettingsStore _store = Substitute.For<ISettingsStore>();
    private readonly IMonitoringService _monitoring = Substitute.For<IMonitoringService>();
    private readonly MonitoringPreferences _preferences;

    public MonitoringPreferencesTests()
    {
        _monitoring.Interval = MonitoringPreferences.DefaultInterval;
        _preferences = new MonitoringPreferences(_store, _monitoring);
    }

    [Theory]
    [InlineData("5", 5)]
    [InlineData(null, 1)]
    [InlineData("0", 1)]
    [InlineData("999999999999", 1)]
    [InlineData("abc", 1)]
    public async Task LoadAsync_ignora_valores_invalidos(string? stored, int expectedSeconds)
    {
        _store.GetAsync(MonitoringPreferences.IntervalKey, Arg.Any<CancellationToken>()).Returns(stored);

        await _preferences.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), _monitoring.Interval);
    }

    [Fact]
    public async Task Intervalo_so_e_aplicado_se_o_registro_for_salvo()
    {
        _store.ChangeAsync(Arg.Any<SettingChange>(), Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("disco cheio"));

        await Assert.ThrowsAsync<IOException>(() =>
            _preferences.ChangeIntervalAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        Assert.Equal(MonitoringPreferences.DefaultInterval, _monitoring.Interval);
    }

    [Fact]
    public async Task Intervalo_nao_suportado_e_rejeitado_sem_gravar()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _preferences.ChangeIntervalAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken));

        await _store.DidNotReceiveWithAnyArgs().ChangeAsync(default!, TestContext.Current.CancellationToken);
    }
}
