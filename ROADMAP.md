# Roadmap

Situação em 24/12/2026, conferida no código. Cada fase só começa depois de a anterior compilar, passar nos testes e
ter seus limites documentados.

## Situação atual

| Área | Pronto | Falta |
|---|---|---|
| Arquitetura | Camadas, MVVM, DI, SQLite, Serilog, xUnit | Agente em segundo plano separado da interface |
| Dashboard | CPU, GPU, RAM, disco, temperaturas quando há sensor, hardware, espaço | VRAM, frequências, processos, tempo ligado, segurança, recomendações, operações recentes |
| Motor de otimização | 21 operações com ficha, prévia, autorização, backup, validação e rollback | Impacto estimado, recomendações por diagnóstico, validação em VM |
| CPU, RAM, GPU | Prioridade de processo, planos de energia | Consumo por processo, gargalos, throttling, DPC/ISR, page faults, vazamentos, preferências gráficas |
| Armazenamento | Quarentena de temporários, TRIM | SMART, análise de diretórios, estado do TRIM, atividade por processo |
| Rede | Ping ao gateway no benchmark, cache DNS, autotuning | Jitter, perda, bufferbloat, comparação de DNS, banda por processo, conexões |
| Windows Internals | 15 gerenciadores, sfc e DISM | Programas de inicialização, eventos, falhas recorrentes, CHKDSK, drivers |
| Terminal | Lista controlada, tempo real, histórico, cancelamento, elevação pontual | Comando livre do usuário, sem elevação e com confirmação |
| Modo jogo | Nada | Tudo |
| Modos de operação | Nada; intervalo de coleta é manual | Desktop, Gaming, Deep Diagnostic, coleta adaptativa |
| Segurança | 12 verificações somente leitura | TPM, BitLocker, inventário, atualizações, portas, permissões, CVEs, nível de confiança |
| Benchmark | FPS, 1% low, frametime, CPU, GPU, RAM, disco, latência; veredito por variação | 0,1% low, repetições, comparação entre modos do aplicativo |
| Backup e restauração | Individual, por perfil e total; exportação | Aviso de execução interrompida ao abrir |
| Distribuição | Instalador, metadados, preparo da assinatura, CI/CD | Certificado de assinatura |
| Configurações | Nada | Tudo, incluindo bandeja, modo compacto e animações |

## Problemas encontrados na análise

| Problema | Situação |
|---|---|
| Executável sem assinatura: causa do "fornecedor desconhecido" no SmartScreen | Processo pronto; depende de certificado |
| Metadados incompletos (empresa, descrição e direitos autorais) | Corrigido na Fase 1 |
| Release publicada sem rodar testes, com ações sem versão fixa e permissão de escrita em todo o fluxo | Corrigido na Fase 1 |
| Distribuição em `.zip` em pasta alterável pelo usuário, apesar da elevação sob demanda | Corrigido na Fase 1: instalador em `Program Files` |
| Recusar o UAC em uma restauração em lote abriria o pedido de novo a cada item | Evitado na Fase 1 |
| Testes dependiam do idioma do Windows | Corrigido na Fase 1 |
| Coleta e gráficos continuam no mesmo ritmo com a janela minimizada | Fase 2 |
| Consumo medido na primeira versão: 218 MB e 7,7% de um núcleo, com a janela aberta | Fase 2 |
| Operações nunca aplicadas em Windows real | Depende do validador em VM |

Não há binários, bancos, certificados ou credenciais versionados. O histórico Git não precisa ser reescrito.

## Fases

| Fase | Entrega | Critério de conclusão |
|---|---|---|
| **1. Distribuição** (concluída no código; CI e certificado pendentes) | Instalador, metadados, assinatura preparada, checksums, CI/CD, restauração completa | Instalar, atualizar e desinstalar testados |
| **2. Leveza** | Agente separado, modos Desktop, Gaming e Deep Diagnostic, coleta adaptativa, bandeja, painel completo | Consumo medido em cada modo e comparado às metas de 0,5% de CPU e 100 MB |
| **3. Diagnóstico e recomendações** | CPU, RAM, GPU, armazenamento e rede; recomendações com evidência, impacto e risco | Nenhuma recomendação sem dado medido |
| **4. Modo jogo** | Detecção, perfis por jogo, restauração ao fechar, 0,1% low, stuttering | Restauração testada com encerramento normal, travamento e reinício |
| **5. Central de segurança** | TPM, BitLocker, inventário, atualizações, portas, CVEs | CVE só com produto, versão e aplicabilidade conferidos |
| **6. Diagnóstico profundo** | DPC/ISR, page faults, eventos, drivers, inicialização, CHKDSK | Coletas com tempo limitado e descarte garantido |
| **7. Acabamento** | Configurações, modo compacto, comparação entre modos, terminal livre | Pronto para a versão 1.0, depois da validação em VM |

## Decisões

- **Terminal livre.** Comandos digitados pelo usuário rodarão sem elevação e com confirmação. Com privilégios, só a
  lista controlada, porque o processo elevado não deve aceitar texto arbitrário.
- **PresentMon.** A captura atual lê os mesmos eventos ETW. Na Fase 4, será comparada ao PresentMon oficial, que também
  cobre Vulkan e OpenGL.
- **HAGS.** Só diagnóstico e comparação. A troca continua nas Configurações do Windows, porque o efeito depende da
  placa e do driver.
- **Testes de rede com tráfego externo** (bufferbloat e DNS) só rodarão a pedido, informando o servidor usado.
- **Metas de consumo** são objetivos a medir, não garantias.
