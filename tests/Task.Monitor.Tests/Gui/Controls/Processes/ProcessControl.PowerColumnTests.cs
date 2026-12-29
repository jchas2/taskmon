using Task.Monitor.Gui.Controls.Processes;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Services.Process;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.Tests.Gui.Controls.Processes;

public sealed class ProcessControlPowerColumnTests
{
    private const ulong TotalPhysicalMemory = 8UL * 1024 * 1024 * 1024;

    private static readonly Task.Monitor.Configuration.AppConfig appConfig =
        new RunContextHelper().GetRunContext().AppConfig;

    private static ProcessEntry Entry(ProcessPowerBucket bucket) =>
        new() { Pid = 1, FileDescription = "test.exe", CmdLine = "test", PowerBucket = bucket };

    [Theory]
    [InlineData(ProcessPowerBucket.VeryLow,  "10")]
    [InlineData(ProcessPowerBucket.Low,      "20")]
    [InlineData(ProcessPowerBucket.Moderate, "40")]
    [InlineData(ProcessPowerBucket.High,     "70")]
    [InlineData(ProcessPowerBucket.VeryHigh, "100")]
    public void Gives_Each_Power_Bucket_Its_Share_Of_The_Bar(ProcessPowerBucket bucket, string expected)
    {
        ProcessControl.ProcessListViewItem item = new(Entry(bucket), TotalPhysicalMemory, appConfig);

        Assert.Equal(expected, item.SubItems[(int)ProcessControl.Columns.Power].Text);
    }

    [Fact]
    public void Is_Coloured_By_Its_Load()
    {
        ProcessControl.ProcessListViewItem item = new(Entry(ProcessPowerBucket.VeryHigh), TotalPhysicalMemory, appConfig);
        ListViewSubItem power                   = item.SubItems[(int)ProcessControl.Columns.Power];

        Assert.Equal(appConfig.Theme.StatusError, power.ForegroundColor);
    }

    [Fact]
    public void Takes_The_Metre_Style()
    {
        RunContext     runContext = new RunContextHelper().GetRunContext();
        ProcessControl ctrl       = new(runContext.ServiceController, runContext.Terminal, runContext.AppConfig);

        ListPaneTestHelper.AssertMetreColumnsFollowTheSetting(ctrl, runContext.AppConfig, [(int)ProcessControl.Columns.Power]);

        ctrl.Unload();
    }

    [Fact]
    public void UpdateSubItems_Refreshes_The_Power_Bucket()
    {
        ProcessControl.ProcessListViewItem item = new(Entry(ProcessPowerBucket.Low), TotalPhysicalMemory, appConfig);

        item.UpdateSubItems(Entry(ProcessPowerBucket.VeryHigh), TotalPhysicalMemory);

        Assert.Equal("100", item.SubItems[(int)ProcessControl.Columns.Power].Text);
    }
}
