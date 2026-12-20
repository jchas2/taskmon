#if __LINUX__
using System.Text;
using Task.Monitor.System.Services.Common;
using Task.Monitor.Tests.Common;
using SysDiag = System.Diagnostics;

namespace Task.Monitor.System.Services.Tests.Common;

public sealed class ProcFsTests
{
    private const int ENOENT = 2;

    [Fact]
    public void BootTimeUtc_Is_Before_This_Process_Started()
    {
        using SysDiag::Process current = SysDiag::Process.GetCurrentProcess();

        Assert.InRange(ProcFs.BootTimeUtc, new DateTime(
            2000,
            1,
            1,
            0,
            0,
            0,
            DateTimeKind.Utc), current.StartTime.ToUniversalTime());
    }

    [Fact]
    public void ClockTicksPerSecond_Is_Positive() =>
        Assert.True(ProcFs.ClockTicksPerSecond > 0);

    [Fact]
    public void Read_Grows_The_Buffer_For_A_File_That_Does_Not_Fit()
    {
        using FileCleanupHelper cleanupHelper = new();
        string path = cleanupHelper.GetTempFile(".txt");
        File.WriteAllBytes(path, new byte[10_000]);

        byte[] buffer = new byte[16];

        Assert.Equal(10_000, ProcFs.Read(path, ref buffer, out int error));
        Assert.Equal(0, error);
        Assert.True(buffer.Length >= 10_000);
    }

    [Fact]
    public void Read_Reads_This_Process_Stat()
    {
        byte[] buffer = new byte[64];
        int    length = ProcFs.Read("/proc/self/stat", ref buffer, out _);

        Assert.True(length > 0);
        Assert.True(ProcFs.TrySplitStat(buffer.AsSpan(0, length), out _, out ReadOnlySpan<byte> fields));
        Assert.True(ProcFs.TryGetStatField(fields, 4, out long parentPid));
        Assert.True(parentPid > 0);
    }

    [Fact]
    public void Read_Returns_The_Errno_For_A_Missing_File()
    {
        byte[] buffer = new byte[64];

        Assert.Equal(-1, ProcFs.Read("/proc/no-such-file", ref buffer, out int error));
        Assert.Equal(ENOENT, error);
    }

    private static ReadOnlySpan<byte> Status =>
        "Name:\tbash\nUmask:\t0022\nUid:\t1000\t1001\t1000\t1000\nVmRSS:\t    5120 kB\nRssAnon:\t    1792 kB\n"u8;

    [Fact]
    public void TryGetStatField_Is_False_For_The_State_Letter_And_Past_The_End()
    {
        Assert.True(ProcFs.TrySplitStat("42 (bash) S 7"u8, out _, out ReadOnlySpan<byte> fields));

        Assert.False(ProcFs.TryGetStatField(fields, 3, out _));
        Assert.False(ProcFs.TryGetStatField(fields, 5, out _));
    }

    [Fact]
    public void TryGetStatField_Numbers_Fields_As_The_Man_Page_Does()
    {
        Assert.True(ProcFs.TrySplitStat("42 (bash) S 7 42 42 34816 99 4194560"u8, out _, out ReadOnlySpan<byte> fields));

        Assert.True(ProcFs.TryGetStatField(fields, 4, out long parentPid));
        Assert.True(ProcFs.TryGetStatField(fields, 9, out long flags));
        Assert.Equal(7, parentPid);
        Assert.Equal(4194560, flags);
    }

    [Fact]
    public void TryGetValue_Ignores_A_Key_That_Only_Starts_Another()
    {
        Assert.False(ProcFs.TryGetValue(
            Status,
            "Vm"u8,
            0,
            out _));

        Assert.False(ProcFs.TryGetValue(
            Status,
            "Rss"u8,
            0,
            out _));
    }

    [Fact]
    public void TryGetValue_Is_False_For_A_Missing_Key() =>
        Assert.False(ProcFs.TryGetValue(
            Status,
            "VmSwap:"u8,
            0,
            out _));

    [Fact]
    public void TryGetValue_Reads_The_Indexed_Number_After_The_Key()
    {
        Assert.True(ProcFs.TryGetValue(
            Status,
            "Uid:"u8,
            0,
            out long realUid));

        Assert.True(ProcFs.TryGetValue(
            Status,
            "Uid:"u8,
            1,
            out long effectiveUid));

        Assert.True(ProcFs.TryGetValue(
            Status,
            "VmRSS:"u8,
            0,
            out long residentKb));

        Assert.Equal(1000, realUid);
        Assert.Equal(1001, effectiveUid);
        Assert.Equal(5120, residentKb);
    }

    [Fact]
    public void TryGetValue_Reads_The_Last_Line_Without_A_Newline()
    {
        Assert.True(ProcFs.TryGetValue(
            "cpu 1 2 3\nbtime 1766200000"u8,
            "btime"u8,
            0,
            out long seconds));

        Assert.Equal(1766200000, seconds);
    }

    [Fact]
    public void TrySplitStat_Is_False_Without_A_Name() =>
        Assert.False(ProcFs.TrySplitStat("1234 S 1 2"u8, out _, out _));

    [Fact]
    public void TrySplitStat_Keeps_Spaces_And_Parentheses_In_The_Name()
    {
        Assert.True(ProcFs.TrySplitStat("1234 (a) b (c) S 1 2"u8, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> fields));

        Assert.Equal("a) b (c", Encoding.UTF8.GetString(name));
        Assert.True(ProcFs.TryGetStatField(fields, 4, out long parentPid));
        Assert.Equal(1, parentPid);
    }
}
#endif
