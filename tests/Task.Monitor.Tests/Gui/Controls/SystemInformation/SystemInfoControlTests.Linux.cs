#if __LINUX__
using Task.Monitor.Gui.Controls.SystemInformation;
using Task.Monitor.Resources;
using Task.Monitor.System;

namespace Task.Monitor.Tests.Gui.Controls.SystemInformation;

public sealed partial class SystemInfoControlTests
{
    [Fact]
    public void The_Summary_Shows_The_Kernel_Instead_Of_A_Version()
    {
        SystemInfoControl ctrl = CreateControl();
        ctrl.Draw();

        Assert.Contains(
            ctrl.SummaryItemsForTests,
            item => item.SubItems[0].Text == Strings.SystemInfoKernel && item.SubItems[1].Text == SystemInfo.GetKernelRelease());

        Assert.DoesNotContain(ctrl.SummaryItemsForTests, item => item.SubItems[0].Text == Strings.LabelVersion);

        ctrl.Unload();
    }
}
#endif
