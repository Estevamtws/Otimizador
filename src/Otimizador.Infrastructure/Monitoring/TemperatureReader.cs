using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.PawnIo;
using Microsoft.Extensions.Logging;
using Otimizador.Domain.Monitoring;

namespace Otimizador.Infrastructure.Monitoring;

internal sealed record TemperatureReadings(Reading Cpu, Reading Gpu, Reading Storage)
{
    public static TemperatureReadings AllUnavailable(string reason)
    {
        var reading = Reading.Unavailable(reason);
        return new TemperatureReadings(reading, reading, reading);
    }
}

internal interface ITemperatureReader
{
    TemperatureReadings Read();
}

/// <summary>
/// Temperaturas via LibreHardwareMonitor. A abertura é lenta, por isso ocorre em segundo plano.
/// O aplicativo não instala o driver PawnIO: sem ele, a temperatura da CPU fica indisponível.
/// </summary>
internal sealed partial class TemperatureReader : ITemperatureReader, IDisposable
{
    private const string NoReading = "Nenhuma leitura fornecida pelo sensor";

    private readonly Lock _gate = new();
    private readonly ILogger<TemperatureReader> _logger;
    private readonly Task<Computer?> _opening;
    private bool _disposed;

    public TemperatureReader(ILogger<TemperatureReader> logger)
    {
        _logger = logger;
        _opening = Task.Run(Open);
    }

    public TemperatureReadings Read()
    {
        if (!_opening.IsCompleted)
        {
            return TemperatureReadings.AllUnavailable("Inicializando sensores");
        }

        lock (_gate)
        {
            if (_disposed || _opening.Result is not { } computer)
            {
                return TemperatureReadings.AllUnavailable("Falha ao inicializar os sensores");
            }

            var cpu = new List<double?>();
            var gpu = new List<double?>();
            var storage = new List<double?>();
            foreach (var hardware in computer.Hardware)
            {
                hardware.Update();
                var sensors = hardware.Sensors
                    .Where(sensor => sensor.SensorType == SensorType.Temperature)
                    .Select(sensor => new TemperatureSensor(sensor.Name, sensor.Value))
                    .ToList();
                switch (hardware.HardwareType)
                {
                    case HardwareType.Cpu:
                        cpu.Add(TemperatureSelector.Select(sensors, "Package", "Tctl", "Tdie"));
                        break;
                    case HardwareType.GpuAmd or HardwareType.GpuIntel or HardwareType.GpuNvidia:
                        gpu.Add(TemperatureSelector.Select(sensors, "GPU Core"));
                        break;
                    case HardwareType.Storage:
                        storage.Add(TemperatureSelector.Select(sensors, "Composite"));
                        break;
                }
            }

            return new TemperatureReadings(
                ToReading(cpu, CpuUnavailableReason()),
                ToReading(gpu, NoReading),
                ToReading(storage, Environment.IsPrivilegedProcess ? NoReading : "Sem acesso ao sensor nesta sessão"));
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            // Se a abertura ainda não terminou, o próprio Open fecha o que tiver aberto.
            if (_opening.IsCompletedSuccessfully)
            {
                _opening.Result?.Close();
            }
        }
    }

    private Computer? Open()
    {
        try
        {
            var computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsStorageEnabled = true };
            computer.Open();
            lock (_gate)
            {
                if (_disposed)
                {
                    computer.Close();
                    return null;
                }
            }

            LogOpened(_logger, computer.Hardware.Count, PawnIo.IsInstalled);
            return computer;
        }
#pragma warning disable CA1031 // Biblioteca de terceiros com acesso a hardware: qualquer falha apenas desativa os sensores.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogOpenFailed(_logger, exception);
            return null;
        }
    }

    private static Reading ToReading(List<double?> values, string unavailableReason) =>
        values.Max() is { } value ? Reading.Of(value) : Reading.Unavailable(unavailableReason);

    private static string CpuUnavailableReason() =>
        !PawnIo.IsInstalled ? "Requer o driver PawnIO, não instalado"
        : !Environment.IsPrivilegedProcess ? "Requer execução como administrador"
        : NoReading;

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Sensores inicializados: {HardwareCount} componente(s), PawnIO instalado: {PawnIoInstalled}")]
    private static partial void LogOpened(ILogger logger, int hardwareCount, bool pawnIoInstalled);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sensores de temperatura indisponíveis")]
    private static partial void LogOpenFailed(ILogger logger, Exception exception);
}
