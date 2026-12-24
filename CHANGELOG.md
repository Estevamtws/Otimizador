# Changelog

Formato baseado em [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/), com
[versionamento semântico](https://semver.org/lang/pt-BR/).

## [0.2.0]

### Adicionado

- Instalador para Windows, com atualização, desinstalação e instalação consentida do .NET Desktop Runtime.
- Instalador completo, com o .NET incluído, para computadores sem o runtime.
- Restauração de todas as alterações, ou de um perfil inteiro, pelo Histórico.
- Atalho "Restaurar configurações", também oferecido ao desinstalar.
- Checksums SHA-256 e preparo para assinatura digital.

### Alterado

- Os executáveis informam fornecedor, descrição e direitos autorais.
- O aplicativo instalado ignora um .NET indicado por variáveis de ambiente do usuário.

### Limitações

- Sem assinatura digital: o SmartScreen pode exibir "O Windows protegeu o computador".
- As otimizações ainda não foram validadas em um Windows real; use primeiro em uma máquina virtual.

## [0.1.0]

- Primeira versão pública: painel, motor de otimização, terminal, benchmark, histórico e auditoria de segurança.
