using Otimizador.Domain.Monitoring;

namespace Otimizador.Infrastructure.Monitoring;

/// <summary>Regras que transformam instâncias de contadores em uma única leitura.</summary>
internal static class CounterAggregation
{
    internal const string Waiting = "Aguardando a segunda amostra";
    private const string Total = "_Total";

    public static Reading CpuUsage(IReadOnlyList<CounterSample> samples) =>
        samples.Count > 0 ? Reading.Percent(samples[0].Value) : Reading.Unavailable(Waiting);

    /// <summary>
    /// Há uma instância por processo e mecanismo ("pid_1_luid_..._eng_0_engtype_3D"). Soma os
    /// processos de cada mecanismo e retorna o mais ocupado, como faz o Gerenciador de Tarefas.
    /// </summary>
    public static Reading BusiestGpuEngine(IReadOnlyList<CounterSample> samples)
    {
        var engines = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (instance, value) in samples)
        {
            var start = instance.IndexOf("luid_", StringComparison.Ordinal);
            if (start < 0)
            {
                continue;
            }

            var engine = instance[start..];
            engines[engine] = engines.GetValueOrDefault(engine) + Math.Max(0, value);
        }

        return engines.Count > 0 ? Reading.Percent(engines.Values.Max()) : Reading.Unavailable(Waiting);
    }

    /// <summary>Converte "% Idle Time" por disco no tempo ativo do disco mais ocupado.</summary>
    public static Reading BusiestDisk(IReadOnlyList<CounterSample> idleSamples)
    {
        var disks = idleSamples.Where(sample => sample.Instance != Total).ToList();
        return disks.Count > 0
            ? Reading.Percent(100 - disks.Min(sample => sample.Value))
            : Reading.Unavailable(Waiting);
    }

    public static Reading Sum(IReadOnlyList<CounterSample> samples)
    {
        var values = samples.Where(sample => sample.Instance != Total).ToList();
        return values.Count > 0
            ? Reading.Of(values.Sum(sample => Math.Max(0, sample.Value)))
            : Reading.Unavailable(Waiting);
    }
}
