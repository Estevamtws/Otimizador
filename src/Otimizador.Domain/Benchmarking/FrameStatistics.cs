namespace Otimizador.Domain.Benchmarking;

/// <summary>Métricas de quadros a partir dos instantes de apresentação, em milissegundos.</summary>
public sealed record FrameStatistics(
    IReadOnlyList<double> FpsPerSecond,
    IReadOnlyList<double> OnePercentLow,
    IReadOnlyList<double> FrameTimes)
{
    /// <summary>Menos quadros que isto não sustentam um 1% low.</summary>
    public const int MinimumFramesPerSegment = 100;

    private const int Segments = 5;

    public static FrameStatistics From(IReadOnlyList<double> presentTimes)
    {
        ArgumentNullException.ThrowIfNull(presentTimes);
        var ordered = presentTimes.Order().ToList();
        var frameTimes = ordered.Zip(ordered.Skip(1), (first, second) => second - first).Where(time => time > 0).ToList();
        if (frameTimes.Count == 0)
        {
            return new FrameStatistics([], [], []);
        }

        // Somente segundos completos, para que as bordas não reduzam o FPS artificialmente.
        var start = ordered[0];
        var seconds = (int)((ordered[^1] - start) / 1000);
        var fps = Enumerable.Range(0, seconds)
            .Select(second => (double)ordered.Count(time => time >= start + second * 1000 && time < start + (second + 1) * 1000))
            .ToList();

        var segmentSize = Math.Max(MinimumFramesPerSegment, frameTimes.Count / Segments);
        var lows = frameTimes.Chunk(segmentSize)
            .Where(segment => segment.Length >= MinimumFramesPerSegment)
            .Select(OnePercentLowFps)
            .ToList();
        return new FrameStatistics(fps, lows, frameTimes);
    }

    /// <summary>1% low: FPS equivalente à média do 1% de quadros mais lentos.</summary>
    private static double OnePercentLowFps(double[] frameTimes)
    {
        var count = Math.Max(1, frameTimes.Length / 100);
        return 1000 / frameTimes.OrderDescending().Take(count).Average();
    }
}
