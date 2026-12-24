using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Otimizador.Application.Optimization;

namespace Otimizador.Infrastructure.Elevation;

internal enum WorkerAction
{
    Apply,
    Rollback,
    TerminalCommand,
    CaptureFrames,
    Cancel,
}

/// <summary>Pedido ao processo elevado. Contém identificadores e dados, nunca um comando a executar.</summary>
internal sealed record WorkerRequest(WorkerAction Action)
{
    public string? OperationId { get; init; }

    public string? OriginalState { get; init; }

    public string? CommandLine { get; init; }

    public int? ProcessId { get; init; }

    public double Seconds { get; init; }
}

/// <summary>Linha de saída (<see cref="Output"/>) ou encerramento do pedido (<see cref="IsResult"/>).</summary>
internal sealed record WorkerMessage
{
    public OutputKind Output { get; init; }

    public string? Text { get; init; }

    public bool IsResult { get; init; }

    public bool IsCancelled { get; init; }

    public string? Error { get; init; }

    public IReadOnlyList<double>? Frames { get; init; }
}

internal static partial class ElevationProtocol
{
    public const string WorkerArgument = "--elevated-worker";

    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

    public static string CreatePipeName() => $"otimizador-{Guid.NewGuid():N}";

    public static bool IsPipeName(string name) => PipeName().IsMatch(name);

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Deserialize<T>(string line) =>
        JsonSerializer.Deserialize<T>(line, Options) ?? throw new InvalidDataException("Mensagem vazia.");

    [GeneratedRegex(@"^otimizador-[0-9a-f]{32}\z")]
    private static partial Regex PipeName();
}
