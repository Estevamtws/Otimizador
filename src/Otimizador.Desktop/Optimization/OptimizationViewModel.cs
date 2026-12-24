using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Otimizador.Application.Benchmarking;
using Otimizador.Application.Optimization;
using Otimizador.Desktop.Common;
using Otimizador.Desktop.Terminal;
using Otimizador.Domain.Optimization;

namespace Otimizador.Desktop.Optimization;

public sealed partial class OperationItemViewModel(OperationDescriptor descriptor) : ObservableObject
{
    public OperationDescriptor Descriptor { get; } = descriptor;

    public string RiskLabel => Descriptor.Risk switch
    {
        RiskLevel.Low => "Risco baixo",
        RiskLevel.Medium => "Risco médio",
        _ => "Risco alto",
    };

    public string PrivilegeLabel => Descriptor.RequiresAdministrator ? "Administrador" : "Usuário padrão";

    public string RollbackLabel => Descriptor.RollbackMethod
        ?? (Descriptor.IsReadOnly ? "Não se aplica: apenas lê o sistema" : "Não pode ser desfeita pelo aplicativo");

    public string RestartLabel => Descriptor.Restart switch
    {
        RestartRequirement.Restart => "Requer reiniciar o computador",
        RestartRequirement.SignOut => "Requer sair e entrar novamente",
        _ => "Efeito imediato",
    };

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel), nameof(IsReady))]
    private PlanItem? _plan;

    public bool IsReady => Plan?.Status == PlanItemStatus.Ready;

    public string StatusLabel => Plan?.Status switch
    {
        PlanItemStatus.Ready => "Disponível",
        PlanItemStatus.AlreadyApplied => "Já aplicada",
        PlanItemStatus.Blocked => "Bloqueada",
        _ => "Verificando",
    };
}

/// <summary>Item da revisão; o irreversível precisa de confirmação própria.</summary>
public sealed partial class ReviewItemViewModel(PlanItem plan) : ObservableObject
{
    public OperationItemViewModel Operation { get; } = new(plan.Descriptor) { Plan = plan };

    public bool RequiresAcknowledgement => Operation.Descriptor.RequiresAcknowledgement;

    [ObservableProperty]
    private bool _isAcknowledged;
}

public sealed partial class OptimizationViewModel : ObservableObject, IActivatable
{
    private readonly OptimizationEngine _engine;
    private readonly IProcessCatalog _processCatalog;
    private readonly TerminalOutput _output;
    private OptimizationPlan? _plan;

