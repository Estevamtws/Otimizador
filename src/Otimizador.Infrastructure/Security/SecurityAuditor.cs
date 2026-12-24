using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Otimizador.Application.Security;
using Otimizador.Domain.Security;
using Otimizador.Infrastructure.Optimization;

namespace Otimizador.Infrastructure.Security;

/// <summary>Verificações somente leitura. Sem leitura, o item fica como desconhecido, nunca como aprovado.</summary>
internal sealed partial class SecurityAuditor(ILogger<SecurityAuditor> logger) : ISecurityAuditor
{
    private const int AntivirusProvider = 4;
    private const int MaximumSignatureAgeDays = 7;
    private const int MemoryIntegrityService = 2;

    private sealed record Check(
        string Title, AuditSeverity Severity, string Recommendation, Func<(bool? Passed, string Evidence)> Read, string? OperationId = null);

    private static readonly Check[] Checks =
    [
        new("Antivírus ativo", AuditSeverity.Critical, "Ligue a proteção contra vírus em Segurança do Windows.", ReadAntivirus),
        new("Definições do Microsoft Defender", AuditSeverity.High, "Atualize as definições em Segurança do Windows.", ReadSignatureAge),
        new("Firewall em todos os perfis de rede", AuditSeverity.High, "Ligue o firewall em todos os perfis.", ReadFirewall, OperationIds.Firewall),
        new("Controle de Conta de Usuário (UAC)", AuditSeverity.High, "Ligue o UAC nas configurações de conta de usuário.",
            () => FromDword(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", value => value != 0, absentPasses: true)),
        new("Protocolo SMB 1.0 desativado", AuditSeverity.High, "Remova o recurso opcional \"Suporte para SMB 1.0/CIFS\".", ReadSmb1),
        new("Área de Trabalho Remota protegida", AuditSeverity.High, "Desligue a Área de Trabalho Remota ou exija Autenticação no Nível da Rede.", ReadRemoteDesktop),
        new("Reinício pendente do Windows Update", AuditSeverity.Medium, "Reinicie o computador para concluir as atualizações.", ReadPendingRestart),
        new("Inicialização Segura", AuditSeverity.Medium, "Ligue a Inicialização Segura no firmware (UEFI), se houver suporte.",
            () => FromDword(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", value => value == 1, absentPasses: null)),
        new("Integridade da memória", AuditSeverity.Medium, "Ligue a Integridade da memória em Segurança do dispositivo.", ReadMemoryIntegrity),
        new("Bloqueio de aplicativos indesejados", AuditSeverity.Medium, "Ative a proteção PUA do Microsoft Defender.", ReadPuaProtection, OperationIds.PuaProtection),
        new("Acesso de convidado inseguro em SMB", AuditSeverity.Medium, "Bloqueie conexões de convidado sem autenticação.",
            () => FromDword(RegistryManager.InsecureGuestLogon.SubKey, RegistryManager.InsecureGuestLogon.Name, value => value == 0, absentPasses: null),
            OperationIds.InsecureGuestLogon),
        new("Resolução de nomes LLMNR", AuditSeverity.Low, "Desligue o LLMNR se a rede tiver servidor DNS.",
            () => FromDword(RegistryManager.Llmnr.SubKey, RegistryManager.Llmnr.Name, value => value == 0, absentPasses: false), OperationIds.Llmnr),
    ];

    public Task<IReadOnlyList<AuditFinding>> AuditAsync(CancellationToken cancellationToken) => Task.Run<IReadOnlyList<AuditFinding>>(() =>
    {
        var findings = new List<AuditFinding>();
        foreach (var check in Checks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            findings.Add(Run(check));
        }

        return [.. findings.OrderBy(finding => finding.Status switch
        {
            AuditStatus.NeedsAttention => 0,
            AuditStatus.Unknown => 1,
            _ => 2,
        }).ThenByDescending(finding => finding.Severity)];
    }, cancellationToken);

    private AuditFinding Run(Check check)
    {
        try
        {
            var (passed, evidence) = check.Read();
            var status = passed switch
            {
                true => AuditStatus.Passed,
                false => AuditStatus.NeedsAttention,
                null => AuditStatus.Unknown,
            };
            return new AuditFinding(check.Title, status, check.Severity, evidence, check.Recommendation, check.OperationId);
        }
#pragma warning disable CA1031 // Uma verificação com falha não pode impedir as demais.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogCheckFailed(logger, exception, check.Title);
            return new AuditFinding(
                check.Title, AuditStatus.Unknown, check.Severity, $"Sem leitura: {exception.Message}", check.Recommendation, check.OperationId);
        }
    }

    private static (bool? Passed, string Evidence) ReadAntivirus()
    {
        // Considera qualquer antivírus registrado na Central de Segurança, não só o Defender.
        int health;
        try
        {
            Marshal.ThrowExceptionForHR(WscGetSecurityProviderHealth(AntivirusProvider, out health));
        }
        catch (DllNotFoundException)
        {
            return (null, "A Central de Segurança não está disponível nesta edição do Windows");
        }

        return health switch
        {
            0 => (true, "A Central de Segurança informa proteção ativa"),
            1 => (null, "A Central de Segurança não está monitorando o antivírus"),
            2 => (false, "A Central de Segurança informa proteção insuficiente"),
            _ => (false, "A proteção está suspensa"),
        };
    }

    private static (bool? Passed, string Evidence) ReadSignatureAge()
    {
        using var status = QueryFirst(@"root\Microsoft\Windows\Defender", "SELECT AMServiceEnabled, AntivirusSignatureAge FROM MSFT_MpComputerStatus");
        if (status["AMServiceEnabled"] is not true)
        {
            return (null, "O Microsoft Defender não está em uso");
        }

        var age = Convert.ToInt64(status["AntivirusSignatureAge"], CultureInfo.InvariantCulture);
        return (age <= MaximumSignatureAgeDays, $"Atualizadas há {age} dia(s)");
    }

    private static (bool? Passed, string Evidence) ReadFirewall()
    {
        var disabled = Enum.GetValues<FirewallProfile>().Where(profile => !FirewallManager.IsEnabled(profile))
            .Select(profile => FirewallManager.Profile(profile).Target).ToList();
        return disabled.Count == 0 ? (true, "Ligado nos três perfis") : (false, $"Desligado: {string.Join("; ", disabled)}");
    }

    private static (bool? Passed, string Evidence) ReadSmb1()
    {
        const string client = @"SYSTEM\CurrentControlSet\Services\mrxsmb10";
        var installed = RegistryManager.KeyExists(RegistryHive.LocalMachine, client)
            && RegistryManager.ReadDword(RegistryHive.LocalMachine, client, "Start") != 4;
        return (!installed, installed ? "O cliente SMB 1.0 está instalado" : "O cliente SMB 1.0 não está instalado");
    }

    private static (bool? Passed, string Evidence) ReadRemoteDesktop()
    {
        const string server = @"SYSTEM\CurrentControlSet\Control\Terminal Server";
        if (RegistryManager.ReadDword(RegistryHive.LocalMachine, server, "fDenyTSConnections") != 0)
        {
            return (true, "Desligada");
        }

        var requiresAuthentication =
            RegistryManager.ReadDword(RegistryHive.LocalMachine, server + @"\WinStations\RDP-Tcp", "UserAuthentication") == 1;
        return (requiresAuthentication, requiresAuthentication
            ? "Ligada, com Autenticação no Nível da Rede"
            : "Ligada, sem Autenticação no Nível da Rede");
    }

    private static (bool? Passed, string Evidence) ReadPendingRestart()
    {
        var pending = RegistryManager.KeyExists(
            RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        return (!pending, pending ? "Há atualizações aguardando reinício" : "Nenhum reinício pendente");
    }

    private static (bool? Passed, string Evidence) ReadMemoryIntegrity()
    {
        using var guard = QueryFirst(@"root\Microsoft\Windows\DeviceGuard", "SELECT SecurityServicesRunning FROM Win32_DeviceGuard");
        var running = guard["SecurityServicesRunning"] is uint[] services && services.Contains((uint)MemoryIntegrityService);
        return (running, running ? "Em execução" : "Não está em execução");
    }

    private static (bool? Passed, string Evidence) ReadPuaProtection()
    {
        using var preference = QueryFirst(@"root\Microsoft\Windows\Defender", "SELECT PUAProtection FROM MSFT_MpPreference");
        return Convert.ToInt32(preference["PUAProtection"], CultureInfo.InvariantCulture) switch
        {
            1 => (true, "Bloqueio ligado"),
            2 => (false, "Somente auditoria"),
            _ => (false, "Desligado"),
        };
    }

    private static (bool? Passed, string Evidence) FromDword(
        string subKey, string name, Func<int, bool> passes, bool? absentPasses) =>
        RegistryManager.ReadDword(RegistryHive.LocalMachine, subKey, name) is { } value
            ? (passes(value), $"{name} = {value}")
            : (absentPasses, $"{name} não está definido; vale o padrão do Windows");

    private static ManagementObject QueryFirst(string scope, string query)
    {
        using var searcher = new ManagementObjectSearcher(scope, query);
        using var results = searcher.Get();
        return results.Cast<ManagementObject>().FirstOrDefault() ?? throw new InvalidOperationException("O Windows não retornou dados.");
    }

    [LibraryImport("wscapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int WscGetSecurityProviderHealth(int providers, out int health);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falha na verificação de segurança \"{Title}\"")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception, string title);
}
