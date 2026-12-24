using System.Runtime.InteropServices;
using Otimizador.Domain.Monitoring;

namespace Otimizador.Infrastructure.Monitoring;

internal interface IMemoryReader
{
    MemoryMetrics Read();
}

internal sealed partial class MemoryReader : IMemoryReader
{
    public MemoryMetrics Read()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref status) || status.TotalPhysical == 0)
        {
            return new MemoryMetrics(Reading.Unavailable("O Windows não informou o uso de memória"), 0, 0);
        }

        var used = status.TotalPhysical - status.AvailablePhysical;
        return new MemoryMetrics(Reading.Percent(100d * used / status.TotalPhysical), used, status.TotalPhysical);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
