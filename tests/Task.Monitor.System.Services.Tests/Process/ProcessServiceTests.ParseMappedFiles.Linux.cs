#if __LINUX__
using Task.Monitor.System.Services.Process;

namespace Task.Monitor.System.Services.Tests.Process;

public sealed partial class ProcessServiceTests
{
    private static readonly string[] Maps = [
        "5591c4a00000-5591c4a2e000 r--p 00000000 103:02 1838       /usr/bin/bash",
        "5591c4a2e000-5591c4b0c000 r-xp 0002e000 103:02 1838       /usr/bin/bash",
        "5591c5f7d000-5591c6138000 rw-p 00000000 00:00 0          [heap]",
        "7f3a1c200000-7f3a1c228000 r--p 00000000 103:02 4321       /usr/lib/x86_64-linux-gnu/libc.so.6",
        "7f3a1c228000-7f3a1c3bd000 r-xp 00028000 103:02 4321       /usr/lib/x86_64-linux-gnu/libc.so.6",
        "7f3a1c400000-7f3a1c4c0000 r--p 00000000 103:02 5555       /usr/lib/locale/locale-archive",
        "7f3a1c500000-7f3a1c510000 r-xp 00000000 103:02 6666       /opt/My App/lib plugin.so",
        "7f3a1c600000-7f3a1c610000 r-xp 00000000 103:02 7777       /tmp/old.so (deleted)",
        "7ffd5a1f0000-7ffd5a1f2000 r-xp 00000000 00:00 0          [vdso]",
        "7ffd5a1f3000-7ffd5a1f5000 rw-p 00000000 00:00 0 "
    ];

    [Fact]
    public void ParseMappedFiles_Lists_Each_Executable_File_Once_In_Load_Order()
    {
        List<ModuleInfo> modules = ProcessService.ParseMappedFiles(Maps);

        Assert.Equal(
            ["/usr/bin/bash", "/usr/lib/x86_64-linux-gnu/libc.so.6", "/opt/My App/lib plugin.so", "/tmp/old.so (deleted)"],
            modules.Select(module => module.FileName));

        Assert.Equal(["bash", "libc.so.6", "lib plugin.so", "old.so (deleted)"], modules.Select(module => module.ModuleName));
    }

    [Fact]
    public void ParseMappedFiles_Skips_Data_Files_And_Anonymous_Mappings() =>
        Assert.DoesNotContain(
            ProcessService.ParseMappedFiles(Maps),
            module => module.FileName is "/usr/lib/locale/locale-archive" || !module.FileName.StartsWith('/'));
}
#endif
