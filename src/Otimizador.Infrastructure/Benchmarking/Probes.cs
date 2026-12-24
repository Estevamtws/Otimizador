using System.Net.NetworkInformation;
using System.Net.Sockets;
using Otimizador.Application.Benchmarking;
using Otimizador.Infrastructure.Monitoring;

namespace Otimizador.Infrastructure.Benchmarking;

internal sealed class ResourceProbeFactory(IMemoryReader memory) : IResourceProbeFactory
{
    public IResourceProbe Create() => new ResourceProbe(memory);

    private sealed class ResourceProbe(IMemoryReader memory) : IResourceProbe
    {
        private readonly PerformanceCounterReader _counters = new();

        public ResourceSample Read()
        {
            var readings = _counters.Read();
            return new ResourceSample(
                readings.CpuUsage.Value, readings.GpuUsage.Value, memory.Read().UsagePercent.Value,
                readings.DiskActivity.Value, _counters.ReadDiskLatency().Value);
        }

        public void Dispose() => _counters.Dispose();
    }
}

/// <summary>Ping ao gateway: mede a rede local sem contatar servidores externos. Resolução de 1 ms.</summary>
internal sealed class GatewayLatencyProbe : ILatencyProbe
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(800);

    public async Task<double?> MeasureAsync(CancellationToken cancellationToken)
    {
        var gateway = NetworkInterface.GetAllNetworkInterfaces()
            .Where(network => network.OperationalStatus == OperationalStatus.Up && network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(network => network.GetIPProperties().GatewayAddresses)
            .Select(address => address.Address)
            .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !address.Equals(System.Net.IPAddress.Any));
        if (gateway is null)
        {
            return null;
        }

        using var ping = new Ping();
        try
        {
            var reply = await ping.SendPingAsync(gateway, Timeout, cancellationToken: cancellationToken).ConfigureAwait(false);
            return reply.Status == IPStatus.Success ? reply.RoundtripTime : null;
        }
        catch (PingException)
        {
            return null;
        }
    }
}
