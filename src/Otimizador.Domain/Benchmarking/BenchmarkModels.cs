namespace Otimizador.Domain.Benchmarking;

public enum MetricDirection
{
    HigherIsBetter,
    LowerIsBetter,

    /// <summary>A variação é informada, mas não indica melhora nem piora por si só.</summary>
    Neutral,
}

/// <summary>Resultado medido, ou o motivo de não haver medição.</summary>
public sealed record MetricResult(
    string Key,
    string Name,
    string Unit,
    MetricDirection Direction,
    double? Mean,
    double StandardDeviation,
    int SampleCount,
    string? UnavailableReason)
{
    public static MetricResult From(
        string key, string name, string unit, MetricDirection direction, IReadOnlyCollection<double> samples, string unavailableReason)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count == 0)
        {
            return new MetricResult(key, name, unit, direction, null, 0, 0, unavailableReason);
        }

        var mean = samples.Average();
        var deviation = samples.Count > 1
            ? Math.Sqrt(samples.Sum(sample => (sample - mean) * (sample - mean)) / (samples.Count - 1))
            : 0;
        return new MetricResult(key, name, unit, direction, mean, deviation, samples.Count, null);
    }
}

public sealed record BenchmarkRun(
    Guid Id,
    DateTimeOffset StartedAt,
    TimeSpan Duration,
    string? ProcessName,
    IReadOnlyList<MetricResult> Metrics);

public enum ComparisonVerdict
{
    NotComparable,
    WithinVariation,
    Improved,
    Worsened,
    Changed,
}

public sealed record MetricComparison(MetricResult Before, MetricResult After, ComparisonVerdict Verdict)
{
    public double? Difference => After.Mean - Before.Mean;
}

public static class BenchmarkComparer
{
    /// <summary>Diferenças relativas abaixo deste valor são tratadas como ruído.</summary>
    public const double MinimumRelativeChange = 0.03;

    public static IReadOnlyList<MetricComparison> Compare(BenchmarkRun before, BenchmarkRun after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var sameProcess = before.ProcessName == after.ProcessName;
        return
        [
            .. from first in before.Metrics
               join second in after.Metrics on first.Key equals second.Key
               select new MetricComparison(first, second, sameProcess ? Judge(first, second) : ComparisonVerdict.NotComparable),
        ];
    }

    /// <summary>
    /// Só afirma mudança quando a diferença supera a oscilação observada nas duas medições
    /// (maior desvio padrão) e o mínimo relativo.
    /// </summary>
    private static ComparisonVerdict Judge(MetricResult before, MetricResult after)
    {
        if (before.Mean is not { } first || after.Mean is not { } second || before.SampleCount < 2 || after.SampleCount < 2)
        {
            return ComparisonVerdict.NotComparable;
        }

        var difference = second - first;
        var noise = Math.Max(before.StandardDeviation, after.StandardDeviation);
        if (Math.Abs(difference) <= noise || Math.Abs(difference) <= Math.Abs(first) * MinimumRelativeChange)
        {
            return ComparisonVerdict.WithinVariation;
        }

        return before.Direction switch
        {
            MetricDirection.Neutral => ComparisonVerdict.Changed,
            MetricDirection.HigherIsBetter => difference > 0 ? ComparisonVerdict.Improved : ComparisonVerdict.Worsened,
            _ => difference < 0 ? ComparisonVerdict.Improved : ComparisonVerdict.Worsened,
        };
    }
}
