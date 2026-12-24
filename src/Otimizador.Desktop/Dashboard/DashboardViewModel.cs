using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Otimizador.Application.Monitoring;
using Otimizador.Desktop.Common;
using Otimizador.Domain.Health;
using Otimizador.Domain.Monitoring;

namespace Otimizador.Desktop.Dashboard;

public sealed record DurationOption(string Label, TimeSpan Duration)
{
    public override string ToString() => Label;
}

public sealed record VolumeItem(string Name, string Summary, double UsedPercent, HealthStatus Status);

public sealed record InfoItem(string Label, string Value);

public sealed partial class DashboardViewModel : ObservableObject, IDisposable
{
    private readonly IMonitoringService _monitoring;
    private readonly MonitoringPreferences _preferences;
    private readonly ISystemInfoProvider _systemInfoProvider;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger<DashboardViewModel> _logger;
    private bool _revertingInterval;

    public DashboardViewModel(
        IMonitoringService monitoring,
        MonitoringPreferences preferences,
        ISystemInfoProvider systemInfoProvider,
        IUiDispatcher dispatcher,
        ILogger<DashboardViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(monitoring);
        _monitoring = monitoring;
        _preferences = preferences;
        _systemInfoProvider = systemInfoProvider;
        _dispatcher = dispatcher;
        _logger = logger;

        Cards =
        [
            new(MetricKind.Cpu, "CPU", "\uE950"),
            new(MetricKind.Gpu, "GPU", "\uE7F4"),
            new(MetricKind.Memory, "Memória", "\uEEA0"),
            new(MetricKind.Storage, "Armazenamento", "\uEDA2"),
        ];
        Intervals = [.. MonitoringPreferences.SupportedIntervals
            .Select(interval => new DurationOption($"{interval.TotalSeconds:0} s", interval))];
        _selectedCard = Cards[0];
        _selectedWindow = Windows[0];
        _selectedInterval = Intervals.FirstOrDefault(option => option.Duration == monitoring.Interval) ?? Intervals[0];

        monitoring.SnapshotCollected += OnSnapshotCollected;
        SystemInfoLoading = Task.Run(LoadSystemInfo);
    }

    public IReadOnlyList<MetricCardViewModel> Cards { get; }

    public IReadOnlyList<DurationOption> Intervals { get; }

    public IReadOnlyList<DurationOption> Windows { get; } =
        [new("1 min", TimeSpan.FromMinutes(1)), new("5 min", TimeSpan.FromMinutes(5))];

    public UsageChart Chart { get; } = new();

    /// <summary>Conclusão da consulta de hardware iniciada no construtor.</summary>
    internal Task SystemInfoLoading { get; }

    [ObservableProperty]
    private MetricCardViewModel _selectedCard;

    [ObservableProperty]
    private DurationOption _selectedWindow;

    [ObservableProperty]
    private DurationOption _selectedInterval;

    [ObservableProperty]
    private HealthStatus _healthStatus = HealthStatus.Unknown;

    [ObservableProperty]
    private string _healthTitle = "Coletando as primeiras leituras";

    [ObservableProperty]
    private string? _healthDetail;

    [ObservableProperty]
    private string _chartTitle = "Uso";

    [ObservableProperty]
    private string _chartSummary = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<VolumeItem> _volumes = [];

    [ObservableProperty]
    private IReadOnlyList<InfoItem> _systemInfo = [];

    [ObservableProperty]
    private string? _errorMessage;

    public void Dispose() => _monitoring.SnapshotCollected -= OnSnapshotCollected;

    partial void OnSelectedCardChanged(MetricCardViewModel value) => UpdateChart(_monitoring.GetHistory());

    partial void OnSelectedWindowChanged(DurationOption value) => UpdateChart(_monitoring.GetHistory());

    partial void OnSelectedIntervalChanged(DurationOption? oldValue, DurationOption newValue)
    {
        if (!_revertingInterval)
        {
            _ = ChangeIntervalAsync(oldValue, newValue);
        }
    }

