using System.Management;

namespace Otimizador.VmValidation;

/// <summary>
/// Identifica máquinas virtuais pelo modelo do hardware. A presença de hipervisor não serve como
/// critério, porque também aparece em computadores físicos com segurança baseada em virtualização.
/// </summary>
internal static class VirtualMachine
{
    private static readonly string[] Markers = ["Virtual Machine", "VMware", "VirtualBox", "KVM", "QEMU", "Parallels", "HVM domU"];

    public static string Describe()
    {
        using var searcher = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem");
        using var results = searcher.Get();
        return string.Join("; ", results.Cast<ManagementObject>().Select(item => $"{item["Manufacturer"]} {item["Model"]}"));
    }

    public static bool IsVirtual(string hardware) =>
        Markers.Any(marker => hardware.Contains(marker, StringComparison.OrdinalIgnoreCase));
}
