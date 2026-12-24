using Otimizador.Application.Terminal;

namespace Otimizador.Infrastructure.Execution;

/// <summary>Comandos aceitos pelo terminal. Todos são diagnósticos, exceto <c>ipconfig /flushdns</c>.</summary>
internal static class TerminalCommands
{
    private const string Host = TerminalCommandParser.HostPlaceholder;
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(60);

    public static readonly IReadOnlyList<TerminalCommand> All =
    [
        new("ipconfig /all", "Configuração de rede", false, new("ipconfig", ["/all"])),
        new("ipconfig /flushdns", "Limpa o cache DNS; ele é refeito conforme o uso", false, new("ipconfig", ["/flushdns"])),
        new($"ping {Host}", "Testa a resposta de um computador", false, new("ping", ["-n", "4", Host])),
        new($"tracert {Host}", "Mostra o caminho até um computador", false, new("tracert", ["-d", "-w", "1000", Host])),
        new($"nslookup {Host}", "Consulta DNS", false, new("nslookup", [Host])),
        new("netstat -ano", "Conexões e portas deste computador", false, new("netstat", ["-ano"])),
        new("netsh tcp", "Parâmetros globais de TCP", false, new("netsh", ["int", "tcp", "show", "global"])),
        new("systeminfo", "Resumo do sistema", false, new("systeminfo", [])),
        new("tasklist", "Processos em execução", false, new("tasklist", [])),
        new("driverquery", "Drivers instalados", false, new("driverquery", [])),
        new("whoami /groups", "Grupos e privilégios da sessão", false, new("whoami", ["/groups"])),
        new("powercfg /list", "Planos de energia", false, new("powercfg", ["/list"])),
        new("servicos", "Serviços em execução (PowerShell)", false, PowerShellScript.ListRunningServices.ToRequest()),
        new("volumes", "Saúde dos volumes (PowerShell)", false, PowerShellScript.ListVolumes.ToRequest()),
        new("sfc /verifyonly", "Verifica arquivos do sistema, sem reparar", true, SystemIntegrity.VerifyFiles),
        new("dism /checkhealth", "Consulta danos já registrados na imagem do Windows", true, SystemIntegrity.CheckImage),
        new("dism /scanhealth", "Procura danos na imagem do Windows", true, SystemIntegrity.ScanImage),
        new("dism /analyze", "Analisa o tamanho do repositório de componentes", true,
            new("dism", ["/Online", "/Cleanup-Image", "/AnalyzeComponentStore"]) { Timeout = Long }),
    ];
}

/// <summary>Chamadas de sfc e DISM usadas pelo terminal e pelo verificador de integridade.</summary>
internal static class SystemIntegrity
{
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(60);

    public static readonly CommandRequest VerifyFiles = new("sfc", ["/verifyonly"]) { UsesUtf16Output = true, Timeout = Long };
    public static readonly CommandRequest RepairFiles = new("sfc", ["/scannow"]) { UsesUtf16Output = true, Timeout = Long };
    public static readonly CommandRequest CheckImage = new("dism", ["/Online", "/Cleanup-Image", "/CheckHealth"]) { Timeout = Long };
    public static readonly CommandRequest ScanImage = new("dism", ["/Online", "/Cleanup-Image", "/ScanHealth"]) { Timeout = Long };
    public static readonly CommandRequest RepairImage = new("dism", ["/Online", "/Cleanup-Image", "/RestoreHealth"]) { Timeout = Long };
}
