using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Otimizador.Application.Optimization;
using Otimizador.Application.Terminal;

namespace Otimizador.Desktop.Terminal;

public sealed partial class TerminalViewModel(TerminalService terminal, TerminalOutput output, IPrivilegeManager privileges) : ObservableObject
{
    private readonly List<string> _history = [];
    private int _historyIndex;

    public TerminalOutput Output { get; } = output;

    public IReadOnlyList<TerminalCommand> Commands => terminal.Commands;

    public string PrivilegeLabel { get; } = privileges.IsElevated
        ? "Sessão com privilégios de administrador"
        : "Sessão sem privilégios; comandos administrativos pedem permissão";

    [ObservableProperty]
    private string _commandText = string.Empty;

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var line = CommandText.Trim();
        if (line.Length == 0)
        {
            return;
        }

        if (_history.Count == 0 || _history[^1] != line)
        {
            _history.Add(line);
        }

        _historyIndex = _history.Count;
        CommandText = string.Empty;
        try
        {
            await terminal.RunAsync(line, Output, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Output.Write(OutputKind.Error, "Comando cancelado");
        }
#pragma warning disable CA1031 // A falha pertence ao comando e é mostrada no próprio terminal.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Output.Write(OutputKind.Error, exception.Message);
        }
    }

    /// <summary>Preenche a linha com um comando da lista; o usuário completa parâmetros e executa.</summary>
    [RelayCommand]
    private void UseCommand(TerminalCommand command) => CommandText = command.Syntax;

    [RelayCommand]
    private void PreviousCommand() => ShowHistory(_historyIndex - 1);

    [RelayCommand]
    private void NextCommand() => ShowHistory(_historyIndex + 1);

    [RelayCommand]
    private void Clear() => Output.Lines.Clear();

    private void ShowHistory(int index)
    {
        if (_history.Count == 0)
        {
            return;
        }

        _historyIndex = Math.Clamp(index, 0, _history.Count);
        CommandText = _historyIndex < _history.Count ? _history[_historyIndex] : string.Empty;
    }
}
