using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Otimizador.Application.Optimization;

namespace Otimizador.Infrastructure.Elevation;

/// <summary>Abre, sob consentimento do UAC, um processo auxiliar elevado que vive só durante a tarefa.</summary>
internal sealed partial class PrivilegeManager(ILogger<PrivilegeManager> logger) : IPrivilegeManager
{
    private const int ErrorCancelled = 1223;
    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(20);

    public bool IsElevated { get; } = Environment.IsPrivilegedProcess;

    public async Task<IElevatedSession> OpenSessionAsync(CancellationToken cancellationToken)
    {
        var pipeName = ElevationProtocol.CreatePipeName();
        var pipe = new NamedPipeServerStream(
            pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance);
        Process? process = null;
        try
        {
            process = await Task.Run(() => Start(pipeName), cancellationToken).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ConnectionTimeout);
            var connection = pipe.WaitForConnectionAsync(timeout.Token);
            var exit = process.WaitForExitAsync(timeout.Token);
            if (await Task.WhenAny(connection, exit).ConfigureAwait(false) == exit && !connection.IsCompleted)
            {
                await timeout.CancelAsync().ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                throw new InvalidOperationException("O processo elevado não iniciou corretamente.");
            }

            await connection.ConfigureAwait(false);

            // Garante que quem se conectou foi o processo que o usuário autorizou.
            if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var clientId) || clientId != process.Id)
            {
                throw new InvalidOperationException("O canal elevado foi aberto por um processo desconhecido.");
            }

            LogOpened(logger, process.Id);
            return new ElevatedSession(pipe, process);
        }
        catch (Exception exception)
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            process?.Dispose();
            if (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("O processo elevado não respondeu a tempo.", exception);
            }

            throw;
        }
    }

    private static Process Start(string pipeName)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Executável não identificado.");
        try
        {
            return Process.Start(new ProcessStartInfo(executable, [ElevationProtocol.WorkerArgument, pipeName])
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            }) ?? throw new InvalidOperationException("O processo elevado não foi criado.");
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
        {
            throw new ElevationDeniedException("A permissão de administrador não foi concedida.", exception);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(nint pipe, out uint clientProcessId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sessão elevada aberta (processo {ProcessId})")]
    private static partial void LogOpened(ILogger logger, int processId);
}
