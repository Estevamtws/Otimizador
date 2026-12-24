namespace Otimizador.Domain.Monitoring;

/// <summary>
/// Leitura de um sensor ou contador. Uma leitura ausente sempre carrega o motivo,
/// para que a interface nunca exiba zero ou estimativa no lugar de um dado que não existe.
/// </summary>
public readonly record struct Reading
{
    private readonly string? _unavailableReason;

    private Reading(double? value, string? unavailableReason)
    {
        Value = value;
        _unavailableReason = unavailableReason;
    }

    public double? Value { get; }

    public bool IsAvailable => Value.HasValue;

    /// <summary>Motivo da indisponibilidade, ou <c>null</c> quando há valor.</summary>
    public string? UnavailableReason => IsAvailable ? null : _unavailableReason ?? "Sem leitura";

    public static Reading Of(double value) =>
        double.IsFinite(value) ? new Reading(value, null) : Unavailable("Leitura inválida");

    /// <summary>Cria uma leitura percentual limitada ao intervalo de 0 a 100.</summary>
    public static Reading Percent(double value) =>
        double.IsFinite(value) ? new Reading(Math.Clamp(value, 0, 100), null) : Unavailable("Leitura inválida");

    public static Reading Unavailable(string reason) => new(null, reason);
}
