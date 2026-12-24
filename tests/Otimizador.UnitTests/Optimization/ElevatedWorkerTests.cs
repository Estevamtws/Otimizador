using System.IO.Pipes;
using NSubstitute;
using Otimizador.Application.Benchmarking;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;
using Otimizador.Domain.Optimization;
using Otimizador.Infrastructure.Elevation;
using Otimizador.Infrastructure.Execution;

namespace Otimizador.UnitTests.Optimization;

/// <summary>Os dois lados do canal no mesmo processo, sem elevação real.</summary>
public sealed class ElevatedWorkerTests : IAsyncLifetime
{
    private static readonly OperationContext Context = new(26100, false);

    private readonly FakeSetting _setting = new("0");
    private readonly ICommandExecutor _executor = Substitute.For<ICommandExecutor>();
    private readonly IFrameTracer _frames = Substitute.For<IFrameTracer>();
    private readonly IWindowsEnvironment _environment = Substitute.For<IWindowsEnvironment>();
    private readonly RecordingOutput _output = new();
    private readonly NamedPipeServerStream _server;
    private readonly NamedPipeClientStream _client;
    private ElevatedSession _session = null!;
    private Task _worker = Task.CompletedTask;

    public ElevatedWorkerTests()
    {
        var name = ElevationProtocol.CreatePipeName();
        _server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        _client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        _environment.Build.Returns(26100);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_server.WaitForConnectionAsync(Token), _client.ConnectAsync(Token));
        var catalog = new FakeCatalog(
            Descriptors.Setting("admin", _setting, administrator: true, organization: true), Descriptors.Setting("usuario", _setting));
        var worker = new ElevatedWorker(catalog, new TerminalCommandParser(TerminalCommands.All), _executor, _frames, _environment);
        _worker = worker.RunAsync(_client, CancellationToken.None);
        _session = new ElevatedSession(_server, null);
    }

    public async ValueTask DisposeAsync()
    {
        await _session.DisposeAsync();

        // Fechar o canal precisa encerrar o processo elevado.
        await _worker.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await _client.DisposeAsync();
    }

    [Fact]
    public async Task Aplica_e_desfaz_operacao_do_catalogo_com_saida()
    {
        await _session.ApplyAsync("admin", Context, """{"valor":"0"}""", _output, Token);
        Assert.Equal("1", _setting.Value);
        Assert.Contains(_output.Lines, line => line.Kind == OutputKind.Standard);

        await _session.RollbackAsync("admin", """{"valor":"0"}""", _output, Token);
        Assert.Equal("0", _setting.Value);
    }

    [Theory]
    [InlineData("usuario")]
    [InlineData("inexistente")]
    public async Task Recusa_operacao_sem_privilegio_ou_fora_do_catalogo(string id)
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _session.ApplyAsync(id, Context, "{}", _output, Token));
        Assert.Equal(0, _setting.Writes);
    }

    [Fact]
    public async Task Refaz_a_verificacao_de_computador_gerenciado()
    {
        _environment.IsOrganizationManaged.Returns(true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _session.ApplyAsync("admin", Context, "{}", _output, Token));

        Assert.Equal(0, _setting.Writes);
    }

    [Fact]
    public async Task Recusa_comando_de_terminal_fora_da_lista()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _session.RunTerminalCommandAsync("format c:", _output, Token));
        Assert.Empty(_executor.ReceivedCalls());
    }

    [Fact]
    public async Task Cancelamento_atravessa_o_canal()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _executor.RunAsync(Arg.Any<CommandRequest>(), Arg.Any<IOperationOutput>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            await source.CancelAsync();
            await Task.Delay(Timeout.Infinite, call.ArgAt<CancellationToken>(2));
            return 0;
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _session.RunTerminalCommandAsync("sfc /verifyonly", _output, source.Token));

        // O canal continua utilizável.
        await _session.ApplyAsync("admin", Context, "{}", _output, Token);
        Assert.Equal("1", _setting.Value);
    }

    [Fact]
    public async Task Devolve_os_quadros_capturados()
    {
        _frames.CaptureAsync(42, TimeSpan.FromSeconds(5), Arg.Any<CancellationToken>()).Returns([1.5, 18.2]);

        Assert.Equal([1.5, 18.2], await _session.CaptureFramesAsync(42, TimeSpan.FromSeconds(5), Token));
    }

    [Fact]
    public void Argumentos_do_modo_elevado_sao_validados()
    {
        Assert.True(ElevatedWorker.TryGetPipeName(["--elevated-worker", ElevationProtocol.CreatePipeName()], out _));
        Assert.False(ElevatedWorker.TryGetPipeName(["--elevated-worker", @"..\outro"], out _));
        Assert.False(ElevatedWorker.TryGetPipeName([], out _));
    }
}
