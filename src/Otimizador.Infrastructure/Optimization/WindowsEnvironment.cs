using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Otimizador.Application.Optimization;

namespace Otimizador.Infrastructure.Optimization;

internal sealed partial class WindowsEnvironment(ILogger<WindowsEnvironment> logger) : IWindowsEnvironment
{
    private const int DomainJoined = 3;
    private const int DeviceJoin = 1;

    private readonly Lazy<bool> _managed = new(() => Detect(logger));

    public int Build { get; } = Environment.OSVersion.Version.Build;

    public bool IsOrganizationManaged => _managed.Value;

    private static bool Detect(ILogger logger)
    {
        try
        {
            return IsDomainJoined() || IsEntraJoined() || IsMdmEnrolled();
        }
#pragma warning disable CA1031 // Na dúvida, trata como gerenciado: é o lado que bloqueia alterações.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogDetectionFailed(logger, exception);
            return true;
        }
    }

    private static bool IsDomainJoined()
    {
        Marshal.ThrowExceptionForHR(HResultFromWin32(NetGetJoinInformation(null, out var name, out var status)));
        _ = NetApiBufferFree(name);
        return status == DomainJoined;
    }

    private static bool IsEntraJoined()
    {
        if (NetGetAadJoinInformation(null, out var info) != 0 || info == 0)
        {
            return false;
        }

        // O primeiro campo de DSREG_JOIN_INFO é o tipo; contas de trabalho adicionadas a PCs pessoais usam outro valor.
        var type = Marshal.ReadInt32(info);
        NetFreeAadJoinInformation(info);
        return type == DeviceJoin;
    }

    private static bool IsMdmEnrolled() => IsDeviceRegisteredWithManagement(out var registered, 0, 0) == 0 && registered;

    private static int HResultFromWin32(int error) => error <= 0 ? error : unchecked((int)0x80070000) | error;

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int NetGetJoinInformation(string? server, out nint name, out int status);

    [LibraryImport("netapi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int NetApiBufferFree(nint buffer);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int NetGetAadJoinInformation(string? tenantId, out nint info);

    [LibraryImport("netapi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial void NetFreeAadJoinInformation(nint info);

    [LibraryImport("mdmregistration.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int IsDeviceRegisteredWithManagement(
        [MarshalAs(UnmanagedType.Bool)] out bool registered, uint length, nint upn);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Não foi possível verificar se o computador é gerenciado")]
    private static partial void LogDetectionFailed(ILogger logger, Exception exception);
}
