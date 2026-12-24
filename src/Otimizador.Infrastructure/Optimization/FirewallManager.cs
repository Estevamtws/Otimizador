using Otimizador.Application.Optimization;

namespace Otimizador.Infrastructure.Optimization;

internal enum FirewallProfile
{
    Domain = 1,
    Private = 2,
    Public = 4,
}

/// <summary>Estado do Firewall do Windows pela API INetFwPolicy2. Só permite ligar, nunca desligar.</summary>
internal static class FirewallManager
{
    public static ISettingAccessor Profile(FirewallProfile profile) => new Accessor(profile);

    public static bool IsEnabled(FirewallProfile profile) => (bool)CreatePolicy().FirewallEnabled[(int)profile];

    private static dynamic CreatePolicy() =>
        Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;

    private sealed class Accessor(FirewallProfile profile) : ISettingAccessor
    {
        public string Target => profile switch
        {
            FirewallProfile.Domain => "Firewall, rede de domínio",
            FirewallProfile.Private => "Firewall, rede privada",
            _ => "Firewall, rede pública",
        };

        public Task<string?> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult<string?>(IsEnabled(profile) ? "1" : "0");

        public Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken)
        {
            if (value != "1")
            {
                throw new InvalidOperationException("O aplicativo não desliga o firewall.");
            }

            CreatePolicy().FirewallEnabled[(int)profile] = true;
            return Task.CompletedTask;
        }

        public bool IsValid(string? value) => value is "0" or "1";

        public string Describe(string? value) => value == "1" ? "Ligado" : "Desligado";
    }
}
