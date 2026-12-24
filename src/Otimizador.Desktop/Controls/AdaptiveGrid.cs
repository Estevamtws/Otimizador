using System.Windows;
using System.Windows.Controls;

namespace Otimizador.Desktop.Controls;

/// <summary>Distribui os itens em colunas iguais, reduzindo a quantidade quando falta largura.</summary>
public sealed class AdaptiveGrid : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(AdaptiveGrid),
        new FrameworkPropertyMetadata(220d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(AdaptiveGrid),
        new FrameworkPropertyMetadata(12d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinItemWidth
    {
        get => (double)GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>Usa apenas divisores da quantidade de itens, para não deixar uma linha incompleta.</summary>
    public static int GetColumns(double width, double minItemWidth, double spacing, int count)
    {
        if (count <= 1)
        {
            return 1;
        }

        if (double.IsInfinity(width))
        {
            return count;
        }

        var columns = Math.Clamp((int)((width + spacing) / (minItemWidth + spacing)), 1, count);
        while (count % columns != 0)
        {
            columns--;
        }

        return columns;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var count = InternalChildren.Count;
        if (count == 0)
        {
            return default;
        }

        var columns = GetColumns(availableSize.Width, MinItemWidth, Spacing, count);
        var itemWidth = double.IsInfinity(availableSize.Width)
            ? MinItemWidth
            : Math.Max(0, (availableSize.Width - Spacing * (columns - 1)) / columns);
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(itemWidth, double.PositiveInfinity));
        }

        var height = 0d;
        for (var start = 0; start < count; start += columns)
        {
            height += RowHeight(start, columns) + (start > 0 ? Spacing : 0);
        }

        return new Size(itemWidth * columns + Spacing * (columns - 1), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = InternalChildren.Count;
        var columns = GetColumns(finalSize.Width, MinItemWidth, Spacing, count);
        var itemWidth = Math.Max(0, (finalSize.Width - Spacing * (columns - 1)) / columns);
        var top = 0d;
        for (var start = 0; start < count; start += columns)
        {
            var height = RowHeight(start, columns);
            for (var index = start; index < Math.Min(start + columns, count); index++)
            {
                InternalChildren[index].Arrange(new Rect((index - start) * (itemWidth + Spacing), top, itemWidth, height));
            }

            top += height + Spacing;
        }

        return finalSize;
    }

    private double RowHeight(int start, int columns)
    {
        var height = 0d;
        for (var index = start; index < Math.Min(start + columns, InternalChildren.Count); index++)
        {
            height = Math.Max(height, InternalChildren[index].DesiredSize.Height);
        }

        return height;
    }
}
