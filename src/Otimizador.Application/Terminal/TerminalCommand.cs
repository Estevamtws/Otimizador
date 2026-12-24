using System.Text.RegularExpressions;

namespace Otimizador.Application.Terminal;

/// <summary>Programa do Windows e argumentos, já separados. Nunca passa por um interpretador de comandos.</summary>
public sealed record CommandRequest(string Tool, IReadOnlyList<string> Arguments)
{
    /// <summary>Algumas ferramentas, como o sfc, escrevem em UTF-16 quando a saída é redirecionada.</summary>
    public bool UsesUtf16Output { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);

    public override string ToString() => string.Join(' ', [Tool, .. Arguments]);
}

/// <param name="Syntax">Texto exato aceito; <c>&lt;host&gt;</c> marca um parâmetro validado.</param>
public sealed record TerminalCommand(string Syntax, string Description, bool RequiresAdministrator, CommandRequest Request);

/// <summary>Interpreta a linha digitada contra a lista de comandos permitidos.</summary>
public sealed partial class TerminalCommandParser(IReadOnlyList<TerminalCommand> commands)
{
    public const string HostPlaceholder = "<host>";

    public IReadOnlyList<TerminalCommand> Commands { get; } = commands;

    /// <returns>O comando com os argumentos preenchidos, ou <c>null</c> se não for permitido.</returns>
    public TerminalCommand? Parse(string? line)
    {
        var words = (line ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var command in Commands)
        {
            var syntax = command.Syntax.Split(' ');
            if (syntax.Length != words.Length)
            {
                continue;
            }

            string? host = null;
            var matches = true;
            for (var index = 0; index < syntax.Length && matches; index++)
            {
                if (syntax[index] == HostPlaceholder)
                {
                    host = words[index];
                    matches = IsValidHost(host);
                }
                else
                {
                    matches = string.Equals(syntax[index], words[index], StringComparison.OrdinalIgnoreCase);
                }
            }

            if (matches)
            {
                return host is null ? command : command with
                {
                    Request = command.Request with
                    {
                        Arguments = [.. command.Request.Arguments.Select(argument => argument == HostPlaceholder ? host : argument)],
                    },
                };
            }
        }

        return null;
    }

    /// <summary>Nome DNS ou endereço IP. Não pode começar com "-" ou "/", que seriam lidos como opções.</summary>
    public static bool IsValidHost(string host) =>
        host.Length <= 253 && (HostName().IsMatch(host) || (host.Contains(':', StringComparison.Ordinal) && System.Net.IPAddress.TryParse(host, out _)));

    [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9\-]{0,61}[A-Za-z0-9])?(\.[A-Za-z0-9]([A-Za-z0-9\-]{0,61}[A-Za-z0-9])?)*\z")]
    private static partial Regex HostName();
}
