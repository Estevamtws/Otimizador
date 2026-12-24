using Otimizador.Application.Optimization;
using Otimizador.Domain.Optimization;
using Otimizador.Infrastructure.Execution;

namespace Otimizador.Infrastructure.Optimization;

public static class OperationIds
{
    public const string RestorePoint = "backup.restore-point";
    public const string TemporaryFiles = "storage.temporary-files";
    public const string EmptyQuarantine = "storage.empty-quarantine";
    public const string Retrim = "storage.retrim";
    public const string FlushDns = "network.flush-dns";
    public const string TcpAutoTuning = "network.tcp-autotuning";
    public const string LinkStatePower = "power.pcie-link-state";
    public const string HighPerformancePlan = "power.high-performance";
    public const string BackgroundRecording = "gaming.background-recording";
    public const string ProcessPriority = "gaming.process-priority";
    public const string Animations = "interface.animations";
    public const string CompatibilityAppraiser = "tasks.compatibility-appraiser";
    public const string Firewall = "security.firewall";
    public const string PuaProtection = "security.pua-protection";
    public const string InsecureGuestLogon = "security.smb-guest-logon";
    public const string Llmnr = "security.llmnr";
    public const string RemoteRegistry = "security.remote-registry";
    public const string AutoPlay = "security.autoplay";
    public const string VerifyFiles = "integrity.sfc-verify";
    public const string RepairImage = "integrity.dism-restore";
    public const string RepairFiles = "integrity.sfc-repair";
}

/// <summary>
/// Lista controlada de operações. Regra de elevação: uma operação administrativa só altera o computador,
/// nunca o perfil do usuário, porque o UAC pode executar com outra conta.
/// </summary>
internal sealed class WindowsOperationCatalog : IOperationCatalog
{
    private const string Learn = "https://learn.microsoft.com/en-us/";
    private const string PerformanceTips =
        "https://support.microsoft.com/en-us/windows/tips-to-improve-pc-performance-in-windows-b3b3ef5b-5953-fb6a-2528-4bbed82fba96";

    private readonly Dictionary<string, IOptimizationOperation> _byId;

    public WindowsOperationCatalog(
        StorageOptimizer storage,
        NetworkOptimizer network,
        SystemIntegrityChecker integrity,
        DefenderPreferences defender,
        TimeProvider timeProvider)
    {
        Operations =
        [
            .. Storage(storage, timeProvider), .. Network(network), .. Power(), .. Gaming(), .. Services(), .. Security(defender), .. Integrity(integrity),
        ];
        _byId = Operations.ToDictionary(operation => operation.Descriptor.Id, StringComparer.Ordinal);
    }

    public IReadOnlyList<IOptimizationOperation> Operations { get; }

    public IOptimizationOperation Find(string operationId) =>
        _byId.TryGetValue(operationId, out var operation)
            ? operation
            : throw new KeyNotFoundException($"Operação fora do catálogo: {operationId}");

