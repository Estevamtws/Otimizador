using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using Otimizador.Application.Optimization;

namespace Otimizador.Infrastructure.Optimization;

/// <summary>Planos de energia pela API PowrProf.</summary>
internal static partial class PowerPlanManager
{
    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

    private static readonly Guid PciExpress = new("501a4d13-42af-4429-9fd1-a8218c268e20");
    private static readonly Guid LinkStatePowerManagement = new("ee12f906-d277-404b-b6da-e5fa1a576df5");

    private const uint AccessScheme = 16;
    private const uint NoMoreItems = 259;

    public static ISettingAccessor ActivePlan() => new ActivePlanAccessor();

    /// <summary>Economia de energia do barramento PCI Express no plano Equilibrado, na tomada.</summary>
    public static ISettingAccessor BalancedLinkStatePower() => new LinkStateAccessor();

    public static Guid GetActive()
    {
        Check(PowerGetActiveScheme(0, out var pointer));
        try
        {
            return Marshal.PtrToStructure<Guid>(pointer);
        }
        finally
        {
            Marshal.FreeHGlobal(pointer);
        }
    }

    public static IReadOnlyList<Guid> GetPlans()
    {
        var plans = new List<Guid>();
        for (uint index = 0; ; index++)
        {
            var size = 16u;
            var result = PowerEnumerate(0, 0, 0, AccessScheme, index, out var plan, ref size);
            if (result == NoMoreItems)
            {
                return plans;
            }

            Check(result);
            plans.Add(plan);
        }
    }

    private static void Check(uint error)
    {
        if (error != 0)
        {
            throw new Win32Exception((int)error);
        }
    }

    private sealed class ActivePlanAccessor : ISettingAccessor
    {
        public string Target => "Plano de energia ativo";

        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(GetActive().ToString());

        public Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken)
        {
            if (!IsValid(value))
            {
                throw new InvalidDataException($"Plano de energia inexistente: {value}");
            }

            Check(PowerSetActiveScheme(0, Guid.Parse(value!)));
            return Task.CompletedTask;
        }

        public bool IsValid(string? value) => Guid.TryParse(value, out var plan) && GetPlans().Contains(plan);

        public string Describe(string? value) =>
            value == Balanced.ToString() ? "Equilibrado"
            : value == HighPerformance.ToString() ? "Alto desempenho"
            : value == "a1841308-3541-4fab-bc81-f71556f20b4a" ? "Economia de energia"
            : $"Plano personalizado ({value})";
    }

    private sealed class LinkStateAccessor : ISettingAccessor
    {
        public string Target => "Plano Equilibrado, PCI Express na tomada";

        public Task<string?> ReadAsync(CancellationToken cancellationToken)
        {
            Check(PowerReadACValueIndex(0, Balanced, PciExpress, LinkStatePowerManagement, out var value));
            return Task.FromResult<string?>(value.ToString(CultureInfo.InvariantCulture));
        }

        public Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken)
        {
            if (!IsValid(value))
            {
                throw new InvalidDataException($"Valor de PCI Express não permitido: {value}");
            }

            Check(PowerWriteACValueIndex(
                0, Balanced, PciExpress, LinkStatePowerManagement, uint.Parse(value!, CultureInfo.InvariantCulture)));

            // Alterações em um plano só entram em vigor quando ele é reativado.
            if (GetActive() == Balanced)
            {
                Check(PowerSetActiveScheme(0, Balanced));
            }

            return Task.CompletedTask;
        }

        public bool IsValid(string? value) => value is "0" or "1" or "2";

        public string Describe(string? value) => value switch
        {
            "0" => "Sem economia",
            "1" => "Economia moderada",
            "2" => "Economia máxima",
            _ => value ?? "Ausente",
        };
    }

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerGetActiveScheme(nint root, out nint scheme);

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerSetActiveScheme(nint root, in Guid scheme);

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerEnumerate(
        nint root, nint scheme, nint subgroup, uint accessFlags, uint index, out Guid buffer, ref uint bufferSize);

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerReadACValueIndex(nint root, in Guid scheme, in Guid subgroup, in Guid setting, out uint value);

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerWriteACValueIndex(nint root, in Guid scheme, in Guid subgroup, in Guid setting, uint value);
}
