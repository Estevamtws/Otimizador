namespace Otimizador.Application.Optimization;

/// <summary>Abre no máximo uma sessão elevada por conjunto de operações e a encerra ao final.</summary>
internal sealed class ElevationScope(IPrivilegeManager privileges) : IAsyncDisposable
{
    private IElevatedSession? _session;
    private ElevationDeniedException? _denial;

    /// <summary>Retorna <c>null</c> quando a operação pode ser executada no processo atual.</summary>
    public async Task<IElevatedSession?> GetForAsync(IOptimizationOperation operation, CancellationToken cancellationToken)
    {
        if (!operation.Descriptor.RequiresAdministrator || privileges.IsElevated)
        {
            return null;
        }

        // Uma recusa vale para todo o conjunto: o usuário não deve responder ao UAC a cada item.
        if (_denial is not null)
        {
            throw new ElevationDeniedException(_denial.Message, _denial);
        }

        try
        {
            return _session ??= await privileges.OpenSessionAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ElevationDeniedException exception)
        {
            _denial = exception;
            throw;
        }
    }

    public ValueTask DisposeAsync() => _session?.DisposeAsync() ?? ValueTask.CompletedTask;
}
