# Arquitetura

## Camadas

```
Desktop (WPF, MVVM) ──► Application ──► Domain
        │                    ▲
        └──► Infrastructure ─┘
```

| Projeto | Responsabilidade |
|---|---|
| `Otimizador.Domain` | Modelos e regras puras: leituras, saúde, operações, benchmark e achados de segurança |
| `Otimizador.Application` | Casos de uso e contratos: monitoramento, motor de otimização, terminal, benchmark e configurações |
| `Otimizador.Infrastructure` | Windows (PDH, ETW, Win32, WMI, COM, LibreHardwareMonitor), elevação e SQLite |
| `Otimizador.Desktop` | Interface e raiz de composição (`App.xaml.cs`) |

`Domain` e `Application` têm alvo `net10.0`, sem dependência do Windows. O Desktop só usa a
Infrastructure na composição.

## Fontes das métricas

| Métrica | Fonte | Observação |
|---|---|---|
| CPU | PDH `% Processor Utility` | Mesma métrica do Gerenciador de Tarefas |
| GPU | PDH `GPU Engine` | Mecanismo mais ocupado entre todos os adaptadores |
| Memória | `GlobalMemoryStatusEx` | |
| Disco | PDH `PhysicalDisk` | Tempo ativo do disco mais ocupado; leitura e gravação somadas |
| Espaço | `DriveInfo` | Somente volumes fixos |
| Temperaturas | LibreHardwareMonitor | Ver limitações |
| Identificação | WMI/CIM | Consultada uma vez, na abertura |

Os contadores PDH usam nomes em inglês, que funcionam em qualquer idioma do Windows.

## Decisões

- **Dado ausente nunca vira zero.** `Reading` guarda o valor ou o motivo da ausência, e a interface mostra
  o motivo. Itens sem leitura aparecem como não avaliados no estado geral.
- **Falhas isoladas.** Cada fonte falha sozinha. O log recebe só a primeira falha consecutiva.
- **Alteração sem registro não existe.** `ISettingsStore.ChangeAsync` é a única escrita de configuração e grava
  valor e histórico na mesma transação. Um gatilho do SQLite impede editar o histórico.
- **Elevação pontual.** O manifesto usa `asInvoker`; veja [motor-de-otimizacao.md](motor-de-otimizacao.md).
- **Sem nota de saúde.** O estado geral usa limites explícitos, definidos em `HealthEvaluator`.

## Dependências

Versões centralizadas em `Directory.Packages.props`. A auditoria do NuGet cobre dependências transitivas e,
como avisos são tratados como erros, uma vulnerabilidade conhecida quebra a compilação.

- Pacotes `Microsoft.*` e `Serilog.Extensions.*` ficam na linha 10.x, a do .NET 10 LTS.
- `TraceEvent` (MIT) lê os eventos ETW do benchmark.
- LibreHardwareMonitorLib tem licença MPL-2.0; as demais dependências diretas usam MIT, Apache-2.0 ou BSD-3-Clause.
- Os testes usam xUnit v3 com Microsoft.Testing.Platform, exigido no SDK 10 (ver `global.json`).

## Limitações conhecidas

- **Temperatura da CPU** requer o driver PawnIO e execução como administrador. O aplicativo não instala o driver.
- **Temperatura de disco e GPU** depende do hardware e das permissões.
- Os limites de temperatura são gerais e não refletem a especificação de cada modelo.
- O histórico de métricas fica em memória e cobre os últimos 5 minutos.
- O histórico de preferências já é gravado, mas ainda não tem tela de consulta.

## Como adicionar um módulo

1. Regras em `Domain`, contratos e casos de uso em `Application`, acesso ao Windows em `Infrastructure`.
2. Registre as implementações em `AddInfrastructure`.
3. Crie view e view model em uma pasta própria no Desktop, com um `DataTemplate` em `MainWindow.xaml`.
4. Troque o item `Planned(...)` correspondente em `MainViewModel`.
