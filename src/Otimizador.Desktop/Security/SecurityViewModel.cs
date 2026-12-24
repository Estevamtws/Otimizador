using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Otimizador.Application.Security;
using Otimizador.Desktop.Common;
using Otimizador.Domain.Security;

namespace Otimizador.Desktop.Security;

public sealed record FindingItem(AuditFinding Finding)
{
    public string Status => Finding.Status switch
    {
        AuditStatus.Passed => "Adequado",
        AuditStatus.NeedsAttention => "Pede atenção",
        _ => "Não determinado",
    };

    public string Severity => Finding.Severity switch
    {
        AuditSeverity.Critical => "Crítica",
        AuditSeverity.High => "Alta",
        AuditSeverity.Medium => "Média",
        _ => "Baixa",
    };

    public string? Recommendation => Finding.Status == AuditStatus.Passed ? null
        : Finding.OperationId is null ? Finding.Recommendation
        : $"{Finding.Recommendation} Disponível em Otimização, perfil Reforço de segurança.";
}

public sealed partial class SecurityViewModel(ISecurityAuditor auditor) : ObservableObject, IActivatable
{
    [ObservableProperty]
    private IReadOnlyList<FindingItem> _findings = [];

    [ObservableProperty]
    private string _summary = "Verificando";

    public Task ActivateAsync() => Findings.Count == 0 ? AuditCommand.ExecuteAsync(null) : Task.CompletedTask;

    [RelayCommand]
    private async Task AuditAsync()
    {
        Findings = [.. (await auditor.AuditAsync(CancellationToken.None)).Select(finding => new FindingItem(finding))];
        var attention = Findings.Count(item => item.Finding.Status == AuditStatus.NeedsAttention);
        var unknown = Findings.Count(item => item.Finding.Status == AuditStatus.Unknown);
        Summary = $"{Findings.Count} verificações. Pedem atenção: {attention}. Não determinadas: {unknown}. Verificado às {DateTime.Now:HH:mm}.";
    }
}
