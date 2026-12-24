using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;
using Otimizador.Domain.Optimization;
using Otimizador.Infrastructure;
using Otimizador.Infrastructure.Benchmarking;
using Otimizador.Infrastructure.Execution;
using Otimizador.Infrastructure.Monitoring;
using Otimizador.Infrastructure.Optimization;
using Otimizador.Infrastructure.Security;

namespace Otimizador.UnitTests.Optimization;

/// <summary>
/// Leituras no Windows real. Nenhum teste aplica uma operação ao computador; a única escrita é a prioridade
/// de um processo criado pelo próprio teste.
/// </summary>
[Trait("Categoria", "Integracao")]
public sealed class WindowsOperationsTests : IDisposable
{
    private readonly ServiceProvider _provider = new ServiceCollection()
        .AddLogging().AddSingleton(TimeProvider.System)
        .AddOperationCatalog(Path.Combine(Path.GetTempPath(), "otimizador-inexistente")).BuildServiceProvider();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _provider.Dispose();

    [Fact]
    public async Task Previa_le_o_estado_real_de_todas_as_operacoes()
    {
        var context = new OperationContext(Environment.OSVersion.Version.Build, false);
        var failures = new List<string>();
        foreach (var operation in _provider.GetRequiredService<IOperationCatalog>().Operations
            .Where(operation => operation.Descriptor.Id != OperationIds.ProcessPriority))
        {
            if (operation.CheckPrerequisites(context) is { IsMet: false } blocked)
            {
                TestContext.Current.TestOutputHelper?.WriteLine($"{operation.Descriptor.Id}: bloqueada, {blocked.Reason}");
                continue;
            }

            try
            {
                var preview = await operation.PreviewAsync(context, Token);
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"{operation.Descriptor.Id}: {string.Join("; ", preview.Changes)} aplicada={preview.IsAlreadyApplied}");
            }
            catch (Exception exception)
            {
                failures.Add($"{operation.Descriptor.Id}: {exception.Message}");
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public async Task Prioridade_e_alterada_e_restaurada_em_processo_do_teste()
    {
        using var process = Process.Start(new ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 20 127.0.0.1")
        { CreateNoWindow = true, RedirectStandardOutput = true })!;
        try
        {
            var operation = _provider.GetRequiredService<IOperationCatalog>().Find(OperationIds.ProcessPriority);
            var context = new OperationContext(26100, false, process.Id);
            // Diferente do padrão, para provar que o valor lido é o que volta, e não "Normal" fixo.
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
            Assert.False(operation.CheckPrerequisites(context).IsMet); // programa do Windows
            var preview = await operation.PreviewAsync(context, Token);

            await operation.ApplyAsync(context, preview.OriginalState, new RecordingOutput(), Token);
            Assert.True((await operation.ValidateAsync(context, preview.OriginalState, Token)).IsValid);
            await operation.RollbackAsync(preview.OriginalState, new RecordingOutput(), Token);

            process.Refresh();
            Assert.Equal(ProcessPriorityClass.BelowNormal, process.PriorityClass);
        }
        finally
        {
            process.Kill();
        }
    }

    [Fact]
    public async Task Executor_transmite_saida_e_codigo()
    {
        var output = new RecordingOutput();

        var exitCode = await new CommandExecutor().RunAsync(new CommandRequest("whoami", []), output, Token);

        Assert.Equal(0, exitCode);
        Assert.Contains(output.Lines, line => line.Kind == OutputKind.Standard && line.Text.Contains('\\', StringComparison.Ordinal));
    }

    [Fact]
    public async Task Executor_preserva_acentos_de_cada_ferramenta()
    {
        var output = new RecordingOutput();
        await new CommandExecutor().RunAsync(new CommandRequest("netsh", ["int", "tcp", "show", "global"]), output, Token);
        await new CommandExecutor().RunAsync(new CommandRequest("ipconfig", ["/all"]), output, Token);
        await new CommandExecutor().RunAsync(new CommandRequest("powercfg", ["/list"]), output, Token);

        // Caracteres de desenho de caixa só aparecem quando a codificação foi trocada.
        Assert.DoesNotContain(output.Lines, line => line.Text.Any(character => character is >= '\u2500' and <= '\u259F' or '\uFFFD'));
        Assert.Equal("ação", CommandExecutor.Decode("ação"u8));
    }

    [Fact]
    public async Task Executor_cancela_e_respeita_o_limite_de_tempo()
    {
        var request = new CommandRequest("ping", ["-n", "30", "127.0.0.1"]);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        source.CancelAfter(500);
        var watch = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CommandExecutor().RunAsync(request, new RecordingOutput(), source.Token));
        await Assert.ThrowsAsync<TimeoutException>(() => new CommandExecutor()
            .RunAsync(request with { Timeout = TimeSpan.FromMilliseconds(500) }, new RecordingOutput(), Token));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData("servicos")]
    [InlineData("volumes")]
    [InlineData("netsh tcp")]
    public async Task Comando_do_terminal_funciona(string line)
    {
        var output = new RecordingOutput();
        var command = new TerminalCommandParser(TerminalCommands.All).Parse(line)!;

        await TerminalService.RunAsync(command, new CommandExecutor(), output, Token);

        Assert.DoesNotContain(output.Lines, item => item.Kind == OutputKind.Error);
        Assert.True(output.Lines.Count > 2);
    }

    [Fact]
    public async Task Auditoria_le_o_sistema_e_nunca_aprova_sem_evidencia()
    {
        var findings = await new SecurityAuditor(NullLogger<SecurityAuditor>.Instance).AuditAsync(Token);

        Assert.Equal(12, findings.Count);
        Assert.All(findings, finding => Assert.False(string.IsNullOrWhiteSpace(finding.Evidence)));
        var failed = findings.Where(finding => finding.Evidence.StartsWith("Sem leitura", StringComparison.Ordinal))
            .Select(finding => $"{finding.Title}: {finding.Evidence}");
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join('\n', findings.Select(finding => $"{finding.Status} {finding.Title}: {finding.Evidence}")));
        Assert.Empty(failed);
    }

    [Fact]
    public async Task Sonda_de_recursos_le_valores_plausiveis()
    {
        using var probe = new ResourceProbeFactory(new MemoryReader()).Create();
        await Task.Delay(TimeSpan.FromSeconds(1.1), Token);

        var sample = probe.Read();

        Assert.InRange(sample.Cpu!.Value, 0, 100);
        Assert.InRange(sample.Memory!.Value, 1, 100);
    }
}
