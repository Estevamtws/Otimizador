using System.Security;
using Otimizador.Application.Optimization;

namespace Otimizador.Infrastructure.Optimization;

/// <summary>Habilita e desabilita tarefas permitidas, pela API COM do Agendador de Tarefas.</summary>
internal static class ScheduledTaskManager
{
    public const string CompatibilityAppraiser = @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser";

    public static readonly IReadOnlyList<string> AllowedTasks = [CompatibilityAppraiser];

    public static ISettingAccessor Enabled(string taskPath) =>
        AllowedTasks.Contains(taskPath) ? new Accessor(taskPath) : throw new SecurityException($"Tarefa fora da lista: {taskPath}");

    /// <summary>A tarefa varia entre versões do Windows e pode não ser visível sem privilégios.</summary>
    public static bool Exists(string taskPath)
    {
        try
        {
            return GetTask(taskPath) is not null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    private static dynamic GetTask(string taskPath)
    {
        var type = Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!;
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        var separator = taskPath.LastIndexOf('\\');
        return service.GetFolder(taskPath[..separator]).GetTask(taskPath[(separator + 1)..]);
    }

    private sealed class Accessor(string taskPath) : ISettingAccessor
    {
        public string Target => $"Tarefa agendada {taskPath}";

        public Task<string?> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult<string?>((bool)GetTask(taskPath).Enabled ? "1" : "0");

        public Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken)
        {
            if (!IsValid(value))
            {
                throw new InvalidDataException($"Estado de tarefa não permitido: {value}");
            }

            GetTask(taskPath).Enabled = value == "1";
            return Task.CompletedTask;
        }

        public bool IsValid(string? value) => value is "0" or "1";

        public string Describe(string? value) => value == "1" ? "Habilitada" : "Desabilitada";
    }
}
