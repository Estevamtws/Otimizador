using System.Globalization;
using System.Management;
using Otimizador.Application.Optimization;
using Otimizador.Infrastructure.Execution;

namespace Otimizador.Infrastructure.Optimization;

/// <summary>Bloqueio de aplicativos potencialmente indesejados no Microsoft Defender.</summary>
internal sealed class DefenderPreferences(PowerShellExecutor powerShell)
{
    public ISettingAccessor PuaProtection() => new Accessor(powerShell);

    private sealed class Accessor(PowerShellExecutor powerShell) : ISettingAccessor
    {
        public string Target => "Defender, aplicativos potencialmente indesejados";

        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.Run<string?>(() =>
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\Defender", "SELECT PUAProtection FROM MSFT_MpPreference");
            using var results = searcher.Get();
            foreach (var item in results)
            {
                using (item)
                {
                    return Convert.ToInt32(item["PUAProtection"], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                }
            }

            throw new InvalidOperationException("O Microsoft Defender não informou suas preferências.");
        }, cancellationToken);

        public Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken) =>
            IsValid(value)
                ? powerShell.RunAsync(PowerShellScript.SetPuaProtection(int.Parse(value!, CultureInfo.InvariantCulture)), output, cancellationToken)
                : throw new InvalidDataException($"Valor não permitido para {Target}: {value}");

        public bool IsValid(string? value) => value is "0" or "1" or "2";

        public string Describe(string? value) => value switch
        {
            "0" => "Desligado",
            "1" => "Bloqueio",
            "2" => "Somente auditoria",
            _ => value ?? "Ausente",
        };
    }
}
