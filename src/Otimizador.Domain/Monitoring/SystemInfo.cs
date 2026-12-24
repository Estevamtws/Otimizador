namespace Otimizador.Domain.Monitoring;

/// <summary>Informações que não mudam durante a execução. Campos não identificados ficam nulos.</summary>
public sealed record SystemInfo(
    string MachineName,
    string? OperatingSystem,
    string? Processor,
    int LogicalProcessors,
    IReadOnlyList<string> GraphicsAdapters,
    bool IsElevated);
