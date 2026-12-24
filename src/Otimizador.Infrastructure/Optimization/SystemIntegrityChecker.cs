using System.Globalization;
using System.Management;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;

namespace Otimizador.Infrastructure.Optimization;

/// <summary>Verificação e reparo com sfc e DISM, e criação de ponto de restauração.</summary>
internal sealed class SystemIntegrityChecker(ICommandExecutor commands)
{
    private const int ModifySettings = 12;
    private const int BeginSystemChange = 100;

    public async Task RunAsync(CommandRequest request, IOperationOutput output, CancellationToken cancellationToken)
    {
        var exitCode = await commands.RunAsync(request, output, cancellationToken).ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"{request.Tool} terminou com código {exitCode}; o motivo está na saída acima.");
        }
    }

    /// <summary>
    /// O Windows aceita a chamada e não cria nada se já houver um ponto recente, por isso o resultado é
    /// confirmado pelo número de sequência.
    /// </summary>
    public static Task CreateRestorePointAsync(IOperationOutput output, CancellationToken cancellationToken) => Task.Run(() =>
    {
        var before = GetLastSequence();
        using var restore = new ManagementClass(@"\\.\root\default", "SystemRestore", null);
        var result = Convert.ToUInt32(
            restore.InvokeMethod("CreateRestorePoint", ["Otimizador", ModifySettings, BeginSystemChange]), CultureInfo.InvariantCulture);
        if (result != 0)
        {
            throw new InvalidOperationException($"A Restauração do Sistema recusou o pedido (código {result}). Ela pode estar desligada.");
        }

        var after = GetLastSequence();
        if (after <= before)
        {
            throw new InvalidOperationException("O Windows não criou um ponto novo; costuma ocorrer quando já existe um nas últimas 24 horas.");
        }

        output.Write(OutputKind.Standard, $"Ponto de restauração {after} criado");
    }, cancellationToken);

    private static uint GetLastSequence()
    {
        using var searcher = new ManagementObjectSearcher(@"root\default", "SELECT SequenceNumber FROM SystemRestore");
        using var results = searcher.Get();
        uint last = 0;
        foreach (var item in results)
        {
            using (item)
            {
                last = Math.Max(last, (uint)item["SequenceNumber"]);
            }
        }

        return last;
    }
}