    private async Task ChangeIntervalAsync(DurationOption? previous, DurationOption selected)
    {
        try
        {
            await _preferences.ChangeIntervalAsync(selected.Duration);
            ErrorMessage = null;
        }
#pragma warning disable CA1031 // A falha é registrada e mostrada; a seleção volta ao valor em vigor.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogIntervalChangeFailed(_logger, exception);
            ErrorMessage = "Não foi possível salvar o intervalo. O valor anterior foi mantido.";
            _revertingInterval = true;
            SelectedInterval = previous ?? Intervals[0];
            _revertingInterval = false;
        }
    }

    private void OnSnapshotCollected(object? sender, SnapshotEventArgs e) =>
        _dispatcher.Post(() => Refresh(_monitoring.GetHistory()));

    private void Refresh(IReadOnlyList<SystemSnapshot> history)
    {
        if (history.Count == 0)
        {
            return;
        }

        foreach (var card in Cards)
        {
            card.Update(history);
        }

        Volumes = [.. history[^1].Storage.Volumes.Select(CreateVolumeItem)];
        UpdateHealth(HealthEvaluator.Evaluate(history));
        UpdateChart(history);
    }

    private void UpdateHealth(HealthReport report)
    {
        HealthStatus = report.Status;
        HealthTitle = report.Status switch
        {
            HealthStatus.Healthy => "Nenhum alerta nos itens avaliados",
            HealthStatus.Warning => "O sistema pede atenção",
            HealthStatus.Critical => "Há um item em estado crítico",
            _ => "Sem leituras suficientes para avaliar",
        };

        var lines = report.Findings.Select(finding => finding.Message).ToList();
        if (report.NotEvaluated.Count > 0)
        {
            lines.Add($"Não avaliado por falta de leitura: {string.Join(", ", report.NotEvaluated)}");
        }

        HealthDetail = lines.Count > 0 ? string.Join(Environment.NewLine, lines) : null;
    }

    private void UpdateChart(IReadOnlyList<SystemSnapshot> history)
    {
        ChartTitle = SelectedCard.Kind switch
        {
            MetricKind.Storage => "Tempo ativo do disco",
            MetricKind.Memory => "Uso da memória",
            _ => $"Uso da {SelectedCard.Title}",
        };
        if (history.Count == 0)
        {
            return;
        }

        var end = history[^1].Timestamp;
        var samples = history
            .Where(snapshot => snapshot.Timestamp >= end - SelectedWindow.Duration)
            .Select(snapshot => (Time: snapshot.Timestamp.LocalDateTime, SelectedCard.GetUsage(snapshot).Value))
            .ToList();
        var values = samples.Where(sample => sample.Value.HasValue).Select(sample => sample.Value!.Value).ToList();
        ChartSummary = values.Count > 0
            ? $"Média {DisplayFormat.Percent(values.Average())}, máximo {DisplayFormat.Percent(values.Max())}"
            : "Sem leituras no período";
        Chart.Update(ChartTitle, UsageChart.CreatePoints(samples), end.LocalDateTime, SelectedWindow.Duration);
    }

    private void LoadSystemInfo()
    {
        var info = _systemInfoProvider.GetSystemInfo();
        _dispatcher.Post(() =>
        {
            const string unknown = "Não identificado";
            var adapters = info.GraphicsAdapters.Count > 0 ? string.Join(", ", info.GraphicsAdapters) : null;
            Cards.First(card => card.Kind == MetricKind.Cpu).HardwareName = info.Processor;
            Cards.First(card => card.Kind == MetricKind.Gpu).HardwareName = adapters;
            SystemInfo =
            [
                new("Computador", info.MachineName),
                new("Sistema", info.OperatingSystem ?? unknown),
                new("Processador", $"{info.Processor ?? unknown} ({info.LogicalProcessors} processadores lógicos)"),
                new("Vídeo", adapters ?? unknown),
            ];
        });
    }

    private static VolumeItem CreateVolumeItem(VolumeMetrics volume) => new(
        string.IsNullOrWhiteSpace(volume.Label) ? volume.Name : $"{volume.Label} ({volume.Name})",
        $"{DisplayFormat.Bytes(volume.FreeBytes)} livres de {DisplayFormat.Bytes(volume.TotalBytes)}",
        volume.UsedPercent,
        volume.FreePercent < HealthEvaluator.VolumeFreeCritical ? HealthStatus.Critical
        : volume.FreePercent < HealthEvaluator.VolumeFreeWarning ? HealthStatus.Warning
        : HealthStatus.Healthy);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao salvar o intervalo de monitoramento")]
    private static partial void LogIntervalChangeFailed(ILogger logger, Exception exception);
}
