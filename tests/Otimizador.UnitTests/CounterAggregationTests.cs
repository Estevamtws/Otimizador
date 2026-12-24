using Otimizador.Infrastructure.Monitoring;

namespace Otimizador.UnitTests;

public class CounterAggregationTests
{
    [Fact]
    public void Gpu_soma_processos_por_mecanismo_e_usa_o_mais_ocupado()
    {
        CounterSample[] samples =
        [
            new("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 20),
            new("pid_2_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 15),
            new("pid_1_luid_0x0_0x1_phys_0_eng_1_engtype_VideoDecode", 30),
            new("pid_1_luid_0x0_0x2_phys_0_eng_0_engtype_3D", 5),
        ];

        Assert.Equal(35, CounterAggregation.BusiestGpuEngine(samples).Value);
    }

    [Fact]
    public void Disco_usa_o_mais_ocupado_e_ignora_o_total() =>
        Assert.Equal(70, CounterAggregation.BusiestDisk([new("0 C:", 30), new("1 D:", 100), new("_Total", 10)]).Value);

    [Fact]
    public void Soma_nao_conta_o_total_em_dobro() =>
        Assert.Equal(300, CounterAggregation.Sum([new("0 C:", 100), new("1 D:", 200), new("_Total", 300)]).Value);

    [Fact]
    public void Sem_amostras_as_leituras_ficam_indisponiveis()
    {
        Assert.False(CounterAggregation.CpuUsage([]).IsAvailable);
        Assert.False(CounterAggregation.BusiestGpuEngine([]).IsAvailable);
        Assert.False(CounterAggregation.BusiestDisk([]).IsAvailable);
        Assert.False(CounterAggregation.Sum([]).IsAvailable);
    }
}
