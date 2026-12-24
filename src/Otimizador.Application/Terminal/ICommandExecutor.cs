using Otimizador.Application.Optimization;

namespace Otimizador.Application.Terminal;

public interface ICommandExecutor
{
    /// <summary>Executa e transmite a saída linha a linha. O cancelamento encerra a árvore de processos.</summary>
    /// <returns>Código de saída.</returns>
    Task<int> RunAsync(CommandRequest request, IOperationOutput output, CancellationToken cancellationToken);
}

/// <summary>Executa uma linha do terminal, com elevação quando o comando exigir.</summary>
public sealed class TerminalService(TerminalCommandParser parser, ICommandExecutor executor, IPrivilegeManager privileges)
{
    public IReadOnlyList<TerminalCommand> Commands => parser.Commands;

    public async Task RunAsync(string line, IOperationOutput output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (parser.Parse(line) is not { } command)
        {
            output.Write(OutputKind.Error, "Comando não permitido. Este terminal aceita somente os comandos da lista.");
            return;
        }

        if (command.RequiresAdministrator && !privileges.IsElevated)
        {
            await using var session = await privileges.OpenSessionAsync(cancellationToken).ConfigureAwait(false);
            await session.RunTerminalCommandAsync(line, output, cancellationToken).ConfigureAwait(false);
            return;
        }

        await RunAsync(command, executor, output, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Usado também pelo processo elevado, depois de interpretar a linha novamente.</summary>
    public static async Task RunAsync(
        TerminalCommand command, ICommandExecutor executor, IOperationOutput output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(output);
        var exitCode = await executor.RunAsync(command.Request, output, cancellationToken).ConfigureAwait(false);
        output.Write(exitCode == 0 ? OutputKind.Information : OutputKind.Error, $"Código de saída: {exitCode}");
    }
}
