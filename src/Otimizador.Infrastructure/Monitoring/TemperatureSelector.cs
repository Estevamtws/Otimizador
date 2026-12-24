namespace Otimizador.Infrastructure.Monitoring;

internal readonly record struct TemperatureSensor(string Name, float? Value);

/// <summary>Escolhe a temperatura representativa entre os sensores expostos por um componente.</summary>
internal static class TemperatureSelector
{
    // Alguns sensores do tipo "temperatura" informam limites ou margens, e não a temperatura atual.
    private static readonly string[] NotCurrentTemperature = ["Distance", "Warning", "Critical", "Limit"];

    /// <param name="sensors">Sensores de temperatura do componente.</param>
    /// <param name="preferred">Nomes em ordem de preferência; sem correspondência, vale o maior valor.</param>
    public static double? Select(IEnumerable<TemperatureSensor> sensors, params ReadOnlySpan<string> preferred)
    {
        // Sem acesso ao hardware, a biblioteca pode retornar 0. Isso não é uma medição.
        var valid = sensors
            .Where(sensor => sensor.Value is > 0 and < 150)
            .Where(sensor => !NotCurrentTemperature.Any(
                term => sensor.Name.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        foreach (var name in preferred)
        {
            var matches = valid.Where(sensor => sensor.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count > 0)
            {
                return matches.Max(sensor => sensor.Value);
            }
        }

        return valid.Max(sensor => sensor.Value);
    }
}
