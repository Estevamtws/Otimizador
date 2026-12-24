using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;

namespace Otimizador.Infrastructure.Execution;

/// <summary>Script constante, definido em tempo de compilação. Não aceita texto de fora desta classe.</summary>
internal sealed class PowerShellScript
{
    public static readonly PowerShellScript ListRunningServices = new(
        "Get-Service | Where-Object Status -eq 'Running' | Sort-Object DisplayName | Format-Table Name, DisplayName -AutoSize | Out-String -Width 160");

    public static readonly PowerShellScript ListVolumes = new(
        "Get-Volume | Format-Table DriveLetter, FileSystemLabel, FileSystemType, HealthStatus, SizeRemaining, Size -AutoSize | Out-String -Width 160");

    private static readonly PowerShellScript[] PuaProtection =
    [
        new("Set-MpPreference -PUAProtection Disabled"),
        new("Set-MpPreference -PUAProtection Enabled"),
        new("Set-MpPreference -PUAProtection AuditMode"),
    ];

    private PowerShellScript(string text) => Text = text;

    public string Text { get; }

    /// <param name="mode">0 desativada, 1 ativada, 2 auditoria.</param>
    public static PowerShellScript SetPuaProtection(int mode) => PuaProtection[mode];

    public CommandRequest ToRequest() => new(
        "powershell", ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", $"$ErrorActionPreference = 'Stop'; {Text}"]);
}

/// <summary>Alternativa para o que não tem API nativa adequada. Não altera a política de execução.</summary>
internal sealed class PowerShellExecutor(ICommandExecutor commands)
{
    public async Task RunAsync(PowerShellScript script, IOperationOutput output, CancellationToken cancellationToken)
    {
        var exitCode = await commands.RunAsync(script.ToRequest(), output, cancellationToken).ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"O PowerShell terminou com código {exitCode}.");
        }
    }
}
