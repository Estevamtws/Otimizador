using System.Globalization;
using Otimizador.Domain.Monitoring;

namespace Otimizador.Desktop.Common;

/// <summary>Formatação de medidas. Leituras ausentes viram travessão, nunca zero.</summary>
public static class DisplayFormat
{
    public const string Missing = "—";

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    public static string Percent(double value) => value.ToString("0", Culture) + "%";

    public static string Percent(Reading reading) => reading.Value is { } value ? Percent(value) : Missing;

    /// <summary>Usa base 1024 com os rótulos do Windows (KB, MB, GB).</summary>
    public static string Bytes(double bytes)
    {
        var unit = 0;
        while (Math.Abs(bytes) >= 1024 && unit < Units.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }

        return bytes.ToString(unit == 0 || bytes >= 100 ? "0" : "0.0", Culture) + " " + Units[unit];
    }

    public static string BytesPerSecond(Reading reading) =>
        reading.Value is { } value ? Bytes(value) + "/s" : Missing;

    public static string Temperature(Reading reading) => reading.Value is { } value
        ? $"Temperatura: {value.ToString("0", Culture)} °C"
        : $"Temperatura indisponível: {reading.UnavailableReason}";
}
