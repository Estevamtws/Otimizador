using System.Collections.Frozen;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;

namespace Otimizador.Infrastructure.Execution;

/// <summary>
/// Executa ferramentas do Windows por caminho absoluto em System32, com argumentos separados e
/// sem interpretador. Assim não há busca no PATH nem interpretação de caracteres especiais.
/// </summary>
internal sealed partial class CommandExecutor : ICommandExecutor
{
    private static readonly FrozenDictionary<string, string> AllowedTools = new Dictionary<string, string>
    {
        ["defrag"] = "defrag.exe",
        ["dism"] = "Dism.exe",
        ["driverquery"] = "driverquery.exe",
        ["ipconfig"] = "ipconfig.exe",
        ["netsh"] = "netsh.exe",
        ["netstat"] = "netstat.exe",
        ["nslookup"] = "nslookup.exe",
        ["ping"] = "PING.EXE",
        ["powercfg"] = "powercfg.exe",
        ["powershell"] = @"WindowsPowerShell\v1.0\powershell.exe",
        ["sfc"] = "sfc.exe",
        ["systeminfo"] = "systeminfo.exe",
        ["tasklist"] = "tasklist.exe",
        ["tracert"] = "TRACERT.EXE",
        ["whoami"] = "whoami.exe",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly Encoding OemEncoding = CreateOemEncoding();
    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    public async Task<int> RunAsync(CommandRequest request, IOperationOutput output, CancellationToken cancellationToken)
    {
        if (!AllowedTools.TryGetValue(request.Tool, out var relativePath))
        {
            throw new InvalidOperationException($"Ferramenta não permitida: {request.Tool}");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, relativePath), request.Arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Environment.SystemDirectory,
        };

        output.Write(OutputKind.Command, request.ToString());
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Não foi possível iniciar {request.Tool}.");
        process.StandardInput.Close();

        using var timeout = new CancellationTokenSource(request.Timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var pumping = Task.WhenAll(
            PumpAsync(process.StandardOutput.BaseStream, request.UsesUtf16Output, OutputKind.Standard, output),
            PumpAsync(process.StandardError.BaseStream, request.UsesUtf16Output, OutputKind.Error, output));
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await pumping.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"{request.Tool} excedeu o limite de {request.Timeout.TotalMinutes:0} min e foi encerrado.");
        }

        await pumping.ConfigureAwait(false);
        return process.ExitCode;
    }

    private static async Task PumpAsync(Stream stream, bool isUtf16, OutputKind kind, IOperationOutput output)
    {
        if (isUtf16)
        {
            using var reader = new StreamReader(stream, Encoding.Unicode);
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                WriteLine(line);
            }

            return;
        }

        var buffer = new byte[4096];
        var pending = new List<byte>();
        int count;
        while ((count = await stream.ReadAsync(buffer).ConfigureAwait(false)) > 0)
        {
            foreach (var value in buffer.AsSpan(0, count))
            {
                // Ferramentas com progresso, como o DISM, separam as atualizações só com \r.
                if (value is (byte)'\n' or (byte)'\r')
                {
                    FlushPending();
                }
                else
                {
                    pending.Add(value);
                }
            }
        }

        FlushPending();

        void FlushPending()
        {
            WriteLine(Decode(CollectionsMarshal.AsSpan(pending)));
            pending.Clear();
        }

        void WriteLine(string line)
        {
            var text = line.TrimEnd().TrimStart('\uFEFF');
            if (text.Length > 0)
            {
                output.Write(kind, text);
            }
        }
    }

    /// <summary>
    /// Cada ferramenta do Windows escolhe entre UTF-8 e a página de código OEM. Texto acentuado em OEM
    /// quase nunca forma UTF-8 válido, então a validação estrita distingue os dois.
    /// </summary>
    internal static string Decode(ReadOnlySpan<byte> line)
    {
        try
        {
            return StrictUtf8.GetString(line);
        }
        catch (DecoderFallbackException)
        {
            return OemEncoding.GetString(line);
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // O processo já terminou.
        }
    }

    private static Encoding CreateOemEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding((int)GetOEMCP());
    }

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetOEMCP();
}
