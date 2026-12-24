# Otimizador

Aplicativo desktop para Windows 10 e 11 de monitoramento, otimização reversível e auditoria defensiva de segurança.

Nada é alterado no Windows sem prévia e autorização. Cada execução salva antes o valor original, confere o
resultado e fica no Histórico, de onde pode ser desfeita quando a operação permitir.

## Executar

Requer o SDK do .NET 10 (faixa 10.0.3xx ou superior).

```powershell
dotnet build
dotnet test --project tests/Otimizador.UnitTests
dotnet run --project src/Otimizador.Desktop
```

Se o `dotnet` estiver em `%USERPROFILE%\.dotnet` e fora do PATH, ajuste a sessão antes:

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"; $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
```

Para rodar só parte dos testes, use `--filter-not-trait "Categoria=Integracao"` (sem acesso ao Windows real)
ou `--filter-trait "Categoria=Integracao"`. Nenhum teste aplica otimizações ao computador.

### Gerar o executável

```powershell
dotnet publish src/Otimizador.Desktop -p:PublishProfile=win-x64
```

O resultado fica em `dist\Otimizador`, com o .NET incluído (Windows de 64 bits). Distribua a pasta inteira: o
`Otimizador.exe` depende das DLLs ao lado dele. O executável não tem assinatura digital, então o SmartScreen pode
exibir um aviso em outros computadores.

### Operações administrativas

O aplicativo roda sem privilégios e pede permissão (UAC) só quando uma operação exige. Para usar essas operações,
instale a pasta em um local que só administradores possam alterar, como `C:\Program Files\Otimizador`.

## Validar em máquina virtual

As operações ainda **não foram aplicadas em um Windows real**. Antes de usá-las no computador principal, rode o
validador em uma VM descartável, com snapshot. Ele aplica, confere, desfaz e compara cada operação, e se recusa
a funcionar em computador físico.

```powershell
dotnet publish tests/Otimizador.VmValidation -c Release -r win-x64 --self-contained -o vm/validador
dotnet publish src/Otimizador.Desktop -p:PublishProfile=win-x64
```

Use uma VM com Windows 10 (build 19045) ou 11, fora de domínio e de Intune; em computador gerenciado, as operações
de sistema ficam bloqueadas. Copie as pastas `vm` e `dist` para ela, crie um snapshot e, em um PowerShell de administrador
aberto em `vm\validador`, execute:

```powershell
.\Otimizador.VmValidation.exe --alterar-esta-vm | Tee-Object resultado.txt
```

Acrescente `--incluir-irreversiveis` para testar também TRIM, DNS, sfc, DISM e ponto de restauração.

## Dados locais

Tudo fica em `%LOCALAPPDATA%\Otimizador`: o banco `otimizador.db`, a pasta `logs` (um arquivo por dia, até 14
arquivos) e a pasta `quarentena`. O aplicativo não envia dados. Alguns comandos acessam a rede por natureza:
ping, tracert, nslookup e o reparo do DISM, que usa o Windows Update.

## Estado dos módulos

| Módulo | Estado |
|---|---|
| Painel e monitoramento | Pronto |
| Windows Optimization Engine: operações, perfis, terminal, benchmark, histórico | Implementado; falta validar em VM |
| Segurança | Auditoria de configurações pronta; faltam inventário, portas e CVEs |
| Modo jogo | Pendente: detecção de jogos, perfis por jogo e restauração ao fechar |
| Configurações | Pendente |

Detalhes técnicos e limitações: [docs/arquitetura.md](docs/arquitetura.md) e
[docs/motor-de-otimizacao.md](docs/motor-de-otimizacao.md).
