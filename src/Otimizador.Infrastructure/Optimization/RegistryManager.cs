using System.Globalization;
using System.Security;
using Microsoft.Win32;
using Otimizador.Application.Optimization;

namespace Otimizador.Infrastructure.Optimization;

/// <summary>Valor DWORD que o aplicativo pode alterar, com os valores aceitos.</summary>
/// <param name="AbsentValue">Valor equivalente à ausência, somente quando o padrão do Windows é conhecido.</param>
internal sealed record RegistryTarget(RegistryHive Hive, string SubKey, string Name, IReadOnlyDictionary<int, string> Values, string AbsentMeaning, int? AbsentValue = null)
{
    public override string ToString() => $@"{(Hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM")}\{SubKey}\{Name}";
}

/// <summary>
/// Lê e escreve somente os valores declarados em <see cref="Targets"/>. Não há limpeza de registro
/// nem acesso a chaves arbitrárias.
/// </summary>
internal static class RegistryManager
{
    public static readonly RegistryTarget BackgroundRecording = new(
        RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled",
        new Dictionary<int, string> { [0] = "Desligada", [1] = "Ligada" }, "Não definido (desligada por padrão)", AbsentValue: 0);

    public static readonly RegistryTarget AutoPlay = new(
        RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay",
        new Dictionary<int, string> { [0] = "Reprodução automática ligada", [1] = "Reprodução automática desligada" },
        "Não definido (ligada por padrão)");

    public static readonly RegistryTarget InsecureGuestLogon = new(
        RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters", "AllowInsecureGuestAuth",
        new Dictionary<int, string> { [0] = "Bloqueado", [1] = "Permitido" }, "Não definido (padrão da edição do Windows)");

    public static readonly RegistryTarget Llmnr = new(
        RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast",
        new Dictionary<int, string> { [0] = "LLMNR desligado", [1] = "LLMNR ligado" }, "Não definido (ligado por padrão)");

    public static readonly IReadOnlyList<RegistryTarget> Targets = [BackgroundRecording, AutoPlay, InsecureGuestLogon, Llmnr];

    public static ISettingAccessor Access(RegistryTarget target) =>
        Targets.Contains(target) ? new Accessor(target) : throw new SecurityException($"Valor de registro fora da lista: {target}");

    /// <summary>Leitura simples para a auditoria.</summary>
    public static int? ReadDword(RegistryHive hive, string subKey, string name)
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = root.OpenSubKey(subKey);
        return key?.GetValue(name) as int?;
    }

    public static bool KeyExists(RegistryHive hive, string subKey)
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = root.OpenSubKey(subKey);
        return key is not null;
    }

    private sealed class Accessor(RegistryTarget target) : ISettingAccessor
    {
        public string Target { get; } = target.ToString();

        public Task<string?> ReadAsync(CancellationToken cancellationToken)
        {
            using var root = RegistryKey.OpenBaseKey(target.Hive, RegistryView.Registry64);
            using var key = root.OpenSubKey(target.SubKey);
            return Task.FromResult(key?.GetValue(target.Name) switch
            {
                null => null,
                int number => number.ToString(CultureInfo.InvariantCulture),
                var other => throw new InvalidDataException($"Tipo inesperado em {Target}: {other.GetType().Name}"),
            });
        }

        public Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken)
        {
            if (!IsValid(value))
            {
                throw new InvalidDataException($"Valor não permitido para {Target}: {value}");
            }

            using var root = RegistryKey.OpenBaseKey(target.Hive, RegistryView.Registry64);
            if (value is null)
            {
                using var existing = root.OpenSubKey(target.SubKey, writable: true);
                existing?.DeleteValue(target.Name, throwOnMissingValue: false);
            }
            else
            {
                using var key = root.CreateSubKey(target.SubKey, writable: true);
                key.SetValue(target.Name, int.Parse(value, CultureInfo.InvariantCulture), RegistryValueKind.DWord);
            }

            return Task.CompletedTask;
        }

        public bool IsValid(string? value) =>
            value is null || (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && target.Values.ContainsKey(number));

        public bool IsEquivalent(string? current, string desired) =>
            (current ?? target.AbsentValue?.ToString(CultureInfo.InvariantCulture)) == desired;

        public string Describe(string? value) =>
            value is null ? target.AbsentMeaning
            : IsValid(value) ? $"{target.Values[int.Parse(value, CultureInfo.InvariantCulture)]} ({value})"
            : value;
    }
}
