using Otimizador.Domain.Benchmarking;

namespace Otimizador.Application.Benchmarking;

/// <param name="Cpu">Uso em %.</param>
/// <param name="Gpu">Uso em %.</param>
/// <param name="Memory">Uso em %.</param>
/// <param name="DiskActivity">Tempo ativo em %.</param>
/// <param name="DiskLatency">Tempo médio por transferência, em ms.</param>
public sealed record ResourceSample(double? Cpu, double? Gpu, double? Memory, double? DiskActivity, double? DiskLatency);

/// <summary>Coleta independente do painel, para que uma leitura não encurte o intervalo da outra.</summary>
public interface IResourceProbe : IDisposable
{
    ResourceSample Read();
}

public interface IResourceProbeFactory
{
    IResourceProbe Create();
}

public interface ILatencyProbe
{
    /// <summary>Tempo de resposta do gateway da rede local em ms, ou <c>null</c> sem resposta.</summary>
    Task<double?> MeasureAsync(CancellationToken cancellationToken);
}

/// <summary>Captura quadros por ETW. Requer privilégios administrativos.</summary>
public interface IFrameTracer
{
    Task<IReadOnlyList<double>> CaptureAsync(int processId, TimeSpan duration, CancellationToken cancellationToken);
}

public sealed record RunningProcess(int Id, string Name, string WindowTitle)
{
    public override string ToString() => Name;
}

public interface IProcessCatalog
{
    /// <summary>Processos do usuário com janela visível.</summary>
    IReadOnlyList<RunningProcess> GetWindowedProcesses();
}

public interface IBenchmarkRepository
{
    Task AddAsync(BenchmarkRun run, CancellationToken cancellationToken = default);

    /// <summary>Medições mais recentes primeiro.</summary>
    Task<IReadOnlyList<BenchmarkRun>> GetRecentAsync(int limit, CancellationToken cancellationToken = default);
}
