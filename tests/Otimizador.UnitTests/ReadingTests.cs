using Otimizador.Domain.Monitoring;

namespace Otimizador.UnitTests;

public class ReadingTests
{
    [Theory]
    [InlineData(-3, 0)]
    [InlineData(42.5, 42.5)]
    [InlineData(130, 100)]
    public void Percent_limita_ao_intervalo_valido(double value, double expected) =>
        Assert.Equal(expected, Reading.Percent(value).Value);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Valor_nao_finito_vira_leitura_indisponivel(double value)
    {
        Assert.False(Reading.Of(value).IsAvailable);
        Assert.False(Reading.Percent(value).IsAvailable);
    }

    [Fact]
    public void Leitura_padrao_nao_se_passa_por_zero()
    {
        var reading = default(Reading);

        Assert.Null(reading.Value);
        Assert.NotNull(reading.UnavailableReason);
    }
}
