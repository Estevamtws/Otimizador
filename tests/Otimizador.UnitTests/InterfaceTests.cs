using System.Globalization;
using System.Text.RegularExpressions;
using Otimizador.Desktop.Common;
using Otimizador.Desktop.Controls;

namespace Otimizador.UnitTests;

public partial class InterfaceTests
{
    [Theory]
    [InlineData(1200, 4)]
    [InlineData(700, 2)]
    [InlineData(300, 1)]
    [InlineData(0, 1)]
    public void Cards_reduzem_colunas_sem_deixar_linha_incompleta(double width, int expected) =>
        Assert.Equal(expected, AdaptiveGrid.GetColumns(width, minItemWidth: 215, spacing: 12, count: 4));

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1536, "1,5 KB")]
    [InlineData(512d * 1024 * 1024 * 1024, "512 GB")]
    public void Bytes_usa_unidade_adequada(double bytes, string expected) =>
        Assert.Equal(expected, DisplayFormat.Bytes(bytes));

    /// <summary>WCAG 2.2: 4,5:1 para texto e 3:1 para ícones e linhas do gráfico.</summary>
    [Theory]
    [InlineData("TextColor", 4.5)]
    [InlineData("SecondaryTextColor", 4.5)]
    [InlineData("AccentColor", 3)]
    public void Cores_tem_contraste_sobre_os_cards(string color, double minimum) =>
        Assert.True(Contrast(ReadColor(color), ReadColor("SurfaceColor")) >= minimum);

    private static double[] ReadColor(string key)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "Otimizador.slnx")))
        {
            directory = directory.Parent;
        }

        var xaml = File.ReadAllText(Path.Combine(directory.FullName, "src", "Otimizador.Desktop", "Themes", "Colors.xaml"));
        var hex = ColorDefinition().Matches(xaml).Single(match => match.Groups[1].Value == key).Groups[2].Value;
        return [.. Enumerable.Range(0, 3).Select(index =>
            int.Parse(hex.AsSpan(index * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d)];
    }

    private static double Contrast(double[] first, double[] second)
    {
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(double[] rgb)
    {
        var linear = rgb.Select(channel => channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4)).ToArray();
        return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2];
    }

    [GeneratedRegex("""<Color x:Key="(\w+)">#([0-9A-F]{6})</Color>""")]
    private static partial Regex ColorDefinition();
}
