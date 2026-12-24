using Otimizador.Domain.Health;
using Otimizador.Domain.Monitoring;

namespace Otimizador.UnitTests;

public class HealthEvaluatorTests
{
    [Fact]
    public void Sem_historico_o_estado_e_desconhecido() =>
        Assert.Equal(HealthStatus.Unknown, HealthEvaluator.Evaluate([]).Status);

    [Fact]
    public void Leituras_normais_resultam_em_estado_saudavel()
    {
        var report = HealthEvaluator.Evaluate([TestData.Snapshot()]);

        Assert.Equal(HealthStatus.Healthy, report.Status);
        Assert.Empty(report.Findings);
        Assert.Empty(report.NotEvaluated);
    }

    [Theory]
    [InlineData(84.9, HealthStatus.Healthy)]
    [InlineData(85, HealthStatus.Warning)]
    [InlineData(95, HealthStatus.Critical)]
    public void Memoria_respeita_os_limites(double usage, HealthStatus expected) =>
        Assert.Equal(expected, HealthEvaluator.Evaluate([TestData.Snapshot(memory: Reading.Percent(usage))]).Status);

    [Theory]
    [InlineData(10, HealthStatus.Healthy)]
    [InlineData(9.9, HealthStatus.Warning)]
    [InlineData(4.9, HealthStatus.Critical)]
    public void Espaco_livre_respeita_os_limites(double free, HealthStatus expected) =>
        Assert.Equal(expected, HealthEvaluator.Evaluate([TestData.Snapshot(volumeFreePercent: free)]).Status);

    [Fact]
    public void Leitura_ausente_e_informada_e_nao_conta_como_normal()
    {
        var report = HealthEvaluator.Evaluate([TestData.Snapshot(cpuTemperature: TestData.Missing)]);

        Assert.Equal(HealthStatus.Healthy, report.Status);
        Assert.Equal(["temperatura da CPU"], report.NotEvaluated);
    }

    [Fact]
    public void Sem_nenhuma_leitura_o_estado_e_desconhecido()
    {
        var missing = TestData.Missing;
        var snapshot = new SystemSnapshot(TestData.Now, new(missing, missing), new(missing, missing),
            new(missing, 0, 0), new(missing, missing, missing, missing, []));

        Assert.Equal(HealthStatus.Unknown, HealthEvaluator.Evaluate([snapshot]).Status);
    }

    [Fact]
    public void Pico_curto_de_cpu_nao_gera_alerta()
    {
        var history = CpuHistory(seconds: 30, usage: 100);

        Assert.Equal(HealthStatus.Healthy, HealthEvaluator.Evaluate(history).Status);
    }

    [Fact]
    public void Cpu_alta_por_um_minuto_gera_alerta()
    {
        var report = HealthEvaluator.Evaluate(CpuHistory(seconds: 61, usage: 95));

        Assert.Equal(HealthStatus.Warning, report.Status);
        Assert.Contains("95%", Assert.Single(report.Findings).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Alertas_vem_do_mais_grave_para_o_menos_grave()
    {
        var report = HealthEvaluator.Evaluate([TestData.Snapshot(memory: Reading.Percent(90), volumeFreePercent: 2)]);

        Assert.Equal([HealthStatus.Critical, HealthStatus.Warning], report.Findings.Select(finding => finding.Status));
    }

    private static List<SystemSnapshot> CpuHistory(int seconds, double usage) =>
        [.. Enumerable.Range(0, seconds + 1).Select(second =>
            TestData.Snapshot(TestData.Now.AddSeconds(second), cpu: Reading.Percent(usage)))];
}
