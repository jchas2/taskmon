#if __LINUX__
using System.Runtime.InteropServices;

namespace Task.Monitor.Interop.Linux;

// The .NET runtime's own shim over ICU, the Unicode library that supplies its culture data.
public static class Icu
{
    public const string LibSystemGlobalizationNative = "libSystem.Globalization.Native";

    // The call the runtime makes before it first uses a culture. Returns 0 when ICU isn't installed.
    [DllImport(LibSystemGlobalizationNative, EntryPoint = "GlobalizationNative_LoadICU")]
    public static extern int Load();
}
#endif
