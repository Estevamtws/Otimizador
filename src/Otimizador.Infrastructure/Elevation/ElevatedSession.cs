using System.Diagnostics;
using Otimizador.Application.Optimization;
using Otimizador.Domain.Optimization;

namespace Otimizador.Infrastructure.Elevation;

/// <summary>Lado não elevado do canal. Um pedido por vez.</summary>
internal sealed class ElevatedSession : IElevatedSession
{
    private readonly Stream _stream;
    private readonly Process? _process;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    private readonly SemaphoreSlim _requests = new(1, 1);
    private readonly Lock _writing = new();

    public ElevatedSession(Stream stream, Process? process)
    {
        _stream = stream;
        _process = process;
        _reader = new StreamReader(stream, leaveOpen: true);
        _writer = new StreamWriter(stream, leaveOpen: true) { AutoFlush = true };
    }

    public Task ApplyAsync(
        string operationId, OperationContext context, string originalState, IOperationOutput output, CancellationToken cancellationToken) =>
        SendAsync(new WorkerRequest(WorkerAction.Apply) { OperationId = operationId, OriginalState = originalState }, output, cancellationToken);

    public Task RollbackAsync(
        string operationId, string originalState, IOperationOutput output, CancellationToken cancellationToken) =>
        SendAsync(new WorkerRequest(WorkerAction.Rollback) { OperationId = operationId, OriginalState = originalState }, output, cancellationToken);

    public Task RunTerminalCommandAsync(string commandLine, IOperationOutput output, CancellationToken cancellationToken) =>
        SendAsync(new WorkerRequest(WorkerAction.TerminalCommand) { CommandLine = commandLine }, output, cancellationToken);

    public async Task<IReadOnlyList<double>> CaptureFramesAsync(
        int processId, TimeSpan duration, CancellationToken cancellationToken)
    {
        var request = new WorkerRequest(WorkerAction.CaptureFrames) { ProcessId = processId, Seconds = duration.TotalSeconds };
        var result = await SendAsync(request, null, cancellationToken).ConfigureAwait(false);
        return result.Frames ?? [];
    }

    public async ValueTask DisposeAsync()
    {
        // Fechar o canal faz o processo elevado terminar sozinho.
        await _stream.DisposeAsync().ConfigureAwait(false);
        _reader.Dispose();
        _requests.Dispose();
        _process?.Dispose();
    }

    private async Task<WorkerMessage> SendAsync(WorkerRequest request, IOperationOutput? output, CancellationToken cancellationToken)
    {
        await _requests.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Write(request);
            await using var registration = cancellationToken.Register(() => Write(new WorkerRequest(WorkerAction.Cancel)));

            // Mesmo cancelado, espera a confirmação: só então é seguro iniciar o rollback.
            while (await _reader.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } line)
            {
                var message = ElevationProtocol.Deserialize<WorkerMessage>(line);
                if (!message.IsResult)
                {
                    output?.Write(message.Output, message.Text ?? string.Empty);
                    continue;
                }

                return message.IsCancelled ? throw new OperationCanceledException(cancellationToken)
                    : message.Error is { } error ? throw new InvalidOperationException(error)
                    : message;
            }

            throw new IOException("O processo elevado foi encerrado antes de concluir.");
        }
        finally
        {
            _requests.Release();
        }
    }

    private void Write(WorkerRequest request)
    {
        lock (_writing)
        {
            _writer.WriteLine(ElevationProtocol.Serialize(request));
        }
    }
}
