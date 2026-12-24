using System.Globalization;
using Otimizador.Domain.Monitoring;

namespace Otimizador.Domain.Health;

/// <summary>
/// Avalia o estado geral por limites explícitos. Não produz nota nem pontuação:
/// cada alerta aponta a leitura que o causou.
/// </summary>
public static class HealthEvaluator
{
    public const double CpuUsageWarning = 90;
    public const double MemoryWarning = 85;
    public const double MemoryCritical = 95;
    public const double VolumeFreeWarning = 10;
    public const double VolumeFreeCritical = 5;

    /// <summary>
    /// Limites gerais. O máximo real varia por modelo, por isso os textos falam em
    /// temperatura alta, e não em limite do fabricante.
    /// </summary>
    public const double ProcessorTemperatureWarning = 85;
    public const double ProcessorTemperatureCritical = 95;
    public const double StorageTemperatureWarning = 65;
    public const double StorageTemperatureCritical = 75;

    /// <summary>Período em que o uso de CPU precisa ficar alto para virar alerta.</summary>
    public static readonly TimeSpan SustainedWindow = TimeSpan.FromSeconds(60);

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    /// <param name="history">Amostras em ordem cronológica; a última é o estado atual.</param>
    public static HealthReport Evaluate(IReadOnlyList<SystemSnapshot> history)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (history.Count == 0)
        {
            return new HealthReport(HealthStatus.Unknown, [], []);
        }

        var current = history[^1];
        var findings = new List<HealthFinding>();
        var notEvaluated = new List<string>();
        var evaluated = 0;

        Check("memória", current.Memory.UsagePercent, MemoryWarning, MemoryCritical,
            value => $"Memória em {Format(value)}% de uso");
        Check("temperatura da CPU", current.Cpu.TemperatureCelsius, ProcessorTemperatureWarning, ProcessorTemperatureCritical,
            value => $"Temperatura da CPU alta: {Format(value)} °C");
        Check("temperatura da GPU", current.Gpu.TemperatureCelsius, ProcessorTemperatureWarning, ProcessorTemperatureCritical,
            value => $"Temperatura da GPU alta: {Format(value)} °C");
        Check("temperatura do armazenamento", current.Storage.TemperatureCelsius, StorageTemperatureWarning, StorageTemperatureCritical,
            value => $"Temperatura do armazenamento alta: {Format(value)} °C");

        if (current.Cpu.UsagePercent.IsAvailable)
        {
            evaluated++;
            if (SustainedCpuUsage(history) is { } average && average >= CpuUsageWarning)
            {
                findings.Add(new(HealthStatus.Warning, $"CPU com média de {Format(average)}% no último minuto"));
            }
        }
        else
        {
            notEvaluated.Add("uso da CPU");
        }

        if (current.Storage.Volumes.Count == 0)
        {
            notEvaluated.Add("espaço em disco");
        }

        foreach (var volume in current.Storage.Volumes)
        {
            evaluated++;
            if (volume.FreePercent < VolumeFreeWarning)
            {
                var status = volume.FreePercent < VolumeFreeCritical ? HealthStatus.Critical : HealthStatus.Warning;
                findings.Add(new(status, $"Pouco espaço em {volume.Name}: {Format(volume.FreePercent)}% livre"));
            }
        }

        var ordered = findings.OrderByDescending(finding => finding.Status).ToList();
        var overall = ordered.Count > 0 ? ordered[0].Status
            : evaluated > 0 ? HealthStatus.Healthy
            : HealthStatus.Unknown;
        return new HealthReport(overall, ordered, notEvaluated);

        void Check(string name, Reading reading, double warning, double critical, Func<double, string> message)
        {
            if (reading.Value is not { } value)
            {
                notEvaluated.Add(name);
                return;
            }

            evaluated++;
            if (value >= warning)
            {
                findings.Add(new(value >= critical ? HealthStatus.Critical : HealthStatus.Warning, message(value)));
            }
        }
    }

    /// <summary>Média do último minuto, ou <c>null</c> se o histórico ainda não cobre esse período.</summary>
    private static double? SustainedCpuUsage(IReadOnlyList<SystemSnapshot> history)
    {
        var start = history[^1].Timestamp - SustainedWindow;
        if (history[0].Timestamp > start)
        {
            return null;
        }

        return history
            .Where(snapshot => snapshot.Timestamp >= start)
            .Average(snapshot => snapshot.Cpu.UsagePercent.Value);
    }

    private static string Format(double value) => value.ToString("0.#", Culture);
}
