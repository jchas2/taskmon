#if __APPLE__
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Services.DiskSpace;

namespace Task.Monitor.System.Services.Tests.DiskSpace;

public sealed partial class ScanRootProviderTests
{
    [Fact]
    public void GetCandidates_Leaves_Out_The_System_Volumes()
    {
        IReadOnlyList<string> candidates = ScanRootProvider.GetCandidates();

        Assert.Contains("/", candidates);
        Assert.DoesNotContain(candidates, path => path.StartsWith("/System/Volumes/", StringComparison.Ordinal));
    }

    [Fact]
    public void IsHidden_Is_False_For_A_Path_That_Does_Not_Exist()
    {
        Assert.False(ScanRootProvider.IsHidden($"/Volumes/taskmon-{Guid.NewGuid():N}"));
    }

    [Fact]
    public void IsHidden_Is_False_For_The_Root_Volume()
    {
        Assert.False(ScanRootProvider.IsHidden("/"));
    }

    [Theory]
    [InlineData("/System/Volumes/Data")]
    [InlineData("/System/Volumes/Preboot")]
    [InlineData("/System/Volumes/VM")]
    public void IsHidden_Is_True_For_The_System_Volumes(string path)
    {
        Assert.True(ScanRootProvider.IsHidden(path));
    }

    [Fact]
    public unsafe void Statfs_Fills_The_Apple_Silicon_Layout()
    {
        Assert.Equal(2168, sizeof(Libc.StatFs));
        Assert.Equal(0, Libc.statfs("/", out Libc.StatFs stats));
        Assert.Equal("apfs", new string((sbyte*)stats.f_fstypename));
        Assert.Equal("/", new string((sbyte*)stats.f_mntonname));
    }
}
#endif
