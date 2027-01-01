using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Task.Monitor.Tests;

internal static class RegionCulture
{
    // Pin all tests to the en-GB local.
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255", Justification = "Test assembly.")]
    internal static void PinToBritish() =>
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("en-GB");
}
