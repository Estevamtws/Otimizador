using System.Management;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;

namespace Otimizador.Infrastructure.Optimization;

/// <summary>Restaura o ajuste automático da janela TCP e limpa o cache DNS.</summary>
internal sealed class NetworkOptimizer(ICommandExecutor commands)
{
    public ISettingAccessor AutoTuning() => new AutoTuningAccessor(commands);

    public async Task FlushDnsAsync(IOperationOutput output, CancellationToken cancellationToken)
    {
        var exitCode = await commands.RunAsync(new CommandRequest("ipconfig", ["/flushdns"]), output, cancellationToken).ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"ipconfig terminou com código {exitCode}.");
        }
    }

    private sealed class AutoTuningAccessor(ICommandExecutor commands) : ISettingAccessor
    {
        // Posição = valor de MSFT_NetTCPSetting.AutoTuningLevelLocal; texto = argumento do netsh.
        private static readonly string[] Levels = ["disabled", "highlyrestricted", "restricted", "normal", "experimental"];

        public string Target => "TCP, ajuste automático da janela de recepção";

        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.Run<string?>(() =>
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\StandardCimv2", "SELECT AutoTuningLevelLocal FROM MSFT_NetTCPSetting WHERE SettingName = 'Internet'");
            using var results = searcher.Get();
            foreach (var item in results)
            {
                using (item)
                {
                    return Levels[Convert.ToInt32(item["AutoTuningLevelLocal"], System.Globalization.CultureInfo.InvariantCulture)];
                }
            }

            throw new InvalidOperationException("O Windows não informou a configuração TCP.");
        }, cancellationToken);

        public async Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken)
        {
            if (!IsValid(value))
            {
                throw new InvalidDataException($"Nível de ajuste TCP não permitido: {value}");
            }

            var request = new CommandRequest("netsh", ["int", "tcp", "set", "global", $"autotuninglevel={value}"]);
            var exitCode = await commands.RunAsync(request, output, cancellationToken).ConfigureAwait(false);
            if (exitCode != 0)
            {
                throw new InvalidOperationException($"netsh terminou com código {exitCode}.");
            }
        }

        public bool IsValid(string? value) => Levels.Contains(value);

        public string Describe(string? value) => value ?? "Ausente";
    }
}
