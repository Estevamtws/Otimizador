using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using Otimizador.Application.Optimization;

namespace Otimizador.Infrastructure.Optimization;

/// <summary>Altera o tipo de inicialização de serviços permitidos, pelo Service Control Manager.</summary>
internal static unsafe partial class WindowsServiceManager
{
    public const string RemoteRegistry = "RemoteRegistry";

    /// <summary>Serviços essenciais nunca entram nesta lista; um teste verifica isso.</summary>
    public static readonly IReadOnlyList<string> AllowedServices = [RemoteRegistry];

    /// <summary>Segurança, atualização, registro de eventos e base do sistema.</summary>
    public static readonly IReadOnlyList<string> EssentialServices =
    [
        "WinDefend", "WdNisSvc", "Sense", "SecurityHealthService", "wscsvc", "mpssvc", "BFE", "wuauserv", "UsoSvc",
        "WaaSMedicSvc", "BITS", "CryptSvc", "TrustedInstaller", "EventLog", "RpcSs", "DcomLaunch", "SamSs", "KeyIso",
        "VaultSvc", "BDESVC", "AppIDSvc", "gpsvc", "Schedule", "VSS", "swprv",
    ];

    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryConfig = 0x0001;
    private const uint ServiceChangeConfig = 0x0002;
    private const uint NoChange = 0xFFFFFFFF;

    public static ISettingAccessor StartType(string serviceName) =>
        AllowedServices.Contains(serviceName) ? new Accessor(serviceName) : throw new SecurityException($"Serviço fora da lista: {serviceName}");

    private static void WithService(string name, uint access, Action<nint> action)
    {
        var manager = OpenSCManager(null, null, ScManagerConnect);
        Check(manager != 0);
        try
        {
            var service = OpenService(manager, name, access);
            Check(service != 0);
            try
            {
                action(service);
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(manager);
        }
    }

    private static void Check(bool success)
    {
        if (!success)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    private sealed class Accessor(string serviceName) : ISettingAccessor
    {
        public string Target => $"Serviço {serviceName}, inicialização";

        public Task<string?> ReadAsync(CancellationToken cancellationToken)
        {
            uint startType = 0;
            WithService(serviceName, ServiceQueryConfig, service =>
            {
                QueryServiceConfig(service, null, 0, out var size);
                var buffer = NativeMemory.Alloc(size);
                try
                {
                    Check(QueryServiceConfig(service, (ServiceConfig*)buffer, size, out _));
                    startType = ((ServiceConfig*)buffer)->StartType;
                }
                finally
                {
                    NativeMemory.Free(buffer);
                }
            });
            return Task.FromResult<string?>(startType.ToString(CultureInfo.InvariantCulture));
        }

        public Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken)
        {
            if (!IsValid(value))
            {
                throw new InvalidDataException($"Tipo de inicialização não permitido: {value}");
            }

            var startType = uint.Parse(value!, CultureInfo.InvariantCulture);
            WithService(serviceName, ServiceChangeConfig, service =>
                Check(ChangeServiceConfig(service, NoChange, startType, NoChange, null, null, 0, null, null, null, null)));
            return Task.CompletedTask;
        }

        public bool IsValid(string? value) => value is "2" or "3" or "4";

        public string Describe(string? value) => value switch
        {
            "2" => "Automática",
            "3" => "Manual",
            "4" => "Desativada",
            _ => value ?? "Ausente",
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceConfig
    {
        public uint ServiceType;
        public uint StartType;
        public uint ErrorControl;
        public nint BinaryPathName;
        public nint LoadOrderGroup;
        public uint TagId;
        public nint Dependencies;
        public nint ServiceStartName;
        public nint DisplayName;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "OpenSCManagerW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint OpenSCManager(string? machine, string? database, uint access);

    [LibraryImport("advapi32.dll", EntryPoint = "OpenServiceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint OpenService(nint manager, string name, uint access);

    [LibraryImport("advapi32.dll", EntryPoint = "QueryServiceConfigW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceConfig(nint service, ServiceConfig* config, uint size, out uint needed);

    [LibraryImport("advapi32.dll", EntryPoint = "ChangeServiceConfigW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeServiceConfig(
        nint service, uint serviceType, uint startType, uint errorControl, string? binaryPath, string? loadOrderGroup,
        nint tagId, string? dependencies, string? startName, string? password, string? displayName);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(nint handle);
}
