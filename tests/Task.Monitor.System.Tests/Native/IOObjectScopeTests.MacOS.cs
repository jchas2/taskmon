#if __APPLE__
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Tests.Native;

public sealed class IOObjectScopeTests
{
    [Fact]
    public void Converts_To_The_Handle_Type()
    {
        using IOObjectScope scope = new(GetPlatformExpert());

        uint handle = scope;

        Assert.False(scope.IsNull);
        Assert.Equal(scope.Value, handle);
    }

    [Fact]
    public void Disposing_A_Null_Scope_Does_Nothing()
    {
        using IOObjectScope scope = new(0);

        Assert.True(scope.IsNull);
    }

    // Present on every Mac: the root of the device tree.
    private static uint GetPlatformExpert() =>
        IOKit.IOServiceGetMatchingService(0, IOKit.IOServiceMatching("IOPlatformExpertDevice"));

    [Fact]
    public void Releases_Its_Object_Exactly_Once()
    {
        uint service = GetPlatformExpert();
        Assert.NotEqual(0u, service);

        try {
            IOKit.IOObjectRetain(service); // Taken by the scope below.
            uint before = IOKit.IOObjectGetUserRetainCount(service);

            using (IOObjectScope scope = new(service)) {
                Assert.Equal(service, scope.Value);
            }

            Assert.Equal(before - 1, IOKit.IOObjectGetUserRetainCount(service));
        }
        finally {
            IOKit.IOObjectRelease(service);
        }
    }
}
#endif
