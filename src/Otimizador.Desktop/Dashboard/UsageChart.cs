using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Otimizador.Desktop.Common;
using SkiaSharp;

namespace Otimizador.Desktop.Dashboard;

/// <summary>Configuração do gráfico de uso: uma série percentual ao longo do tempo.</summary>
public sealed class UsageChart
{
    /// <summary>Intervalos maiores (como suspensão do computador) aparecem como lacuna, sem linha ligando os pontos.</summary>
    public static readonly TimeSpan MaximumGap = TimeSpan.FromSeconds(15);

    // Mesmos valores de Themes/Colors.xaml.
    private static readonly SKColor Accent = new(0x35, 0xC4, 0x7F);
    private static readonly SKColor Grid = new(0x26, 0x33, 0x2D);
    private static readonly SKColor AxisText = new(0xA3, 0xB3, 0xAB);
    private static readonly SKColor Text = new(0xE8, 0xF0, 0xEC);
    private static readonly SKColor TooltipSurface = new(0x1A, 0x25, 0x20);

    private readonly LineSeries<DateTimePoint> _series = new()
    {
        Values = [],
        Stroke = new SolidColorPaint(Accent, 2),
        Fill = new SolidColorPaint(Accent.WithAlpha(0x1F)),
        GeometrySize = 0,
        GeometryStroke = null,
        GeometryFill = null,
        LineSmoothness = 0,
        YToolTipLabelFormatter = point => point.Model?.Value is { } value ? DisplayFormat.Percent(value) : DisplayFormat.Missing,
    };

    private readonly DateTimeAxis _timeAxis = new(TimeSpan.FromSeconds(1), date => date.ToString("HH:mm:ss", null))
    {
        LabelsPaint = new SolidColorPaint(AxisText),
        SeparatorsPaint = null,
        CrosshairPaint = new SolidColorPaint(AxisText, 1),
        TextSize = 12,
    };

    public UsageChart()
    {
        Series = [_series];
        XAxes = [_timeAxis];
    }

    public IReadOnlyList<ISeries> Series { get; }

    public IReadOnlyList<Axis> XAxes { get; }

    public IReadOnlyList<Axis> YAxes { get; } =
    [
        new Axis
        {
            MinLimit = 0,
            MaxLimit = 100,
            MinStep = 25,
            ForceStepToMin = true,
            Labeler = DisplayFormat.Percent,
            LabelsPaint = new SolidColorPaint(AxisText),
            SeparatorsPaint = new SolidColorPaint(Grid, 1),
            TextSize = 12,
        },
    ];

    public SolidColorPaint TooltipBackground { get; } = new(TooltipSurface);

    public SolidColorPaint TooltipText { get; } = new(Text);

    public void Update(string name, IReadOnlyList<DateTimePoint> points, DateTime end, TimeSpan window)
    {
        _series.Name = name;
        _series.Values = points;
        _timeAxis.MinLimit = (end - window).Ticks;
        _timeAxis.MaxLimit = end.Ticks;
        _timeAxis.MinStep = window.Ticks / 5d;
    }

    /// <summary>Converte leituras em pontos, inserindo uma quebra onde não houve coleta.</summary>
    public static IReadOnlyList<DateTimePoint> CreatePoints(IEnumerable<(DateTime Time, double? Value)> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var points = new List<DateTimePoint>();
        foreach (var (time, value) in samples)
        {
            if (points.Count > 0 && time - points[^1].DateTime > MaximumGap)
            {
                points.Add(new DateTimePoint(points[^1].DateTime.AddTicks(1), null));
            }

            points.Add(new DateTimePoint(time, value));
        }

        return points;
    }
}
