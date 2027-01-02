using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace MiHomeUnitTests.Infrastructure;

internal static class TestCulture
{
    // Runs the whole suite in the given culture: MIHOME_TEST_CULTURE=sv-SE dotnet test MiHomeUnitTests
    [ModuleInitializer]
    internal static void Initialize()
    {
        if (Environment.GetEnvironmentVariable("MIHOME_TEST_CULTURE") is not { Length: > 0 } name) return;
        var culture = CultureInfo.GetCultureInfo(name);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
    }
}
