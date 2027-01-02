#if __WIN32__
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Win32;

namespace Task.Monitor.System.Tests.Native;

public sealed class AdlLibraryTests
{
    // ADL fills the structure in place, so a wrong layout makes it write past the buffer.
    [Fact]
    public unsafe void ADLTemperature_Matches_Adl_Structures_H()
    {
        Assert.Equal(8, sizeof(Adl.ADLTemperature));
        Assert.Equal(0, Marshal.OffsetOf<Adl.ADLTemperature>(nameof(Adl.ADLTemperature.iSize)));
        Assert.Equal(4, Marshal.OffsetOf<Adl.ADLTemperature>(nameof(Adl.ADLTemperature.iTemperature)));
    }
}
#endif
