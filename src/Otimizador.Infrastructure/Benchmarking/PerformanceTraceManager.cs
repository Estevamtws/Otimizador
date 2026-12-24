using System.Diagnostics;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;
using Otimizador.Application.Benchmarking;

namespace Otimizador.Infrastructure.Benchmarking;

/// <summary>
/// Captura por ETW as chamadas de apresentação de quadros de DXGI (Direct3D 10 a 12) e Direct3D 9.
/// Jogos em Vulkan ou OpenGL podem não gerar esses eventos.
/// </summary>
internal sealed class PerformanceTraceManager : IFrameTracer
{
    private static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid Direct3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");

    private const int DxgiPresentStart = 42;
    private const int DxgiPresentOverlayStart = 55;
    private const int Direct3D9PresentStart = 1;
    private const uint DxgiPresentTest = 1;

    public async Task<IReadOnlyList<double>> CaptureAsync(int processId, TimeSpan duration, CancellationToken cancellationToken)
    {
        using (Process.GetProcessById(processId))
        {
            // Lança exceção se o processo não existir.
        }

        var presents = new Dictionary<ulong, List<double>>();
        using var session = new TraceEventSession($"Otimizador-Quadros-{Environment.ProcessId}") { StopOnDispose = true };
        session.Source.AllEvents += traceEvent =>
        {
            if (traceEvent.ProcessID == processId && GetSwapChain(traceEvent) is { } swapChain)
            {
                if (!presents.TryGetValue(swapChain, out var times))
                {
                    presents[swapChain] = times = [];
                }

                times.Add(traceEvent.TimeStampRelativeMSec);
            }
        };
        session.EnableProvider(Dxgi, TraceEventLevel.Informational);
        session.EnableProvider(Direct3D9, TraceEventLevel.Informational);

        var processing = Task.Factory.StartNew(
            () => session.Source.Process(), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        try
        {
            await Task.Delay(duration, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            session.Stop();
            await processing.ConfigureAwait(false);
        }

        // Um processo pode ter várias janelas; a mais ativa é a do jogo.
        return presents.Values.MaxBy(times => times.Count) ?? [];
    }

    private static ulong? GetSwapChain(TraceEvent traceEvent)
    {
        var id = (int)traceEvent.ID;
        var isDxgi = traceEvent.ProviderGuid == Dxgi && (id is DxgiPresentStart or DxgiPresentOverlayStart);
        var isDirect3D9 = traceEvent.ProviderGuid == Direct3D9 && id == Direct3D9PresentStart;
        if (!isDxgi && !isDirect3D9)
        {
            return null;
        }

        return ReadPresent(traceEvent.EventData(), traceEvent.PointerSize, isDxgi && id == DxgiPresentStart);
    }

    /// <summary>Os dados começam com o ponteiro da cadeia de quadros, seguido das opções de Present.</summary>
    internal static ulong? ReadPresent(ReadOnlySpan<byte> data, int pointerSize, bool hasTestFlag)
    {
        if (data.Length < pointerSize + sizeof(uint))
        {
            return null;
        }

        // DXGI_PRESENT_TEST apenas consulta o estado da janela; não apresenta quadro.
        if (hasTestFlag && (BitConverter.ToUInt32(data[pointerSize..]) & DxgiPresentTest) != 0)
        {
            return null;
        }

        return pointerSize == sizeof(ulong) ? BitConverter.ToUInt64(data) : BitConverter.ToUInt32(data);
    }
}
