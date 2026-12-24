using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Otimizador.Application.Benchmarking;
using Otimizador.Application.Optimization;
using Otimizador.Domain.Optimization;

namespace Otimizador.Infrastructure.Optimization;

/// <summary>Lista processos com janela e controla a prioridade do escolhido.</summary>
internal sealed class ProcessPriorityManager : IProcessCatalog
{
    private static readonly string WindowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + Path.DirectorySeparatorChar;

    public IReadOnlyList<RunningProcess> GetWindowedProcesses()
    {
        var processes = new List<RunningProcess>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.MainWindowHandle != 0 && process.Id != Environment.ProcessId && IsAllowed(process))
                    {
                        processes.Add(new RunningProcess(process.Id, process.ProcessName, process.MainWindowTitle));
                    }
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
                {
                    // Processo protegido ou já encerrado.
                }
            }
        }

        return [.. processes.OrderBy(process => process.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Exclui componentes do Windows e processos a que o usuário não tem acesso.</summary>
    internal static bool IsAllowed(Process process) =>
        process.MainModule?.FileName is { } path && !path.StartsWith(WindowsDirectory, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Eleva o processo escolhido para "Acima do normal". "Tempo real" e "Alta" não são oferecidas porque
/// podem privar o sistema de CPU. O efeito termina com o processo.
/// </summary>
internal sealed class ProcessPriorityOperation(OperationDescriptor descriptor) : IOptimizationOperation
{
    private const ProcessPriorityClass Desired = ProcessPriorityClass.AboveNormal;

    public OperationDescriptor Descriptor { get; } = descriptor;

    public PrerequisiteResult CheckPrerequisites(OperationContext context)
    {
        if (context.TargetProcessId is not { } id)
        {
            return PrerequisiteResult.NotMet("Selecione o jogo ou aplicativo em execução");
        }

        try
        {
            using var process = Process.GetProcessById(id);
            return ProcessPriorityManager.IsAllowed(process)
                ? PrerequisiteResult.Met
                : PrerequisiteResult.NotMet("Processos do Windows não podem ser alterados");
        }
        catch (Exception exception) when (exception is ArgumentException or Win32Exception or InvalidOperationException)
        {
            return PrerequisiteResult.NotMet("O processo foi encerrado ou não permite acesso");
        }
    }

    public Task<OperationPreview> PreviewAsync(OperationContext context, CancellationToken cancellationToken)
    {
        using var process = Process.GetProcessById(context.TargetProcessId!.Value);
        var priority = process.PriorityClass;
        var state = JsonSerializer.Serialize(new State(process.Id, process.StartTime.ToUniversalTime().Ticks, process.ProcessName, priority));
        var change = new PlannedChange($"Prioridade de {process.ProcessName} ({process.Id})", Describe(priority), Describe(Desired));
        return Task.FromResult(new OperationPreview([change], state, priority is Desired or ProcessPriorityClass.High or ProcessPriorityClass.RealTime, state));
    }

    public Task ApplyAsync(
        OperationContext context, string originalState, IOperationOutput output, CancellationToken cancellationToken)
    {
        using var process = Find(Parse(originalState)) ?? throw new InvalidOperationException("O processo foi encerrado.");
        process.PriorityClass = Desired;
        output.Write(OutputKind.Standard, $"{process.ProcessName}: {Describe(Desired)}");
        return Task.CompletedTask;
    }

    public Task<ValidationResult> ValidateAsync(
        OperationContext context, string originalState, CancellationToken cancellationToken)
    {
        using var process = Find(Parse(originalState));

        // Processo encerrado: a prioridade deixou de existir, então não há alteração externa a proteger.
        return Task.FromResult(process is null ? new ValidationResult(true, "O processo já foi encerrado")
            : process.PriorityClass == Desired ? new ValidationResult(true, "Prioridade confirmada por nova leitura")
            : new ValidationResult(false, $"A prioridade está em \"{Describe(process.PriorityClass)}\""));
    }

    public Task RollbackAsync(string originalState, IOperationOutput output, CancellationToken cancellationToken)
    {
        var state = Parse(originalState);
        using var process = Find(state);
        if (process is null)
        {
            output.Write(OutputKind.Information, "O processo já foi encerrado; não há prioridade a restaurar.");
            return Task.CompletedTask;
        }

        process.PriorityClass = state.Priority;
        return Task.CompletedTask;
    }

    private static State Parse(string originalState)
    {
        var state = JsonSerializer.Deserialize<State>(originalState) ?? throw new InvalidDataException("Estado original vazio.");
        return Enum.IsDefined(state.Priority) && state.Priority != ProcessPriorityClass.RealTime
            ? state
            : throw new InvalidDataException("Prioridade original inválida.");
    }

    /// <summary>Confere o horário de início, porque o Windows reaproveita identificadores.</summary>
    private static Process? Find(State state)
    {
        Process? process = null;
        try
        {
            process = Process.GetProcessById(state.Id);
            if (process.StartTime.ToUniversalTime().Ticks == state.StartTicks)
            {
                return process;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // Encerrado.
        }

        process?.Dispose();
        return null;
    }

    private static string Describe(ProcessPriorityClass priority) => priority switch
    {
        ProcessPriorityClass.Idle => "Baixa",
        ProcessPriorityClass.BelowNormal => "Abaixo do normal",
        ProcessPriorityClass.Normal => "Normal",
        ProcessPriorityClass.AboveNormal => "Acima do normal",
        ProcessPriorityClass.High => "Alta",
        _ => "Tempo real",
    };

    private sealed record State(int Id, long StartTicks, string Name, ProcessPriorityClass Priority);
}
