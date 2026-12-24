using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Otimizador.Application.Optimization;
using Otimizador.Desktop.Common;
using Otimizador.Desktop.Terminal;
using Otimizador.Domain.Optimization;

namespace Otimizador.Desktop.History;

public sealed record ExecutionItem(ExecutionRecord Record)
{
    public override string ToString() => $"{Record.Title}, {Status}, {When}";

    public string When => $"{Record.StartedAt.LocalDateTime:dd/MM/yyyy HH:mm:ss}";

    public string Status => Record.Status switch
    {
        ExecutionStatus.Started => "Interrompida ou em andamento",
        ExecutionStatus.Applied => "Aplicada",
        ExecutionStatus.Failed => "Falhou",
        ExecutionStatus.Cancelled => "Cancelada",
        ExecutionStatus.Reverted => "Desfeita",
        ExecutionStatus.RevertedAfterFailure => "Falhou e foi desfeita",
        _ => "Falha ao desfazer",
    };
}

/// <summary>Escolha do arquivo de exportação; separada para manter o view model testável.</summary>
public interface IExportFilePicker
{
    string? PickExportPath();
}

internal sealed class ExportFilePicker : IExportFilePicker
{
    public string? PickExportPath()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Arquivo JSON (*.json)|*.json",
            FileName = $"otimizador-backup-{DateTime.Now:yyyyMMdd-HHmm}.json",
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}

public sealed partial class HistoryViewModel(
    IExecutionRepository repository,
    RollbackManager rollback,
    BackupManager backup,
    IExportFilePicker picker,
    TerminalOutput output) : ObservableObject, IActivatable
{
    private const int VisibleRecords = 200;

    [ObservableProperty]
    private IReadOnlyList<ExecutionItem> _items = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand), nameof(RequestUndoProfileCommand))]
    private ExecutionItem? _selected;

    /// <summary>O valor mudou fora do aplicativo; desfazer de novo confirma a sobrescrita.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UndoLabel))]
    private bool _needsOverwriteConfirmation;

    [ObservableProperty]
    private string? _message;

    public string UndoLabel => NeedsOverwriteConfirmation ? "Restaurar mesmo assim" : "Desfazer selecionada";

    public async Task ActivateAsync()
    {
        var selectedId = Selected?.Record.Id;
        Items = [.. (await repository.GetRecentAsync(VisibleRecords)).Select(record => new ExecutionItem(record))];
        Selected = Items.FirstOrDefault(item => item.Record.Id == selectedId);
    }

    partial void OnSelectedChanged(ExecutionItem? value) => NeedsOverwriteConfirmation = false;

    private bool CanUndo() => Selected?.Record.CanRollback == true;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task UndoAsync()
    {
        var record = Selected!.Record;
        var overwrite = NeedsOverwriteConfirmation;
        try
        {
            var result = await Task.Run(() => rollback.RollbackAsync(record.Id, overwrite, output, CancellationToken.None));
            Message = result.Outcome == RollbackOutcome.ChangedExternally
                ? $"O valor mudou depois da execução: {result.Message}. Restaurar vai sobrescrever essa mudança."
                : result.Message;
            await ActivateAsync();
            NeedsOverwriteConfirmation = result.Outcome == RollbackOutcome.ChangedExternally;
        }
#pragma warning disable CA1031 // Mostra a falha ao usuário.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Message = exception.Message;
        }
    }

    /// <summary>Pergunta exibida antes de uma restauração em lote; <c>null</c> quando não há uma pendente.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming))]
    private string? _confirmation;

    private string? _pendingProfile;

    public bool IsConfirming => Confirmation is not null;

    [RelayCommand]
    private Task RequestUndoAllAsync() => RequestAsync(null);

    [RelayCommand(CanExecute = nameof(CanUndoProfile))]
    private Task RequestUndoProfileAsync() => RequestAsync(Selected!.Record.Profile);

    private bool CanUndoProfile() => Selected is not null;

    private async Task RequestAsync(string? profile)
    {
        var pending = await rollback.GetPendingAsync(profile, CancellationToken.None);
        _pendingProfile = profile;
        Message = pending.Count == 0 ? "Não há alterações a desfazer." : null;
        Confirmation = pending.Count == 0 ? null
            : $"Restaurar os valores originais de {pending.Count} execução(ões){(profile is null ? string.Empty : $" do perfil {profile}")}?";
    }

    [RelayCommand]
    private void CancelBulk() => Confirmation = null;

    [RelayCommand]
    private async Task ConfirmBulkAsync()
    {
        try
        {
            var profile = _pendingProfile;
            var results = await Task.Run(() => rollback.RollbackAllAsync(profile, output, CancellationToken.None));
            var reverted = results.Count(result => result.Outcome == RollbackOutcome.Reverted);
            var changed = results.Count(result => result.Outcome == RollbackOutcome.ChangedExternally);
            var failure = results.FirstOrDefault(result => result.Outcome == RollbackOutcome.Failed);
            Message = $"{reverted} de {results.Count} restaurada(s)."
                + (changed > 0 ? $" {changed} mantida(s), porque o valor mudou depois; desfaça uma a uma para confirmar." : string.Empty)
                + (failure is null ? string.Empty : $" {failure.Message}");
        }
#pragma warning disable CA1031 // Mostra a falha ao usuário.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Message = exception.Message;
        }
        finally
        {
            Confirmation = null;
        }

        await ActivateAsync();
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (picker.PickExportPath() is not { } path)
        {
            return;
        }

        try
        {
            await using var file = File.Create(path);
            await backup.ExportAsync(file);
            Message = $"Backup exportado para {path}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Message = $"Falha ao exportar: {exception.Message}";
        }
    }
}
