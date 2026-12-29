using System.Runtime.Versioning;
using Task.Monitor.System.Services.Process;
using SysDiag = System.Diagnostics;

namespace Task.Monitor.System.Services.Tests.Process;

public sealed class ProcessServiceModulesTests
{
    [SkippableFact]
    [SupportedOSPlatform("windows")]
    public void Should_Enumerate_Module_Properties_For_Current_Process()
    {
        using SysDiag::Process currentProcess = SysDiag::Process.GetCurrentProcess();
        List<ModuleInfo> modules = new ProcessService().Operations.GetModules(currentProcess.Id);

        foreach (ModuleInfo moduleInfo in modules) {
            Assert.NotNull(moduleInfo.ModuleName);
            Assert.NotEmpty(moduleInfo.ModuleName);

            Assert.NotNull(moduleInfo.FileName);
            Assert.NotEmpty(moduleInfo.FileName);
        }
    }

    [SkippableFact]
    [SupportedOSPlatform("linux")]
    public void Should_Enumerate_Module_Properties_For_Current_Process_Linux()
    {
        using SysDiag::Process currentProcess = SysDiag::Process.GetCurrentProcess();
        List<ModuleInfo> modules = new ProcessService().Operations.GetModules(currentProcess.Id);

        foreach (ModuleInfo moduleInfo in modules) {
            Assert.NotEmpty(moduleInfo.FileName);
            Assert.NotEmpty(moduleInfo.ModuleName);
            Assert.Equal(Path.GetFileName(moduleInfo.FileName), moduleInfo.ModuleName);
        }

        Assert.Contains(modules, m => m.ModuleName.StartsWith("libc.so", StringComparison.Ordinal));
        Assert.Equal(modules.Select(m => m.FileName).Distinct().Count(), modules.Count);
    }

    [SkippableFact]
    [SupportedOSPlatform("macos")]
    public void Should_Enumerate_Module_Properties_For_Current_Process_MacOS()
    {
        using SysDiag::Process currentProcess = SysDiag::Process.GetCurrentProcess();
        List<ModuleInfo> modules = new ProcessService().Operations.GetModules(currentProcess.Id);

        foreach (ModuleInfo moduleInfo in modules) {
            Assert.NotEmpty(moduleInfo.FileName);
            Assert.NotEmpty(moduleInfo.ModuleName);
            Assert.Equal(Path.GetFileName(moduleInfo.FileName), moduleInfo.ModuleName);
        }

        Assert.Contains(modules, m => m.FileName.EndsWith(".dylib", StringComparison.Ordinal));
        Assert.Equal(modules.Select(m => m.FileName).Distinct().Count(), modules.Count);
    }

    [SkippableFact]
    [SupportedOSPlatform("macos")]
    public void Should_Return_Modules_For_Current_Process_MacOS()
    {
        using SysDiag::Process currentProcess = SysDiag::Process.GetCurrentProcess();
        List<ModuleInfo> modules = new ProcessService().Operations.GetModules(currentProcess.Id);

        Assert.InRange(modules.Count, 1, int.MaxValue);
    }

    [SkippableFact]
    [SupportedOSPlatform("windows")]
    public void Should_Return_Modules_For_Current_Process_Windows()
    {
        using SysDiag::Process currentProcess = SysDiag::Process.GetCurrentProcess();
        List<ModuleInfo> modules = new ProcessService().Operations.GetModules(currentProcess.Id);

        Assert.InRange(modules.Count, 1, int.MaxValue);
    }

    [Fact]
    public void Should_Return_No_Modules_For_A_Negative_Pid() =>
        Assert.Empty(new ProcessService().Operations.GetModules(-1));

    [SkippableFact]
    [SupportedOSPlatform("macos")]
    public void Should_Return_No_Modules_For_Kernel_Task_MacOS()
    {
        Skip.IfNot(OperatingSystem.IsMacOS());

        Assert.Empty(new ProcessService().Operations.GetModules(0));
    }
}
