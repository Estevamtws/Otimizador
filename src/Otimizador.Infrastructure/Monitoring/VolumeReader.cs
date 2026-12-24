using Otimizador.Domain.Monitoring;

namespace Otimizador.Infrastructure.Monitoring;

internal interface IVolumeReader
{
    IReadOnlyList<VolumeMetrics> Read();
}

internal sealed class VolumeReader : IVolumeReader
{
    public IReadOnlyList<VolumeMetrics> Read()
    {
        var volumes = new List<VolumeMetrics>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive is { DriveType: DriveType.Fixed, IsReady: true })
                {
                    volumes.Add(new VolumeMetrics(
                        drive.Name.TrimEnd('\\'), drive.VolumeLabel, drive.TotalSize, drive.TotalFreeSpace));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Volume removido ou bloqueado (por exemplo, BitLocker) entre a listagem e a leitura.
            }
        }

        return volumes;
    }
}
