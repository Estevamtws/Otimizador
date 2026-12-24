using System.ComponentModel;
using System.Runtime.InteropServices;
using Otimizador.Application.Optimization;

namespace Otimizador.Infrastructure.Optimization;

/// <summary>Animações de controles e janelas do usuário atual, por SystemParametersInfo.</summary>
internal static partial class InterfaceEffectsManager
{
    private const uint GetClientAreaAnimation = 0x1042;
    private const uint SetClientAreaAnimation = 0x1043;
    private const uint UpdateProfileAndNotify = 0x0001 | 0x0002;

    public static ISettingAccessor Animations() => new Accessor();

    private sealed class Accessor : ISettingAccessor
    {
        public string Target => "Animações da interface";

        public Task<string?> ReadAsync(CancellationToken cancellationToken)
        {
            var enabled = 0;
            Check(ReadParameter(GetClientAreaAnimation, 0, ref enabled, 0));
            return Task.FromResult<string?>(enabled != 0 ? "1" : "0");
        }

        public Task WriteAsync(string? value, IOperationOutput output, CancellationToken cancellationToken)
        {
            if (!IsValid(value))
            {
                throw new InvalidDataException($"Valor de animação não permitido: {value}");
            }

            // Para este parâmetro, o valor é passado no próprio ponteiro.
            Check(WriteParameter(SetClientAreaAnimation, 0, value == "1" ? 1 : 0, UpdateProfileAndNotify));
            return Task.CompletedTask;
        }

        public bool IsValid(string? value) => value is "0" or "1";

        public string Describe(string? value) => value == "1" ? "Ligadas" : "Desligadas";

        private static void Check(bool success)
        {
            if (!success)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ReadParameter(uint action, uint parameter, ref int value, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WriteParameter(uint action, uint parameter, nint value, uint flags);
}
