using Otimizador.Infrastructure.Monitoring;

namespace Otimizador.UnitTests;

public class TemperatureSelectorTests
{
    [Fact]
    public void Prefere_o_sensor_indicado() =>
        Assert.Equal(60, TemperatureSelector.Select([new("CPU Core #1", 72), new("CPU Package", 60)], "Package"));

    [Fact]
    public void Sem_sensor_preferido_usa_o_maior() =>
        Assert.Equal(72, TemperatureSelector.Select([new("CPU Core #1", 72), new("CPU Core #2", 60)], "Package"));

    [Fact]
    public void Ignora_limites_e_margens() =>
        Assert.Equal(41, TemperatureSelector.Select(
            [new("Composite", 41), new("Warning Temperature", 83), new("Critical Temperature", 85), new("CPU Core #1 Distance to TjMax", 50)]));

    [Fact]
    public void Zero_ou_nulo_nao_e_medicao() =>
        Assert.Null(TemperatureSelector.Select([new("CPU Package", 0), new("CPU Core #1", null)], "Package"));
}
