using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Otimizador.Application.Optimization;
using Otimizador.Domain.Optimization;

namespace Otimizador.UnitTests.Optimization;

internal sealed class FakeSetting(string? value, string target = "valor") : ISettingAccessor
{
    public string? Value { get; set; } = value;

    public bool IgnoreWrites { get; set; }

    public Action? BeforeWrite { get; set; }

    public int Writes { get; private set; }

    public string Target => target;

    public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Value);

    public Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken)
    {
        BeforeWrite?.Invoke();
        Writes++;
        if (!IgnoreWrites)
        {
            Value = value;
        }

        return Task.CompletedTask;
    }

    public bool IsValid(string? value) => value is null or "0" or "1";

    public string Describe(string? value) => value ?? "ausente";
}

internal sealed class RecordingOutput : IOperationOutput
{
    public ConcurrentQueue<(OutputKind Kind, string Text)> Lines { get; } = [];

    public void Write(OutputKind kind, string text) => Lines.Enqueue((kind, text));
}

internal sealed class FakeCatalog(params IOptimizationOperation[] operations) : IOperationCatalog
{
    public IReadOnlyList<IOptimizationOperation> Operations { get; } = operations;

    public IOptimizationOperation Find(string operationId) =>
        Operations.FirstOrDefault(operation => operation.Descriptor.Id == operationId) ?? throw new KeyNotFoundException(operationId);
}

internal sealed class MemoryExecutions : IExecutionRepository
{
    public List<ExecutionRecord> Records { get; } = [];

    public Task AddAsync(ExecutionRecord record, CancellationToken cancellationToken = default)
    {
        Records.Add(record);
        return Task.CompletedTask;
    }

    public Task CompleteAsync(
        Guid id, ExecutionStatus status, string? message, DateTimeOffset finishedAt, CancellationToken cancellationToken = default)
    {
        var index = Records.FindIndex(record => record.Id == id);
        Records[index] = Records[index] with { Status = status, Message = message, FinishedAt = finishedAt };
        return Task.CompletedTask;
    }

    public Task<ExecutionRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Records.FirstOrDefault(record => record.Id == id));

    public Task<IReadOnlyList<ExecutionRecord>> GetRecentAsync(int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ExecutionRecord>>([.. Records.AsEnumerable().Reverse().Take(limit)]);
}

internal sealed class FakeTime : TimeProvider
{
    public DateTimeOffset Now { get; set; } = TestData.Now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Motor completo com sistema simulado; nada do Windows é alterado.</summary>
internal sealed class EngineFixture : IDisposable
{
    public EngineFixture(params IOptimizationOperation[] operations)
    {
        var catalog = new FakeCatalog(operations);
        Environment.Build.Returns(26100);
        Rollback = new RollbackManager(catalog, Executions, Privileges, Environment, Time, NullLogger<RollbackManager>.Instance);
        Engine = new OptimizationEngine(
            catalog, new BackupManager(Executions, Time), Rollback, Executions, Privileges, Environment, Time,
            NullLogger<OptimizationEngine>.Instance);
    }

    public MemoryExecutions Executions { get; } = new();

    public IPrivilegeManager Privileges { get; } = Substitute.For<IPrivilegeManager>();

    public IWindowsEnvironment Environment { get; } = Substitute.For<IWindowsEnvironment>();

    public FakeTime Time { get; } = new();

    public RecordingOutput Output { get; } = new();

    public RollbackManager Rollback { get; }

    public OptimizationEngine Engine { get; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public Task<OptimizationPlan> PlanAsync(params string[] ids) => Engine.PlanAsync("teste", ids, null, Token);

    public async Task<IReadOnlyList<ExecutionResult>> RunAsync(params string[] ids) =>
        await Engine.ExecuteAsync((await PlanAsync(ids)).Authorize(ids, ids), Output, Token);

    public void Dispose() => Engine.Dispose();
}

internal static class Descriptors
{
    public static OperationDescriptor Create(
        string id, bool administrator = false, bool reversible = true, bool organization = false, int minimumBuild = 19045) => new()
        {
            Id = id,
            Title = id,
            Category = OperationCategory.Network,
            TechnicalDescription = "teste",
            Justification = "teste",
            Risk = RiskLevel.Low,
            RiskDescription = "teste",
            RequiresAdministrator = administrator,
            IsOrganizationScope = organization,
            Compatibility = new WindowsCompatibility(minimumBuild),
            ExecutionMethod = "teste",
            RollbackMethod = reversible ? "teste" : null,
            Reference = new Uri("https://learn.microsoft.com/"),
        };

    public static SettingOperation Setting(
        string id, ISettingAccessor setting, bool administrator = false, bool organization = false, int minimumBuild = 19045) =>
        new(Create(id, administrator, organization: organization, minimumBuild: minimumBuild), [(setting, "1")]);

    public static ActionOperation Action(string id, Action? run = null) => new(
        Create(id, reversible: false), () => [],
        (_, _) =>
        {
            run?.Invoke();
            return Task.CompletedTask;
        });
}
