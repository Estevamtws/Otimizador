using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Otimizador.Application.Monitoring;
using Otimizador.Domain.Monitoring;

namespace Otimizador.Infrastructure.Monitoring;

/// <summary>Identificação do computador via WMI/CIM, somente leitura.</summary>
internal sealed partial class WindowsSystemInfoProvider(ILogger<WindowsSystemInfoProvider> logger) : ISystemInfoProvider
{
    public SystemInfo GetSystemInfo()
    {
        var caption = Query("Win32_OperatingSystem", "Caption").FirstOrDefault();
        return new SystemInfo(
            Environment.MachineName,
            caption is null ? null : $"{caption} (build {Environment.OSVersion.Version.Build})",
            Query("Win32_Processor", "Name").FirstOrDefault(),
            Environment.ProcessorCount,
            Query("Win32_VideoController", "Name"),
            Environment.IsPrivilegedProcess);
    }

    private List<string> Query(string className, string property)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher($"SELECT {property} FROM {className}");
            using var results = searcher.Get();
            var values = new List<string>();
            foreach (var item in results)
            {
                using (item)
                {
                    if (item[property] is string value && !string.IsNullOrWhiteSpace(value))
                    {
                        values.Add(value.Trim());
                    }
                }
            }

            return values;
        }
        catch (Exception exception) when (exception is ManagementException or COMException or UnauthorizedAccessException)
        {
            LogQueryFailed(logger, exception, className);
            return [];
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falha na consulta WMI {ClassName}")]
    private static partial void LogQueryFailed(ILogger logger, Exception exception, string className);
}