    private static IEnumerable<IOptimizationOperation> Storage(StorageOptimizer storage, TimeProvider timeProvider)
    {
        yield return new ActionOperation(
            new OperationDescriptor
            {
                Id = OperationIds.RestorePoint,
                Title = "Criar ponto de restauração",
                Category = OperationCategory.Backup,
                TechnicalDescription = "Chama SystemRestore.CreateRestorePoint por WMI e confirma o novo número de sequência.",
                Justification = "Permite voltar arquivos de sistema, drivers e registro a este momento, mesmo fora do aplicativo.",
                Risk = RiskLevel.Low,
                RiskDescription = "Ocupa espaço em disco e pode levar o Windows a remover pontos antigos.",
                RequiresAdministrator = true,
                ExecutionMethod = @"WMI root\default:SystemRestore",
                RollbackMethod = null,
                Reference = new Uri(Learn + "windows/win32/sr/createrestorepoint-systemrestore"),
            },
            () => [new("Restauração do Sistema", "Pontos existentes", "Um novo ponto chamado \"Otimizador\"")],
            SystemIntegrityChecker.CreateRestorePointAsync);

        yield return new TemporaryFilesOperation(
            new OperationDescriptor
            {
                Id = OperationIds.TemporaryFiles,
                Title = "Mover temporários antigos para a quarentena",
                Category = OperationCategory.Storage,
                TechnicalDescription = "Move arquivos da pasta TEMP do usuário sem alteração há mais de 7 dias. Ignora links, arquivos de sistema e arquivos em uso.",
                Justification = "Pouco espaço livre reduz o desempenho do Windows. A quarentena permite conferir antes de apagar.",
                Risk = RiskLevel.Low,
                RiskDescription = "Um programa pode precisar de um temporário antigo. Nesse caso, desfaça pelo Histórico.",
                RequiresAdministrator = false,
                ExecutionMethod = "API de arquivos do .NET, com manifesto gravado antes de cada movimentação",
                RollbackMethod = "Devolve cada arquivo ao local de origem, enquanto a quarentena não for esvaziada",
                Reference = new Uri(PerformanceTips),
            },
            storage, timeProvider);

        yield return new ActionOperation(
            new OperationDescriptor
            {
                Id = OperationIds.EmptyQuarantine,
                Title = "Esvaziar a quarentena",
                Category = OperationCategory.Storage,
                TechnicalDescription = "Apaga as pastas de quarentena criadas pelo aplicativo.",
                Justification = "É a etapa que libera o espaço ocupado pelos temporários.",
                Risk = RiskLevel.Medium,
                RiskDescription = "Os arquivos são apagados de forma permanente e as limpezas anteriores não poderão ser desfeitas.",
                RequiresAdministrator = false,
                ExecutionMethod = "API de arquivos do .NET",
                RollbackMethod = null,
                Reference = new Uri(PerformanceTips),
            },
            () =>
            {
                var (count, bytes) = storage.MeasureQuarantine();
                return [new("Quarentena", $"{count} arquivo(s), {bytes / 1048576d:0.0} MB", "Apagada de forma permanente")];
            },
            (output, token) => Task.Run(() => storage.EmptyQuarantine(output, token), token),
            () => storage.MeasureQuarantine().Count > 0 ? PrerequisiteResult.Met : PrerequisiteResult.NotMet("A quarentena está vazia"));

        yield return new ActionOperation(
            new OperationDescriptor
            {
                Id = OperationIds.Retrim,
                Title = "Enviar TRIM ao disco do sistema",
                Category = OperationCategory.Storage,
                TechnicalDescription = "Executa defrag com /L, que informa ao SSD quais blocos estão livres. Não desfragmenta.",
                Justification = "Ajuda o SSD a manter a velocidade de gravação. O Windows já faz isso periodicamente; é útil após apagar muitos dados.",
                Risk = RiskLevel.Low,
                RiskDescription = "Dados já apagados deixam de ser recuperáveis por ferramentas especializadas.",
                RequiresAdministrator = true,
                ExecutionMethod = "defrag.exe /L",
                RollbackMethod = null,
                Reference = new Uri(Learn + "windows-server/administration/windows-commands/defrag"),
            },
            () => [new($"Volume {StorageOptimizer.GetSystemDrive()}", "Blocos livres possivelmente não informados", "TRIM enviado")],
            storage.RetrimAsync);
    }

