using CommunityToolkit.Mvvm.ComponentModel;
using Otimizador.Desktop.Common;
using Otimizador.Domain.Monitoring;

namespace Otimizador.Desktop.Dashboard;

public enum MetricKind
{
    Cpu,
    Gpu,
    Memory,
    Storage,
}

/// <summary>Card de um componente. A seleção define qual histórico o gráfico principal mostra.</summary>
public sealed partial class MetricCardViewModel(MetricKind kind, string title, string glyph) : ObservableObject
{
    private const int SparklinePoints = 60;

    public MetricKind Kind { get; } = kind;

    public string Title { get; } = title;

    public string Glyph { get; } = glyph;

    /// <summary>Nome do hardware, quando identificado.</summary>
    public string? HardwareName { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _valueText = DisplayFormat.Missing;

    [ObservableProperty]
    private string _detail = "Aguardando leitura";

    [ObservableProperty]
    private string? _temperature;

    [ObservableProperty]
    private IReadOnlyList<double?> _trend = [];

    public string AccessibleName => $"{Title}: {ValueText}";

    public Reading GetUsage(SystemSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return Kind switch
        {
            MetricKind.Cpu => snapshot.Cpu.UsagePercent,
            MetricKind.Gpu => snapshot.Gpu.UsagePercent,
            MetricKind.Memory => snapshot.Memory.UsagePercent,
            MetricKind.Storage => snapshot.Storage.ActivityPercent,
            _ => throw new InvalidOperationException($"Métrica desconhecida: {Kind}"),
        };
    }

    public void Update(IReadOnlyList<SystemSnapshot> history)
    {
        ArgumentNullException.ThrowIfNull(history);
        var current = history[^1];
        var usage = GetUsage(current);
        ValueText = DisplayFormat.Percent(usage);
        Detail = usage.UnavailableReason ?? Describe(current);
        Temperature = Kind switch
        {
            MetricKind.Cpu => DisplayFormat.Temperature(current.Cpu.TemperatureCelsius),
            MetricKind.Gpu => DisplayFormat.Temperature(current.Gpu.TemperatureCelsius),
            MetricKind.Storage => DisplayFormat.Temperature(current.Storage.TemperatureCelsius),
            _ => null,
        };
        Trend = [.. history.TakeLast(SparklinePoints).Select(snapshot => GetUsage(snapshot).Value)];
    }

    private string Describe(SystemSnapshot current) => Kind switch
    {
        MetricKind.Memory =>
            $"{DisplayFormat.Bytes(current.Memory.UsedBytes)} de {DisplayFormat.Bytes(current.Memory.TotalBytes)} em uso",
        MetricKind.Storage =>
            $"Leitura {DisplayFormat.BytesPerSecond(current.Storage.ReadBytesPerSecond)}, " +
            $"gravação {DisplayFormat.BytesPerSecond(current.Storage.WriteBytesPerSecond)}",
        _ => HardwareName ?? "Modelo não identificado",
    };
}
