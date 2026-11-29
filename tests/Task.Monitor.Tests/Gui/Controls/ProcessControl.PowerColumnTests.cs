using Task.Monitor.Gui.Controls.Processes;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Services.Process;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.Tests.Gui.Controls;

public sealed class ProcessControlPowerColumnTests
{
    private const ulong TotalPhysicalMemory = 8UL * 1024 * 1024 * 1024;

    private static readonly Task.Monitor.Configuration.AppConfig AppConfig =
        new RunContextHelper().GetRunContext().AppConfig;

    private static ProcessEntry Entry(ProcessPowerBucket bucket) =>
        new() { Pid = 1, FileDescription = "test.exe", CmdLine = "test", PowerBucket = bucket };

    // The bar keeps its load colour on a selected row, as the stack controls' metres do.
    [Fact]
    public void Keeps_Its_Load_Colour_On_A_Selected_Row()
    {
        ProcessControl.ProcessListViewItem item = new(Entry(ProcessPowerBucket.VeryHigh), TotalPhysicalMemory, AppConfig);
        ListViewSubItem power = item.SubItems[(int)ProcessControl.Columns.Power];

        Assert.Equal(AppConfig.Theme.StatusError, power.ForegroundColor);
        Assert.True(power.KeepColourOnSelection);
    }

    // Each bucket is a fixed-width bar of ten cells, so the column lines up whatever the bucket.
    [Theory]
    [InlineData(ProcessPowerBucket.VeryLow,  "⣿         ")]
    [InlineData(ProcessPowerBucket.Low,      "⣿⣿        ")]
    [InlineData(ProcessPowerBucket.Moderate, "⣿⣿⣿⣿      ")]
    [InlineData(ProcessPowerBucket.High,     "⣿⣿⣿⣿⣿⣿⣿   ")]
    [InlineData(ProcessPowerBucket.VeryHigh, "⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿")]
    public void Renders_The_Power_Bucket_As_A_Bar(ProcessPowerBucket bucket, string expected)
    {
        ProcessControl.ProcessListViewItem item = new(Entry(bucket), TotalPhysicalMemory, AppConfig);

        Assert.Equal(expected, item.SubItems[(int)ProcessControl.Columns.Power].Text);
    }

    [Fact]
    public void UpdateSubItems_Refreshes_The_Power_Bucket()
    {
        ProcessControl.ProcessListViewItem item = new(Entry(ProcessPowerBucket.Low), TotalPhysicalMemory, AppConfig);

        item.UpdateSubItems(Entry(ProcessPowerBucket.VeryHigh), TotalPhysicalMemory);

        Assert.Equal("⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿", item.SubItems[(int)ProcessControl.Columns.Power].Text);
    }
}