    private static IEnumerable<IOptimizationOperation> Network(NetworkOptimizer network)
    {
        yield return new ActionOperation(
            new OperationDescriptor
            {
                Id = OperationIds.FlushDns,
                Title = "Limpar o cache DNS",
                Category = OperationCategory.Network,
                TechnicalDescription = "Executa ipconfig /flushdns.",
                Justification = "Corrige acesso a sites que mudaram de endereço. Não aumenta a velocidade da conexão.",
                Risk = RiskLevel.Low,
                RiskDescription = "O primeiro acesso a cada site volta a consultar o servidor DNS.",
                RequiresAdministrator = false,
                ExecutionMethod = "ipconfig.exe /flushdns",
                RollbackMethod = null,
                Reference = new Uri(Learn + "windows-server/administration/windows-commands/ipconfig"),
            },
            () => [new("Cache DNS", "Entradas atuais", "Vazio; refeito conforme o uso")],
            network.FlushDnsAsync);

        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.TcpAutoTuning,
                Title = "Restaurar o ajuste automático de TCP",
                Category = OperationCategory.Network,
                TechnicalDescription = "Define o nível de ajuste automático da janela de recepção como \"normal\", o padrão do Windows.",
                Justification = "Níveis restritos, comuns em \"otimizadores\", limitam downloads em conexões rápidas ou distantes.",
                Risk = RiskLevel.Low,
                RiskDescription = "Alguns equipamentos de rede antigos não lidam bem com janelas grandes.",
                RequiresAdministrator = true,
                IsOrganizationScope = true,
                ExecutionMethod = "netsh int tcp set global autotuninglevel=normal",
                RollbackMethod = "Restaura o nível anterior pelo mesmo comando",
                Reference = new Uri(Learn + "troubleshoot/windows-server/networking/overview-of-tcpip-performance"),
            },
            [(network.AutoTuning(), "normal")]);
    }

    private static IEnumerable<IOptimizationOperation> Power()
    {
        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.LinkStatePower,
                Title = "Desligar economia do PCI Express na tomada",
                Category = OperationCategory.Power,
                TechnicalDescription = "Define o gerenciamento de energia do link PCI Express como \"desligado\" no plano Equilibrado, só na tomada.",
                Justification = "Evita o tempo de saída dos estados de baixa energia do barramento. O ganho costuma ser pequeno; meça antes e depois.",
                Risk = RiskLevel.Low,
                RiskDescription = "Aumenta o consumo de energia e o calor em repouso.",
                RequiresAdministrator = false,
                IsOrganizationScope = true,
                ExecutionMethod = "PowerWriteACValueIndex (powrprof.dll)",
                RollbackMethod = "Restaura o índice anterior pela mesma API",
                Reference = new Uri(Learn + "windows-hardware/customize/power-settings/pci-express-settings-link-state-power-management"),
            },
            [(PowerPlanManager.BalancedLinkStatePower(), "0")],
            () => PowerPlanManager.GetActive() == PowerPlanManager.Balanced
                ? PrerequisiteResult.Met
                : PrerequisiteResult.NotMet("Requer o plano Equilibrado ativo"));

        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.HighPerformancePlan,
                Title = "Ativar o plano Alto desempenho",
                Category = OperationCategory.Power,
                TechnicalDescription = "Troca o plano de energia ativo pelo plano Alto desempenho do Windows.",
                Justification = "Mantém o processador em frequências mais altas quando o consumo não é uma preocupação.",
                Risk = RiskLevel.Low,
                RiskDescription = "Aumenta consumo, calor e ruído, e reduz a duração da bateria.",
                RequiresAdministrator = false,
                IsOrganizationScope = true,
                ExecutionMethod = "PowerSetActiveScheme (powrprof.dll)",
                RollbackMethod = "Reativa o plano anterior pela mesma API",
                Reference = new Uri(Learn + "windows/win32/api/powersetting/nf-powersetting-powersetactivescheme"),
            },
            [(PowerPlanManager.ActivePlan(), PowerPlanManager.HighPerformance.ToString())],
            () => PowerPlanManager.GetPlans().Contains(PowerPlanManager.HighPerformance)
                ? PrerequisiteResult.Met
                : PrerequisiteResult.NotMet("O plano Alto desempenho não existe neste computador"));
    }

    private static IEnumerable<IOptimizationOperation> Gaming()
    {
        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.BackgroundRecording,
                Title = "Desligar a gravação de jogos em segundo plano",
                Category = OperationCategory.Gaming,
                TechnicalDescription = "Desliga a captura contínua (\"gravar o que aconteceu\"). Gravações manuais continuam funcionando.",
                Justification = "A gravação contínua usa GPU, CPU e disco. A Xbox recomenda desligá-la em caso de lentidão nos jogos.",
                Risk = RiskLevel.Low,
                RiskDescription = "Não será possível salvar os últimos minutos de jogo. O valor é o usado pelo app Configurações, mas a Microsoft não documenta o registro.",
                RequiresAdministrator = false,
                ExecutionMethod = "API de registro, valor HistoricalCaptureEnabled",
                RollbackMethod = "Restaura o valor anterior ou remove o valor criado",
                Reference = new Uri("https://news.xbox.com/en-us/2016/10/14/tips-on-windows-10-and-game-dvr-optimization"),
            },
            [(RegistryManager.Access(RegistryManager.BackgroundRecording), "0")]);

        yield return new ProcessPriorityOperation(
            new OperationDescriptor
            {
                Id = OperationIds.ProcessPriority,
                Title = "Elevar a prioridade do processo escolhido",
                Category = OperationCategory.Gaming,
                TechnicalDescription = "Muda a classe de prioridade do processo para \"Acima do normal\" até ele ser encerrado.",
                Justification = "O agendador atende antes as threads de maior prioridade. Só ajuda quando a CPU está disputada por outros programas.",
                Risk = RiskLevel.Low,
                RiskDescription = "Outros programas podem responder mais devagar. Alguns sistemas antitrapaça impedem a mudança.",
                RequiresAdministrator = false,
                ExecutionMethod = "SetPriorityClass, por System.Diagnostics.Process",
                RollbackMethod = "Restaura a prioridade anterior, se o processo ainda existir",
                Reference = new Uri(Learn + "windows/win32/procthread/scheduling-priorities"),
            });

        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.Animations,
                Title = "Desligar animações da interface",
                Category = OperationCategory.Interface,
                TechnicalDescription = "Define SPI_SETCLIENTAREAANIMATION como desligado para o usuário atual.",
                Justification = "Reduz o trabalho de composição e deixa a interface mais direta. Não altera o desempenho dentro de jogos.",
                Risk = RiskLevel.Low,
                RiskDescription = "Transições visuais deixam de aparecer.",
                RequiresAdministrator = false,
                ExecutionMethod = "SystemParametersInfo (user32.dll)",
                RollbackMethod = "Restaura o valor anterior pela mesma API",
                Reference = new Uri(Learn + "windows/win32/api/winuser/nf-winuser-systemparametersinfow"),
            },
            [(InterfaceEffectsManager.Animations(), "0")]);
    }

    private static IEnumerable<IOptimizationOperation> Services()
    {
        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.CompatibilityAppraiser,
                Title = "Desabilitar a tarefa Compatibility Appraiser",
                Category = OperationCategory.Services,
                TechnicalDescription = "Desabilita a tarefa que executa CompatTelRunner.exe para avaliar a compatibilidade com novas versões do Windows.",
                Justification = "Há relatos de uso intenso de disco e CPU durante a avaliação. Aplique apenas se observar esse processo consumindo recursos.",
                Risk = RiskLevel.Medium,
                RiskDescription = "O Windows perde dados para avaliar atualizações de versão, e uma atualização pode reabilitar a tarefa.",
                RequiresAdministrator = true,
                IsOrganizationScope = true,
                ExecutionMethod = "API COM do Agendador de Tarefas",
                RollbackMethod = "Restaura o estado anterior da tarefa",
                Reference = new Uri(Learn + "archive/blogs/fpintos/compattelrunner-exe-running-disk-hot-and-consuming-too-many-resources-in-windows-10"),
            },
            [(ScheduledTaskManager.Enabled(ScheduledTaskManager.CompatibilityAppraiser), "0")],
            () => ScheduledTaskManager.Exists(ScheduledTaskManager.CompatibilityAppraiser)
                ? PrerequisiteResult.Met
                : PrerequisiteResult.NotMet("A tarefa não existe nesta versão do Windows ou não é visível para este usuário"));
    }

    private static IEnumerable<IOptimizationOperation> Security(DefenderPreferences defender)
    {
        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.Firewall,
                Title = "Ligar o Firewall do Windows",
                Category = OperationCategory.Security,
                TechnicalDescription = "Liga o firewall nos perfis de domínio, rede privada e rede pública.",
                Justification = "Bloqueia conexões de entrada não autorizadas.",
                Risk = RiskLevel.Low,
                RiskDescription = "Programas que recebem conexões podem precisar de uma regra. O aplicativo não oferece desfazer, porque isso desligaria uma proteção essencial.",
                RequiresAdministrator = true,
                IsOrganizationScope = true,
                ExecutionMethod = "API COM INetFwPolicy2",
                RollbackMethod = null,
                Reference = new Uri(Learn + "windows/security/operating-system-security/network-security/windows-firewall/"),
            },
            [
                (FirewallManager.Profile(FirewallProfile.Domain), "1"),
                (FirewallManager.Profile(FirewallProfile.Private), "1"),
                (FirewallManager.Profile(FirewallProfile.Public), "1"),
            ]);

        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.PuaProtection,
                Title = "Bloquear aplicativos potencialmente indesejados",
                Category = OperationCategory.Security,
                TechnicalDescription = "Ativa a proteção PUA do Microsoft Defender Antivírus.",
                Justification = "Impede adware e instaladores que trazem programas não solicitados.",
                Risk = RiskLevel.Low,
                RiskDescription = "Alguns utilitários legítimos podem ser bloqueados.",
                RequiresAdministrator = true,
                IsOrganizationScope = true,
                ExecutionMethod = "PowerShell, Set-MpPreference -PUAProtection Enabled",
                RollbackMethod = "Restaura o modo anterior pelo mesmo cmdlet",
                Reference = new Uri(Learn + "defender-endpoint/detect-block-potentially-unwanted-apps-microsoft-defender-antivirus"),
            },
            [(defender.PuaProtection(), "1")]);

        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.InsecureGuestLogon,
                Title = "Bloquear acesso de convidado inseguro em SMB",
                Category = OperationCategory.Security,
                TechnicalDescription = "Define AllowInsecureGuestAuth como 0 no cliente SMB.",
                Justification = "Conexões de convidado não têm assinatura nem criptografia e expõem o computador a interceptação.",
                Risk = RiskLevel.Medium,
                RiskDescription = "NAS e roteadores que compartilham arquivos sem senha deixam de abrir.",
                RequiresAdministrator = true,
                IsOrganizationScope = true,
                Restart = RestartRequirement.Restart,
                ExecutionMethod = "API de registro",
                RollbackMethod = "Restaura o valor anterior ou remove o valor criado",
                Reference = new Uri(Learn + "windows-server/storage/file-server/enable-insecure-guest-logons-smb2-and-smb3"),
            },
            [(RegistryManager.Access(RegistryManager.InsecureGuestLogon), "0")]);

        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.Llmnr,
                Title = "Desligar a resolução de nomes LLMNR",
                Category = OperationCategory.Security,
                TechnicalDescription = "Define a política EnableMulticast como 0 no cliente DNS.",
                Justification = "O LLMNR aceita respostas de qualquer computador da rede e é usado para capturar credenciais.",
                Risk = RiskLevel.Medium,
                RiskDescription = "Computadores acessados pelo nome em redes sem servidor DNS podem deixar de ser encontrados.",
                RequiresAdministrator = true,
                IsOrganizationScope = true,
                Restart = RestartRequirement.Restart,
                ExecutionMethod = "API de registro, política do cliente DNS",
                RollbackMethod = "Restaura o valor anterior ou remove o valor criado",
                Reference = new Uri(Learn + "windows/client-management/mdm/policy-csp-admx-dnsclient"),
            },
            [(RegistryManager.Access(RegistryManager.Llmnr), "0")]);

        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.RemoteRegistry,
                Title = "Desativar o serviço Registro Remoto",
                Category = OperationCategory.Security,
                TechnicalDescription = "Define a inicialização do serviço RemoteRegistry como desativada.",
                Justification = "O serviço permite alterar o registro pela rede e não é necessário em computadores pessoais.",
                Risk = RiskLevel.Medium,
                RiskDescription = "Ferramentas de administração remota podem deixar de funcionar. Se o serviço estiver em execução, só para ao reiniciar.",
                RequiresAdministrator = true,
                IsOrganizationScope = true,
                Restart = RestartRequirement.Restart,
                ExecutionMethod = "ChangeServiceConfig (advapi32.dll)",
                RollbackMethod = "Restaura o tipo de inicialização anterior",
                Reference = new Uri(Learn + "windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server"),
            },
            [(WindowsServiceManager.StartType(WindowsServiceManager.RemoteRegistry), "4")]);

        yield return new SettingOperation(
            new OperationDescriptor
            {
                Id = OperationIds.AutoPlay,
                Title = "Desligar a reprodução automática de mídias",
                Category = OperationCategory.Security,
                TechnicalDescription = "Define DisableAutoplay como 1 para o usuário atual.",
                Justification = "Evita ações automáticas ao conectar pen drives e outras mídias.",
                Risk = RiskLevel.Low,
                RiskDescription = "Mídias precisam ser abertas manualmente.",
                RequiresAdministrator = false,
                ExecutionMethod = "API de registro, mesmo valor usado pelo app Configurações",
                RollbackMethod = "Restaura o valor anterior ou remove o valor criado",
                Reference = new Uri(Learn + "windows/client-management/mdm/policy-csp-autoplay"),
            },
            [(RegistryManager.Access(RegistryManager.AutoPlay), "1")]);
    }

    private static IEnumerable<IOptimizationOperation> Integrity(SystemIntegrityChecker integrity)
    {
        var reference = new Uri(Learn + "windows-server/administration/windows-commands/sfc");
        yield return new ActionOperation(
            new OperationDescriptor
            {
                Id = OperationIds.VerifyFiles,
                Title = "Verificar arquivos do sistema",
                Category = OperationCategory.Integrity,
                TechnicalDescription = "Executa sfc /verifyonly, que compara os arquivos protegidos e não repara nada.",
                Justification = "Arquivos corrompidos causam falhas e lentidão que nenhum ajuste resolve.",
                Risk = RiskLevel.Low,
                RiskDescription = "Usa disco e CPU por vários minutos.",
                RequiresAdministrator = true,
                IsReadOnly = true,
                ExecutionMethod = "sfc.exe /verifyonly",
                RollbackMethod = null,
                Reference = reference,
            },
            () => [new("Arquivos protegidos", "Não verificados", "Verificados, sem alteração")],
            (output, token) => integrity.RunAsync(SystemIntegrity.VerifyFiles, output, token));

        yield return new ActionOperation(
            new OperationDescriptor
            {
                Id = OperationIds.RepairImage,
                Title = "Reparar a imagem do Windows",
                Category = OperationCategory.Integrity,
                TechnicalDescription = "Executa DISM /RestoreHealth, que troca componentes danificados por cópias do Windows Update.",
                Justification = "Necessário quando a verificação encontra danos que o sfc não consegue reparar.",
                Risk = RiskLevel.Medium,
                RiskDescription = "Altera componentes do sistema de forma permanente, baixa arquivos e pode levar bastante tempo. Crie um ponto de restauração antes.",
                RequiresAdministrator = true,
                IsOrganizationScope = true,
                ExecutionMethod = "Dism.exe /Online /Cleanup-Image /RestoreHealth",
                RollbackMethod = null,
                Reference = new Uri(Learn + "windows-hardware/manufacture/desktop/repair-a-windows-image"),
            },
            () => [new("Repositório de componentes", "Estado atual", "Componentes danificados substituídos")],
            (output, token) => integrity.RunAsync(SystemIntegrity.RepairImage, output, token));

        yield return new ActionOperation(
            new OperationDescriptor
            {
                Id = OperationIds.RepairFiles,
                Title = "Reparar arquivos do sistema",
                Category = OperationCategory.Integrity,
                TechnicalDescription = "Executa sfc /scannow, que substitui arquivos protegidos corrompidos.",
                Justification = "Corrige os danos apontados pela verificação de arquivos.",
                Risk = RiskLevel.Medium,
                RiskDescription = "Substitui arquivos do sistema de forma permanente. Crie um ponto de restauração antes.",
                RequiresAdministrator = true,
                IsOrganizationScope = true,
                ExecutionMethod = "sfc.exe /scannow",
                RollbackMethod = null,
                Reference = reference,
            },
            () => [new("Arquivos protegidos", "Estado atual", "Arquivos corrompidos substituídos")],
            (output, token) => integrity.RunAsync(SystemIntegrity.RepairFiles, output, token));
    }
}

