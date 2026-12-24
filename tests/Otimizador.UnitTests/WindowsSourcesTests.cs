using Microsoft.Extensions.Logging.Abstractions;
using Otimizador.Infrastructure.Monitoring;

namespace Otimizador.UnitTests;

/// <summary>Integração com o Windows real. Somente leitura; verifica plausibilidade, não valores exatos.</summary>
[Trait("Categoria", "Integracao")]
public class WindowsSourcesTests
{
    [Fact]
    public async Task Contadores_de_cpu_e_disco_retornam_percentuais()
    {
        using var reader = new PerformanceCounterReader();
        await Task.Delay(TimeSpan.FromSeconds(1.1), TestContext.Current.CancellationToken);

        var readings = reader.Read();

        Assert.InRange(readings.CpuUsage.Value!.Value, 0, 100);
        Assert.InRange(readings.DiskActivity.Value!.Value, 0, 100);
        Assert.True(readings.DiskRead.Value >= 0);
    }

    [Fact]
    public void Memoria_em_uso_nao_passa_do_total()
    {
        var memory = new MemoryReader().Read();

        Assert.InRange(memory.UsedBytes, 1UL, memory.TotalBytes);
    }

    [Fact]
    public void Volume_do_sistema_esta_na_lista() =>
        Assert.Contains(new VolumeReader().Read(), volume => volume.Name == Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\'));

    [Fact]
    public void Wmi_identifica_o_sistema()
    {
        var info = new WindowsSystemInfoProvider(NullLogger<WindowsSystemInfoProvider>.Instance).GetSystemInfo();

        Assert.Contains("Windows", info.OperatingSystem, StringComparison.Ordinal);
        Assert.NotNull(info.Processor);
    }
}
