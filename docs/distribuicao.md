# Distribuição, assinatura e SmartScreen

## Instaladores

| Arquivo | Conteúdo |
|---|---|
| `Otimizador-Setup-x64.exe` | Principal. Usa o .NET Desktop Runtime 10 do computador; se faltar, oferece baixá-lo da Microsoft |
| `Otimizador-Setup-x64-completo.exe` | .NET incluído. O .NET só é atualizado junto com o aplicativo |

O instalador só executa o runtime baixado se ele tiver assinatura válida da Microsoft. Em instalação silenciosa
(`/VERYSILENT`), o download só ocorre com `/BAIXARRUNTIME`.

O destino padrão é `Program Files`, porque o aplicativo inicia uma cópia elevada de si mesmo e um usuário comum não
pode ter permissão para trocar esses arquivos. Pelo mesmo motivo, a edição principal só procura o .NET registrado no
Windows e ignora `DOTNET_ROOT` (`AppHostDotNetSearch=Global`).

A desinstalação remove o aplicativo e os atalhos. Ela oferece abrir a restauração antes e mantém
`%LOCALAPPDATA%\Otimizador`, onde estão os valores originais das configurações alteradas.

### Gerar e testar

Requer o Inno Setup 6.7.1, a mesma versão do GitHub Actions.

```powershell
.\scripts\build-installer.ps1
```

Os testes locais usam uma variante com outra identidade, por usuário e em pasta temporária:

```powershell
.\scripts\build-installer.ps1 -Teste -SemPublicar
```

```powershell
.\scripts\test-installer.ps1 -Setup .\artifacts\installer-teste\Otimizador-Setup-x64.exe
```

O instalador real, em `Program Files`, é testado no GitHub Actions, que usa uma máquina descartável.

## Por que o SmartScreen avisa

O `Otimizador.exe` da versão 0.1.0 não tem assinatura Authenticode (`NotSigned`). Sem ela, o Windows mostra
"fornecedor desconhecido", e a reputação precisa recomeçar a cada arquivo novo. Isso não é uma detecção de vírus.

Assinar identifica o fornecedor e permite acumular reputação entre versões, mas **não remove o aviso de imediato**.
Segundo a Microsoft, isso vale também para o Artifact Signing, e certificados EV já não são recomendados só para evitar
o SmartScreen. A exceção é a Microsoft Store, em que a própria Microsoft assina o pacote MSIX.

O projeto não usa ofuscação, empacotadores nem qualquer técnica para contornar o SmartScreen ou o antivírus.

## Opções de assinatura

| Opção | Para quem | Observação |
|---|---|---|
| [Microsoft Artifact Signing](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart) | Empresas em países atendidos; pessoas físicas só nos EUA e no Canadá | Cerca de US$ 10 por mês. Já integrado ao fluxo de versão |
| Certificado OV de uma autoridade certificadora | Pessoas e empresas em outros países | A chave fica em token físico ou em serviço da certificadora |
| [SignPath Foundation](https://signpath.org/) | Projetos de código aberto aprovados | Exige licença de código aberto, que este repositório ainda não tem |
| [Microsoft Store](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) | Aplicativos em MSIX | Exigiria avaliar a elevação sob demanda dentro do MSIX |

O nome do certificado precisa ser o mesmo em todas as versões e deve coincidir com `Company` em
`Directory.Build.props` e `Fornecedor` em `installer/Otimizador.iss`.

### Artifact Signing no GitHub

1. Crie a conta, valide a identidade e crie um perfil de certificado do tipo Public Trust.
2. Registre um aplicativo no Microsoft Entra com credencial federada para este repositório e dê a ele a função
   *Artifact Signing Certificate Profile Signer*.
3. Em *Settings > Secrets and variables > Actions*, crie:
   - variáveis `ARTIFACT_SIGNING_ENDPOINT`, `ARTIFACT_SIGNING_ACCOUNT` e `ARTIFACT_SIGNING_PROFILE`;
   - segredos `AZURE_CLIENT_ID`, `AZURE_TENANT_ID` e `AZURE_SUBSCRIPTION_ID`.

Não há senha armazenada: o GitHub se autentica por OpenID Connect.

A credencial federada precisa aceitar as tags de versão. Restrinja quem pode criar tags `v*` com uma regra do
repositório, porque elas acionam a assinatura.

### Certificado local ou em token

```powershell
$env:SIGNING_CERT_THUMBPRINT = "impressão digital do certificado"
```

```powershell
.\scripts\build-installer.ps1 -ExigirAssinatura
```

São assinados o `Otimizador.exe`, o instalador e o desinstalador, com SHA-256 e carimbo de tempo. As DLLs de terceiros
mantêm a condição original. O script falha se qualquer assinatura for inválida ou não tiver carimbo.

Certificados, chaves e senhas nunca entram no repositório.

## Publicar uma versão

1. Atualize `Version` em `Directory.Build.props` e acrescente a seção em `CHANGELOG.md`.
2. Envie para a `main` e espere a CI passar.
3. Crie e envie a tag, como `v0.2.0`.

O fluxo recusa uma tag diferente da versão do projeto. Versões 0.x ou sem assinatura saem como pré-lançamento, e as
notas dizem se os arquivos estão assinados.

## Se um antivírus detectar o aplicativo

1. Confira se o SHA-256 do arquivo é o publicado na Release. Se não for, apague o arquivo.
2. Atualize as definições do antivírus e verifique de novo.
3. Se a detecção continuar, envie o arquivo em
   [Submit a file for malware analysis](https://www.microsoft.com/en-us/wdsi/filesubmission) como *Software developer*,
   informando o nome da detecção e que se trata de um falso positivo.
4. Acompanhe a análise pelo número de envio. Não oriente usuários a desativar o antivírus.
