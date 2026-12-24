using System.Globalization;
using Otimizador.Application.Settings;

namespace Otimizador.Application.Monitoring;

/// <summary>Lê e altera as preferências de monitoramento, mantendo serviço e armazenamento em sincronia.</summary>
public sealed class MonitoringPreferences(ISettingsStore store, IMonitoringService monitoring)
{
    public const string IntervalKey = "monitoring.intervalSeconds";

    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(1);

    public static IReadOnlyList<TimeSpan> SupportedIntervals { get; } =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)];

    /// <summary>Aplica o intervalo salvo. Um valor ausente ou inválido resulta no padrão.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var stored = await store.GetAsync(IntervalKey, cancellationToken).ConfigureAwait(false);
        monitoring.Interval = Parse(stored) ?? DefaultInterval;
    }

    /// <summary>Salva o intervalo com registro no histórico e só então o aplica.</summary>
    public async Task ChangeIntervalAsync(TimeSpan interval, CancellationToken cancellationToken = default)
    {
        if (!SupportedIntervals.Contains(interval))
        {
            throw new ArgumentOutOfRangeException(nameof(interval), interval, "Intervalo não suportado.");
        }

        if (interval == monitoring.Interval)
        {
            return;
        }

        var change = new SettingChange(
            IntervalKey,
            ((int)interval.TotalSeconds).ToString(CultureInfo.InvariantCulture),
            "Intervalo de monitoramento alterado");
        await store.ChangeAsync(change, cancellationToken).ConfigureAwait(false);
        monitoring.Interval = interval;
    }

    private static TimeSpan? Parse(string? stored) =>
        int.TryParse(stored, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
        && SupportedIntervals.Contains(TimeSpan.FromSeconds(seconds))
            ? TimeSpan.FromSeconds(seconds)
            : null;
}
