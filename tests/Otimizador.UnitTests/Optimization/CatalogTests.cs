using Microsoft.Extensions.DependencyInjection;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;
using Otimizador.Domain.Optimization;
using Otimizador.Infrastructure;
using Otimizador.Infrastructure.Execution;
using Otimizador.Infrastructure.Optimization;

namespace Otimizador.UnitTests.Optimization;

public sealed class CatalogTests : IDisposable
{
    private readonly ServiceProvider _provider = new ServiceCollection()
        .AddLogging().AddSingleton(TimeProvider.System)
        .AddOperationCatalog(Path.Combine(Path.GetTempPath(), "otimizador-inexistente")).BuildServiceProvider();

    private IOperationCatalog Catalog => _provider.GetRequiredService<IOperationCatalog>();

    public void Dispose() => _provider.Dispose();

    [Fact]
    public void Toda_operacao_tem_ficha_completa_e_identificador_unico()
    {
        var descriptors = Catalog.Operations.Select(operation => operation.Descriptor).ToList();

        Assert.Equal(descriptors.Count, descriptors.DistinctBy(descriptor => descriptor.Id).Count());
        Assert.All(descriptors, descriptor =>
        {
            Assert.All(
                [descriptor.Title, descriptor.TechnicalDescription, descriptor.Justification, descriptor.RiskDescription, descriptor.ExecutionMethod],
                text => Assert.False(string.IsNullOrWhiteSpace(text)));
            Assert.Equal("https", descriptor.Reference.Scheme);
            Assert.True(descriptor.Compatibility.MinimumBuild >= 19045);
        });
    }

    [Fact]
    public void Perfis_automaticos_citam_so_o_catalogo_e_nenhuma_operacao_de_risco_alto()
    {
        foreach (var profile in OptimizationProfiles.All)
        {
            Assert.All(profile.OperationIds, id => Assert.NotEqual(RiskLevel.High, Catalog.Find(id).Descriptor.Risk));
        }

        Assert.Equal(5, OptimizationProfiles.All.Count);
        Assert.Throws<KeyNotFoundException>(() => Catalog.Find("format c:"));
    }

    [Fact]
    public void Perfil_seguro_so_tem_risco_baixo() =>
        Assert.All(OptimizationProfiles.All[0].OperationIds, id => Assert.Equal(RiskLevel.Low, Catalog.Find(id).Descriptor.Risk));

    [Fact]
    public void Operacoes_irreversiveis_que_alteram_o_sistema_exigem_confirmacao() =>
        Assert.All(
            Catalog.Operations.Select(operation => operation.Descriptor).Where(descriptor => !descriptor.IsReversible && !descriptor.IsReadOnly),
            descriptor => Assert.True(descriptor.RequiresAcknowledgement));

    [Fact]
    public void Chave_do_usuario_nunca_e_alterada_com_elevacao()
    {
        Assert.False(Catalog.Find(OperationIds.BackgroundRecording).Descriptor.RequiresAdministrator);
        Assert.False(Catalog.Find(OperationIds.AutoPlay).Descriptor.RequiresAdministrator);
        Assert.Equal(
            [RegistryManager.BackgroundRecording, RegistryManager.AutoPlay],
            RegistryManager.Targets.Where(target => target.Hive == Microsoft.Win32.RegistryHive.CurrentUser));
    }

    [Fact]
    public async Task Firewall_nao_pode_ser_desligado() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => FirewallManager.Profile(FirewallProfile.Public)
            .WriteAsync("0", new RecordingOutput(), TestContext.Current.CancellationToken));

    [Fact]
    public async Task Registro_recusa_valor_fora_da_lista_sem_escrever() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => RegistryManager.Access(RegistryManager.AutoPlay)
            .WriteAsync("7", new RecordingOutput(), TestContext.Current.CancellationToken));

    [Fact]
    public void Valor_ausente_so_conta_como_aplicado_quando_o_padrao_e_conhecido()
    {
        Assert.True(RegistryManager.Access(RegistryManager.BackgroundRecording).IsEquivalent(null, "0"));
        Assert.False(RegistryManager.Access(RegistryManager.InsecureGuestLogon).IsEquivalent(null, "0"));
    }

    [Fact]
    public void Servico_essencial_e_recusado() =>
        Assert.ThrowsAny<Exception>(() => WindowsServiceManager.StartType("WinDefend"));

    [Theory]
    [InlineData("ping servidor.local")]
    [InlineData("PING 192.168.0.1")]
    [InlineData("  ipconfig   /all ")]
    [InlineData("ping fe80::1")]
    public void Terminal_aceita_comandos_da_lista(string line) =>
        Assert.NotNull(new TerminalCommandParser(TerminalCommands.All).Parse(line));

    [Theory]
    [InlineData("")]
    [InlineData("format c:")]
    [InlineData("ping -t")]
    [InlineData("ping /t")]
    [InlineData("ping a&calc")]
    [InlineData("ping a|b")]
    [InlineData("ping a;b")]
    [InlineData("ping \"a b\"")]
    [InlineData("ping $(calc)")]
    [InlineData("ping a\nb")]
    [InlineData("ipconfig /all & calc")]
    [InlineData("ipconfig /release")]
    [InlineData("sfc /scannow")]
    [InlineData("powershell -Command calc")]
    public void Terminal_recusa_o_que_nao_esta_na_lista(string line) =>
        Assert.Null(new TerminalCommandParser(TerminalCommands.All).Parse(line));

    [Fact]
    public async Task Executor_recusa_ferramenta_fora_da_lista() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => new CommandExecutor()
            .RunAsync(new CommandRequest("cmd", ["/c", "dir"]), new RecordingOutput(), TestContext.Current.CancellationToken));
}
