using Otimizador.Domain.Security;

namespace Otimizador.Application.Security;

/// <summary>Auditoria defensiva e somente leitura deste computador.</summary>
public interface ISecurityAuditor
{
    Task<IReadOnlyList<AuditFinding>> AuditAsync(CancellationToken cancellationToken);
}
