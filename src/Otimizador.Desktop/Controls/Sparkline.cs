using System.Windows;
using System.Windows.Media;

namespace Otimizador.Desktop.Controls;

/// <summary>Linha de tendência compacta em escala fixa de 0 a 100. Valores nulos interrompem a linha.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double?>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double?>? Values
    {
        get => (IReadOnlyList<double?>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (Values is not { Count: > 1 } values)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var step = ActualWidth / (values.Count - 1);
            var drawing = false;
            for (var index = 0; index < values.Count; index++)
            {
                if (values[index] is not { } value)
                {
                    drawing = false;
                    continue;
                }

                var point = new Point(index * step, 1 + (ActualHeight - 2) * (1 - Math.Clamp(value, 0, 100) / 100));
                if (drawing)
                {
                    context.LineTo(point, isStroked: true, isSmoothJoin: true);
                }
                else
                {
                    context.BeginFigure(point, isFilled: false, isClosed: false);
                    drawing = true;
                }
            }
        }

        geometry.Freeze();
        drawingContext.DrawGeometry(null, new Pen(Stroke, 1.5) { LineJoin = PenLineJoin.Round }, geometry);
    }
}
