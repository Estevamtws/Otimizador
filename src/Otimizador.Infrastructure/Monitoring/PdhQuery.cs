using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Otimizador.Infrastructure.Monitoring;

internal readonly record struct CounterSample(string Instance, double Value);

/// <summary>
/// Consulta de contadores de desempenho do Windows (PDH). Os caminhos são sempre em inglês,
/// portanto funcionam em qualquer idioma do sistema.
/// </summary>
internal sealed unsafe partial class PdhQuery : IDisposable
{
    private const uint FormatDouble = 0x00000200;
    private const uint FormatNoCap100 = 0x00008000;
    private const uint MoreData = 0x800007D2;
    private const uint StatusValidData = 0;
    private const uint StatusNewData = 1;

    private nint _query;

    public PdhQuery() => ThrowOnError(PdhOpenQuery(null, 0, out _query));

    /// <summary>Adiciona um contador, ou retorna <c>null</c> se ele não existir neste computador.</summary>
    public nint? TryAdd(string englishPath) =>
        PdhAddEnglishCounter(_query, englishPath, 0, out var counter) == 0 ? counter : null;

    /// <summary>Coleta todos os contadores. Taxas só têm valor a partir da segunda coleta.</summary>
    public bool Collect() => PdhCollectQueryData(_query) == 0;

    /// <summary>Lê todas as instâncias válidas; retorna lista vazia se ainda não houver dados.</summary>
    public static IReadOnlyList<CounterSample> Read(nint counter)
    {
        uint size = 0;
        var status = PdhGetFormattedCounterArray(counter, FormatDouble | FormatNoCap100, ref size, out var count, null);
        if (status != MoreData || size == 0)
        {
            return [];
        }

        var buffer = NativeMemory.Alloc(size);
        try
        {
            var items = (CounterItem*)buffer;
            if (PdhGetFormattedCounterArray(counter, FormatDouble | FormatNoCap100, ref size, out count, items) != 0)
            {
                return [];
            }

            var samples = new List<CounterSample>((int)count);
            for (var index = 0; index < count; index++)
            {
                ref var item = ref items[index];
                if (item.Value.Status is StatusValidData or StatusNewData && double.IsFinite(item.Value.Double))
                {
                    samples.Add(new CounterSample(new string(item.Name), item.Value.Double));
                }
            }

            return samples;
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    public void Dispose()
    {
        if (_query != 0)
        {
            _ = PdhCloseQuery(_query);
            _query = 0;
        }
    }

    private static void ThrowOnError(uint status)
    {
        if (status != 0)
        {
            throw new Win32Exception(unchecked((int)status), $"Falha ao abrir consulta PDH (0x{status:X8}).");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterValue
    {
        public uint Status;
        public double Double;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public char* Name;
        public CounterValue Value;
    }

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhOpenQuery(string? dataSource, nuint userData, out nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhAddEnglishCounter(nint query, string path, nuint userData, out nint counter);

    [LibraryImport("pdh.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhGetFormattedCounterArray(
        nint counter, uint format, ref uint bufferSize, out uint itemCount, CounterItem* items);

    [LibraryImport("pdh.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhCloseQuery(nint query);
}
