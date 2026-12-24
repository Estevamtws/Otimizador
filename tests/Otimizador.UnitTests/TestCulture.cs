using System.Globalization;
using System.Runtime.CompilerServices;

namespace Otimizador.UnitTests;

/// <summary>O aplicativo sempre usa pt-BR; os testes também, seja qual for o idioma do computador.</summary>
internal static class TestCulture
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
