# Windows Optimization Engine

## Fluxo de uma operação

```
prévia → autorização → nova conferência → backup → aplicação → validação → registro
                                                       └── falha → rollback → para as seguintes
```

- `OptimizationPlan.Authorize` é a única forma de obter um plano executável. Ele vale uma vez, por 10 minutos.
- Operações irreversíveis exigem confirmação própria.
- Se o sistema mudou depois da prévia, a execução é recusada.
- O valor original é gravado antes da mudança, e um gatilho do SQLite impede alterá-lo.
- O rollback detecta mudanças feitas por outros programas e pede confirmação antes de sobrescrevê-las.

## Componentes

| Componente | Função |
|---|---|
| `PowerShellExecutor` | Executa somente scripts constantes, definidos em `PowerShellScript` |
| `CommandExecutor` | Ferramentas permitidas do System32, sem interpretador; cancelamento e limite de tempo |
| `RegistryManager` | Quatro valores permitidos; sem limpeza nem chaves arbitrárias |
| `WindowsServiceManager` | Tipo de inicialização do Registro Remoto; recusa serviços essenciais |
| `ProcessPriorityManager` | Lista processos e define "Acima do normal" |
| `NetworkOptimizer` | Ajuste automático de TCP e cache DNS |
| `StorageOptimizer` | Quarentena de temporários e TRIM |
| `PowerPlanManager` | Plano ativo e economia do PCI Express |
| `ScheduledTaskManager` | Tarefa Compatibility Appraiser |
| `SystemIntegrityChecker` | sfc, DISM e ponto de restauração |
| `SecurityAuditor` | 12 verificações somente leitura |
| `PerformanceTraceManager` | Quadros por ETW (DXGI e Direct3D 9) |
| `BackupManager` | Grava o estado original e exporta em JSON |
| `RollbackManager` | Restaura e confere |
| `PrivilegeManager` | Elevação pontual |

As fichas das operações, com justificativa, risco e referência, ficam em `WindowsOperationCatalog`. Os perfis, em
`OptimizationProfiles`, apenas pré-selecionam operações do catálogo.

## Elevação

O aplicativo cria um canal nomeado de uso único e abre a si mesmo com `runas`. O processo elevado:

- recebe identificadores do catálogo, nunca comandos livres;
- refaz as verificações de compatibilidade e de computador gerenciado;
- interpreta de novo as linhas do terminal contra a lista permitida;
- termina quando o canal fecha.

Operações administrativas nunca alteram `HKCU`, porque o UAC pode usar outra conta.

## Computadores gerenciados

Em domínio, Entra ID ou MDM, operações que mudam políticas ou configurações do sistema ficam bloqueadas. Se a
detecção falhar, o computador é tratado como gerenciado.

## Benchmark

Mede o sistema sob a carga que o usuário executar, uma amostra por segundo. O resultado só é chamado de melhora ou
piora quando a diferença supera o maior desvio padrão das duas medições e 3%. Isso reduz falsos ganhos, mas não
substitui repetir a mesma cena várias vezes.

- 1% low: FPS equivalente à média do 1% de quadros mais lentos, em segmentos de ao menos 100 quadros.
- Latência: ping ao gateway local, com resolução de 1 ms. Não mede a latência até servidores de jogos.
- Jogos em Vulkan ou OpenGL podem não gerar os eventos usados.
- Com quadros gerados por IA ou apresentação composta, o valor pode diferir do PresentMon.

## O que ficou de fora

- Desligar Integridade da memória, Defender, firewall ou atualizações: reduz a segurança.
- Ajustes de Nagle (`TcpAckFrequency`) e outros valores de registro sem documentação da Microsoft.
- Forçar o Modo de Jogo pelo registro: já vem ligado, e não há documentação oficial do valor.
- Limpeza de registro.

A exceção é a gravação em segundo plano: a recomendação é da Xbox, mas o valor de registro não é documentado. A
ficha da operação informa isso.

## Não validado

- Aplicação e rollback em um Windows real, com exceção da prioridade de um processo criado pelos testes.
- Janela do UAC e processo auxiliar com privilégios. O protocolo foi testado sem elevação.
- Captura ETW com um jogo. Os identificadores dos eventos foram conferidos no manifesto do Windows 11 26200.
- Windows 10.

## Adicionar uma operação

1. Escreva um `ISettingAccessor` (leitura, escrita e valores válidos) ou use `ActionOperation` para ações sem estado.
2. Inclua a ficha completa em `WindowsOperationCatalog`, com referência oficial.
3. Se for administrativa, não altere dados do usuário. Se mudar o sistema, marque `IsOrganizationScope`.
4. Rode os testes e o validador em VM antes de incluí-la em um perfil.