    public OptimizationViewModel(
        OptimizationEngine engine,
        IOperationCatalog catalog,
        IReadOnlyList<OptimizationProfile> profiles,
        IProcessCatalog processCatalog,
        IWindowsEnvironment environment,
        TerminalOutput output)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(environment);
        _engine = engine;
        _processCatalog = processCatalog;
        _output = output;
        Profiles = profiles;
        Operations = [.. catalog.Operations.Select(operation => new OperationItemViewModel(operation.Descriptor))];
        foreach (var operation in Operations)
        {
            operation.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(OperationItemViewModel.IsSelected) or nameof(OperationItemViewModel.Plan))
                {
                    ReviewCommand.NotifyCanExecuteChanged();
                }
            };
        }

        _selectedOperation = Operations[0];
        _selectedProfile = profiles[0];
        ManagedNotice = environment.IsOrganizationManaged
            ? "Este computador é gerenciado por uma organização. Alterações de sistema estão bloqueadas; consulte a equipe de TI antes de mudar preferências."
            : null;
    }

    public IReadOnlyList<OptimizationProfile> Profiles { get; }

    public IReadOnlyList<OperationItemViewModel> Operations { get; }

    public string? ManagedNotice { get; }

    [ObservableProperty]
    private OptimizationProfile _selectedProfile;

    [ObservableProperty]
    private OperationItemViewModel _selectedOperation;

    [ObservableProperty]
    private IReadOnlyList<RunningProcess> _processes = [];

    [ObservableProperty]
    private RunningProcess? _selectedProcess;

    [ObservableProperty]
    private IReadOnlyList<ReviewItemViewModel>? _review;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReviewCommand), nameof(ApplyCommand))]
    private bool _isBusy;

    public async Task ActivateAsync()
    {
        if (IsBusy || Review is not null)
        {
            return;
        }

        var selectedId = SelectedProcess?.Id;
        Processes = await Task.Run(_processCatalog.GetWindowedProcesses);
        SelectedProcess = Processes.FirstOrDefault(process => process.Id == selectedId);
        await RefreshAsync();
    }

    partial void OnSelectedProfileChanged(OptimizationProfile value) => SelectProfile();

    partial void OnSelectedProcessChanged(RunningProcess? value)
    {
        if (!IsBusy)
        {
            _ = RefreshAsync();
        }
    }

    /// <summary>Atualiza a prévia de todas as operações. Apenas leitura.</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        IsBusy = true;
        try
        {
            var plan = await Task.Run(() => _engine.PlanAsync(
                string.Empty, [.. Operations.Select(item => item.Descriptor.Id)], SelectedProcess?.Id, CancellationToken.None));
            foreach (var item in Operations)
            {
                item.Plan = plan.Items.First(planned => planned.Descriptor.Id == item.Descriptor.Id);
            }

            SelectProfile();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SelectProfile()
    {
        foreach (var item in Operations)
        {
            item.IsSelected = item.IsReady
                && (SelectedProfile.IsCustom ? item.IsSelected : SelectedProfile.OperationIds.Contains(item.Descriptor.Id));
        }
    }

    private bool CanReview() => !IsBusy && Operations.Any(item => item is { IsSelected: true, IsReady: true });

    [RelayCommand(CanExecute = nameof(CanReview))]
    private async Task ReviewAsync()
    {
        IsBusy = true;
        try
        {
            Message = null;
            string[] ids = [.. Operations.Where(item => item is { IsSelected: true, IsReady: true }).Select(item => item.Descriptor.Id)];
            _plan = await Task.Run(() => _engine.PlanAsync(SelectedProfile.Name, ids, SelectedProcess?.Id, CancellationToken.None));
            var ready = _plan.Items.Where(item => item.Status == PlanItemStatus.Ready).Select(item => new ReviewItemViewModel(item)).ToList();
            foreach (var item in ready)
            {
                item.PropertyChanged += (_, _) => ApplyCommand.NotifyCanExecuteChanged();
            }

            Review = ready.Count > 0 ? ready : null;
            Message = ready.Count > 0 ? null : "Nada a aplicar: o sistema já mudou desde a última atualização.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanApply() =>
        !IsBusy && Review is { Count: > 0 } items && items.All(item => !item.RequiresAcknowledgement || item.IsAcknowledged);

    [RelayCommand(CanExecute = nameof(CanApply), IncludeCancelCommand = true)]
    private async Task ApplyAsync(CancellationToken cancellationToken)
    {
        if (_plan is null || Review is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var authorized = _plan.Authorize(
                [.. Review.Select(item => item.Operation.Descriptor.Id)],
                [.. Review.Where(item => item.IsAcknowledged).Select(item => item.Operation.Descriptor.Id)]);
            var total = Review.Count;
            var results = await Task.Run(() => _engine.ExecuteAsync(authorized, _output, cancellationToken), CancellationToken.None);
            var applied = results.Count(result => result.Status == ExecutionStatus.Applied);
            var failure = results.FirstOrDefault(result => result.Status != ExecutionStatus.Applied);
            Message = failure is null
                ? $"{applied} operação(ões) aplicada(s) e validada(s). Desfaça pelo Histórico."
                : $"{applied} de {total} aplicada(s). Parou em \"{failure.Title}\": {failure.Message}";
        }
#pragma warning disable CA1031 // Mostra a falha ao usuário; as execuções já foram registradas pelo motor.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Message = exception.Message;
        }
        finally
        {
            Review = null;
            _plan = null;
            IsBusy = false;
        }

        await RefreshAsync();
    }

    [RelayCommand]
    private void CloseReview()
    {
        if (!IsBusy)
        {
            Review = null;
            _plan = null;
        }
    }
}
