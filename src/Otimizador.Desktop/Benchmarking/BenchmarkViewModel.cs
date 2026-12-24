using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Otimizador.Application.Benchmarking;
using Otimizador.Desktop.Common;
using Otimizador.Desktop.Dashboard;
using Otimizador.Domain.Benchmarking;

namespace Otimizador.Desktop.Benchmarking;

public sealed record BenchmarkRunItem(BenchmarkRun Run)
{
    public override string ToString() => Label;

    public string Label =>
        $"{Run.StartedAt.LocalDateTime:dd/MM HH:mm:ss}, {Run.Duration.TotalSeconds:0} s, {Run.ProcessName ?? "somente o sistema"}";
}

public sealed record ComparisonRow(string Name, string Before, string After, string Difference, string Verdict, ComparisonVerdict Kind);

public sealed partial class BenchmarkViewModel(
    BenchmarkRunner runner, IBenchmarkRepository repository, IProcessCatalog processCatalog) : ObservableObject, IActivatable
{
    private const int VisibleRuns = 30;

    public IReadOnlyList<DurationOption> Durations { get; } =
        [new("15 s", TimeSpan.FromSeconds(15)), new("30 s", TimeSpan.FromSeconds(30)), new("60 s", TimeSpan.FromSeconds(60))];

    public ObservableCollection<BenchmarkRunItem> Runs { get; } = [];

    [ObservableProperty]
    private DurationOption _selectedDuration = new("30 s", TimeSpan.FromSeconds(30));

    [ObservableProperty]
    private IReadOnlyList<RunningProcess> _processes = [];

    [ObservableProperty]
    private RunningProcess? _selectedProcess;

    [ObservableProperty]
    private BenchmarkRunItem? _before;

    [ObservableProperty]
    private BenchmarkRunItem? _after;

    [ObservableProperty]
    private IReadOnlyList<ComparisonRow> _rows = [];

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string? _message;

    public async Task ActivateAsync()
    {
        var selectedId = SelectedProcess?.Id;
        Processes = await Task.Run(processCatalog.GetWindowedProcesses);
        SelectedProcess = Processes.FirstOrDefault(process => process.Id == selectedId);
        if (Runs.Count == 0)
        {
            foreach (var run in await repository.GetRecentAsync(VisibleRuns))
            {
                Runs.Add(new BenchmarkRunItem(run));
            }
        }
    }

    partial void OnBeforeChanged(BenchmarkRunItem? value) => UpdateRows();

    partial void OnAfterChanged(BenchmarkRunItem? value) => UpdateRows();

    /// <param name="slot">"antes" ou "depois".</param>
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task MeasureAsync(string slot, CancellationToken cancellationToken)
    {
        Message = null;
        Progress = 0;
        try
        {
            var progress = new Progress<double>(value => Progress = value * 100);
            var duration = SelectedDuration.Duration;
            var process = SelectedProcess;
            var run = await Task.Run(() => runner.RunAsync(duration, process, progress, cancellationToken), CancellationToken.None);
            var item = new BenchmarkRunItem(run);
            Runs.Insert(0, item);
            if (slot == "antes")
            {
                Before = item;
                After = null;
            }
            else
            {
                After = item;
            }
        }
        catch (OperationCanceledException)
        {
            Message = "Medição cancelada. Nada foi salvo.";
        }
#pragma warning disable CA1031 // Mostra a falha da medição ao usuário.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Message = $"Falha na medição: {exception.Message}";
        }
        finally
        {
            Progress = 0;
        }
    }

    private void UpdateRows()
    {
        if (Before is { } before && After is { } after)
        {
            Rows = [.. BenchmarkComparer.Compare(before.Run, after.Run).Select(CreateRow)];
        }
        else
        {
            var single = Before ?? After;
            Rows = single is null
                ? []
                : [.. single.Run.Metrics.Select(metric => new ComparisonRow(
                    metric.Name,
                    single == Before ? Format(metric) : string.Empty,
                    single == After ? Format(metric) : string.Empty,
                    string.Empty, metric.UnavailableReason ?? string.Empty, ComparisonVerdict.NotComparable))];
        }
    }

    private static ComparisonRow CreateRow(MetricComparison comparison)
    {
        var verdict = comparison.Verdict switch
        {
            ComparisonVerdict.Improved => "Melhorou",
            ComparisonVerdict.Worsened => "Piorou",
            ComparisonVerdict.Changed => "Mudou",
            ComparisonVerdict.WithinVariation => "Dentro da variação",
            _ => comparison.After.UnavailableReason ?? comparison.Before.UnavailableReason ?? "Não comparável",
        };
        return new ComparisonRow(
            comparison.Before.Name, Format(comparison.Before), Format(comparison.After),
            comparison.Difference is { } difference ? $"{difference:+0.##;-0.##;0} {comparison.Before.Unit}" : DisplayFormat.Missing,
            verdict, comparison.Verdict);
    }

    private static string Format(MetricResult metric) =>
        metric.Mean is { } mean ? $"{mean:0.##} ± {metric.StandardDeviation:0.##} {metric.Unit}" : DisplayFormat.Missing;
}
