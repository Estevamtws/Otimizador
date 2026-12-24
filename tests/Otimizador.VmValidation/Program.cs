using Microsoft.Extensions.DependencyInjection;
using Otimizador.Application.Optimization;
using Otimizador.Domain.Optimization;
using Otimizador.Infrastructure;
using Otimizador.Infrastructure.Optimization;
using Otimizador.Infrastructure.Persistence;
using Otimizador.VmValidation;

// Aplica, valida, desfaz e compara cada operação do catálogo. Altera o sistema de verdade,
// por isso só funciona dentro de uma máquina virtual descartável.
var hardware = VirtualMachine.Describe();
if (!VirtualMachine.IsVirtual(hardware))
{
    Console.Error.WriteLine($"Recusado: este computador não é uma máquina virtual ({hardware}).");
    return 2;
}

if (!args.Contains("--alterar-esta-vm"))
{
    Console.Error.WriteLine("""
        Crie um snapshot da VM e execute novamente, como administrador, com --alterar-esta-vm.
        Use --incluir-irreversiveis para testar também TRIM, DNS, sfc, DISM e ponto de restauração.
        """);
    return 2;
}

if (!Environment.IsPrivilegedProcess)
{
    Console.Error.WriteLine("Execute como administrador.");
    return 2;
}

var data = Directory.CreateTempSubdirectory("otimizador-vm-").FullName;
Console.WriteLine($"VM: {hardware}. Registros em {data}");
await using var provider = new ServiceCollection()
    .AddLogging()
    .AddSingleton(TimeProvider.System)
    .AddInfrastructure(data)
    .AddSingleton<BackupManager>()
    .AddSingleton<RollbackManager>()
    .AddSingleton<OptimizationEngine>()
    .BuildServiceProvider();
await provider.GetRequiredService<SqliteDatabase>().InitializeAsync();
var engine = provider.GetRequiredService<OptimizationEngine>();
var rollback = provider.GetRequiredService<RollbackManager>();
var executions = provider.GetRequiredService<IExecutionRepository>();
var output = new ConsoleOutput();
var includeIrreversible = args.Contains("--incluir-irreversiveis");
int passed = 0, failed = 0, skipped = 0;

foreach (var operation in provider.GetRequiredService<IOperationCatalog>().Operations)
{
    var descriptor = operation.Descriptor;
    if (!descriptor.IsReversible && (!includeIrreversible || descriptor.Id == OperationIds.EmptyQuarantine))
    {
        Skip(descriptor, "irreversível");
        continue;
    }

    var plan = await engine.PlanAsync("Validação em VM", [descriptor.Id], null, CancellationToken.None);
    var item = plan.Items[0];
    if (item.Status != PlanItemStatus.Ready)
    {
        Skip(descriptor, item.BlockedReason ?? "já aplicada");
        continue;
    }

    var result = (await engine.ExecuteAsync(plan.Authorize([descriptor.Id], [descriptor.Id]), output, CancellationToken.None))[0];
    if (result.Status != ExecutionStatus.Applied)
    {
        Fail(descriptor, result.Message);
        continue;
    }

    if (descriptor.IsReversible)
    {
        var record = (await executions.GetRecentAsync(1))[0];
        var reverted = await rollback.RollbackAsync(record.Id, false, output, CancellationToken.None);
        var after = (await engine.PlanAsync(string.Empty, [descriptor.Id], null, CancellationToken.None)).Items[0];
        if (reverted.Outcome != RollbackOutcome.Reverted || after.Preview?.Fingerprint != item.Preview!.Fingerprint)
        {
            Fail(descriptor, $"o estado original não foi recuperado: {reverted.Message}");
            continue;
        }
    }

    passed++;
    Console.WriteLine($"PASSOU  {descriptor.Id}");
}

Console.WriteLine($"{passed} passaram, {failed} falharam, {skipped} não testadas");
return failed == 0 ? 0 : 1;

void Skip(OperationDescriptor descriptor, string reason)
{
    skipped++;
    Console.WriteLine($"NÃO TESTADA  {descriptor.Id}: {reason}");
}

void Fail(OperationDescriptor descriptor, string reason)
{
    failed++;
    Console.WriteLine($"FALHOU  {descriptor.Id}: {reason}");
}

internal sealed class ConsoleOutput : IOperationOutput
{
    public void Write(OutputKind kind, string text) => Console.WriteLine($"    [{kind}] {text}");
}
