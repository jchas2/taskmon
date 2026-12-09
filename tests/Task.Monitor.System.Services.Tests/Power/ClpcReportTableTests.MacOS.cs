#if __APPLE__
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Services.Power.Providers.MacOS;

namespace Task.Monitor.System.Services.Tests.Power;

public sealed class ClpcReportTableTests
{
    [Fact]
    public void ChipsOf_Names_The_Chips_A_Driver_Serves()
    {
        Assert.Equal("M4 Pro, M4 Max", ClpcReportTable.ChipsOf("com.apple.driver.AppleT6041CLPC"));
        Assert.Equal(string.Empty,     ClpcReportTable.ChipsOf("com.apple.driver.AppleT9999CLPC"));
    }

    [Fact]
    public void TryGet_Builds_The_Ids_From_The_Index_And_The_Key()
    {
        IReadOnlyList<ClpcReport> reports = ClpcReportTable.TryGet("com.apple.driver.AppleT6050CLPC", 27)!;

        Assert.Equal(
            [
                (PowerComponent.Cpu,          PowerRails.Cpu,          "CPU Energy", 0x0000_0010_D3AB_60BBUL),
                (PowerComponent.NeuralEngine, PowerRails.NeuralEngine, "ANE",        0x0000_0018_8C0F_1C59UL),
                (PowerComponent.Memory,       PowerRails.Dram,         "DRAM",       0x0000_001A_F3C8_1737UL),
            ],
            reports.Select(report => (report.Component, report.Rail, report.Name, report.Id)));
    }

    [Theory]
    [InlineData("com.apple.driver.AppleT9999CLPC", 27)]
    [InlineData("com.apple.driver.AppleT6030CLPC", 26)]
    [InlineData("com.apple.driver.AppleT6030CLPC", 28)]
    [InlineData("com.apple.driver.AppleT6030CLPC", 0)]
    public void TryGet_Lists_Nothing_For_An_Unknown_Driver_Or_Version(string driver, int osMajor)
    {
        Assert.Null(ClpcReportTable.TryGet(driver, osMajor));
    }
}
#endif
