namespace Otimizador.Application.Optimization;

/// <summary>Abre no máximo uma sessão elevada por conjunto de operações e a encerra ao final.</summary>
internal sealed class ElevationScope(IPrivilegeManager privileges) : IAsyncDisposable
{
    private IElevatedSession? _session;

    /// <summary>Retorna <c>null</c> quando a operação pode ser executada no processo atual.</summary>
    public async Task<IElevatedSession?> GetForAsync(IOptimizationOperation operation, CancellationToken cancellationToken)
    {
        if (!operation.Descriptor.RequiresAdministrator || privileges.IsElevated)
        {
            return null;
        }

        return _session ??= await privileges.OpenSessionAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync() => _session?.DisposeAsync() ?? ValueTask.CompletedTask;
}
