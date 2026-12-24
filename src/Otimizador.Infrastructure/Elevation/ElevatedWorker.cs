using System.IO.Pipes;
using Otimizador.Application.Benchmarking;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;
using Otimizador.Domain.Optimization;

namespace Otimizador.Infrastructure.Elevation;

/// <summary>
/// Lado elevado do canal. Refaz por conta própria todas as verificações, porque quem envia o pedido
/// roda sem privilégios e não é confiável.
/// </summary>
public sealed class ElevatedWorker(
    IOperationCatalog catalog,
    TerminalCommandParser parser,
    ICommandExecutor executor,
    IFrameTracer frames,
    IWindowsEnvironment environment)
{
    private const double MaximumCaptureSeconds = 300;

    /// <summary>Indica se os argumentos pedem o modo elevado, e com qual canal.</summary>
    public static bool TryGetPipeName(IReadOnlyList<string> arguments, out string pipeName)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        pipeName = arguments is [ElevationProtocol.WorkerArgument, var name] && ElevationProtocol.IsPipeName(name) ? name : string.Empty;
        return pipeName.Length > 0;
    }

    public async Task RunAsync(string pipeName, CancellationToken cancellationToken)
    {
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
        await RunAsync(pipe, cancellationToken).ConfigureAwait(false);
    }

    internal async Task RunAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        await using var channel = new Channel(stream);
        var running = Task.CompletedTask;
        CancellationTokenSource? current = null;
        try
        {
            while (await ReadLineAsync(reader, cancellationToken).ConfigureAwait(false) is { } line)
            {
                var request = ElevationProtocol.Deserialize<WorkerRequest>(line);
                if (request.Action == WorkerAction.Cancel)
                {
                    if (current is not null)
                    {
                        await current.CancelAsync().ConfigureAwait(false);
                    }

                    continue;
                }

                await running.ConfigureAwait(false);
                current?.Dispose();
                current = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                running = HandleAsync(request, channel, current.Token);
            }
        }
        finally
        {
            // Canal fechado: interrompe o que estiver em andamento e encerra.
            if (current is not null)
            {
                await current.CancelAsync().ConfigureAwait(false);
            }

            await running.ConfigureAwait(false);
            current?.Dispose();
        }
    }

    private static async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        try
        {
            return await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private async Task HandleAsync(WorkerRequest request, Channel channel, CancellationToken cancellationToken)
    {
        await Task.Yield();
        WorkerMessage result;
        try
        {
            result = new WorkerMessage { IsResult = true, Frames = await ExecuteAsync(request, channel, cancellationToken).ConfigureAwait(false) };
        }
        catch (OperationCanceledException)
        {
            result = new WorkerMessage { IsResult = true, IsCancelled = true };
        }
#pragma warning disable CA1031 // Toda falha volta ao aplicativo, que registra e aciona o rollback.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            result = new WorkerMessage { IsResult = true, Error = exception.Message };
        }

        channel.Send(result);
    }

    private async Task<IReadOnlyList<double>?> ExecuteAsync(
        WorkerRequest request, Channel output, CancellationToken cancellationToken)
    {
        switch (request.Action)
        {
            case WorkerAction.Apply:
                var operation = FindAdministrative(request);
                var context = new OperationContext(environment.Build, environment.IsOrganizationManaged);
                var prerequisites = PrerequisiteChecker.Check(operation, context);
                if (!prerequisites.IsMet)
                {
                    throw new InvalidOperationException(prerequisites.Reason);
                }

                await operation.ApplyAsync(context, request.OriginalState ?? string.Empty, output, cancellationToken).ConfigureAwait(false);
                return null;

            case WorkerAction.Rollback:
                await FindAdministrative(request)
                    .RollbackAsync(request.OriginalState ?? string.Empty, output, cancellationToken).ConfigureAwait(false);
                return null;

            case WorkerAction.TerminalCommand:
                var command = parser.Parse(request.CommandLine) ?? throw new InvalidOperationException("Comando não permitido.");
                await TerminalService.RunAsync(command, executor, output, cancellationToken).ConfigureAwait(false);
                return null;

            case WorkerAction.CaptureFrames:
                var seconds = Math.Clamp(request.Seconds, 1, MaximumCaptureSeconds);
                return await frames.CaptureAsync(
                    request.ProcessId ?? throw new InvalidDataException("Processo não informado."),
                    TimeSpan.FromSeconds(seconds), cancellationToken).ConfigureAwait(false);

            default:
                throw new InvalidDataException($"Ação desconhecida: {request.Action}");
        }
    }

    private IOptimizationOperation FindAdministrative(WorkerRequest request)
    {
        var operation = catalog.Find(request.OperationId ?? string.Empty);
        return operation.Descriptor.RequiresAdministrator
            ? operation
            : throw new InvalidOperationException("Esta operação não usa privilégios administrativos.");
    }

    private sealed class Channel(Stream stream) : IOperationOutput, IAsyncDisposable
    {
        private readonly Lock _gate = new();
        private readonly StreamWriter _writer = new(stream, leaveOpen: true) { AutoFlush = true };

        public void Write(OutputKind kind, string text) => Send(new WorkerMessage { Output = kind, Text = text });

        public void Send(WorkerMessage message)
        {
            lock (_gate)
            {
                try
                {
                    _writer.WriteLine(ElevationProtocol.Serialize(message));
                }
                catch (IOException)
                {
                    // O aplicativo fechou o canal; o laço de leitura encerra o trabalho.
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await _writer.DisposeAsync().ConfigureAwait(false);
            }
            catch (IOException)
            {
                // Canal já fechado.
            }
        }
    }
}