public static class OptimizationProfiles
{
    public static IReadOnlyList<OptimizationProfile> All { get; } =
    [
        new("safe", "Otimização segura", "Manutenção de baixo risco, sem mudar preferências.",
            [OperationIds.TemporaryFiles, OperationIds.FlushDns, OperationIds.TcpAutoTuning, OperationIds.Retrim, OperationIds.VerifyFiles]),
        new("gaming", "Desempenho em jogos", "Reduz a concorrência por recursos durante o jogo.",
            [OperationIds.HighPerformancePlan, OperationIds.BackgroundRecording, OperationIds.ProcessPriority]),
        new("maximum", "Desempenho máximo", "Prioriza velocidade em troca de consumo de energia e efeitos visuais.",
            [
                OperationIds.HighPerformancePlan, OperationIds.BackgroundRecording, OperationIds.ProcessPriority,
                OperationIds.Animations, OperationIds.TcpAutoTuning, OperationIds.Retrim,
            ]),
        new("hardening", "Reforço de segurança", "Reduz a exposição do computador, sem foco em velocidade.",
            [
                OperationIds.Firewall, OperationIds.PuaProtection, OperationIds.InsecureGuestLogon,
                OperationIds.Llmnr, OperationIds.RemoteRegistry, OperationIds.AutoPlay,
            ]),
        new("custom", "Personalizado", "Escolha as operações uma a uma.", []),
    ];
}
