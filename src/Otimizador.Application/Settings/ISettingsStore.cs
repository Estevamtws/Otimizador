using Otimizador.Domain.Operations;

namespace Otimizador.Application.Settings;

public sealed record SettingChange(string Key, string Value, string Description);

/// <summary>
/// Configurações do aplicativo. A única forma de escrita também grava o histórico, na mesma
/// transação: não há como alterar um valor sem deixar registro.
/// </summary>
public interface ISettingsStore
{
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    Task<OperationRecord> ChangeAsync(SettingChange change, CancellationToken cancellationToken = default);
}

public interface IOperationHistory
{
    /// <summary>Operações mais recentes primeiro.</summary>
    Task<IReadOnlyList<OperationRecord>> GetRecentAsync(int limit, CancellationToken cancellationToken = default);
}
