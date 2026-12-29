#if __UNIX__
using Task.Monitor.System.Services.Thermal;

namespace Task.Monitor.System.Services.Tests.Thermal;

public sealed class SmcThermalKeysTests
{
    [Theory]
    [InlineData("Tf21", true)]
    [InlineData("Ts0P", true)]
    [InlineData("TH0x", true)]
    [InlineData("PSTR", true)]
    [InlineData("Tp0P", false)]
    [InlineData("TPCD", false)]
    public void Classify_Drops_Unknown_Keys(string key, bool appleSilicon)
    {
        Assert.Null(SmcThermalKeys.Classify(key, appleSilicon));
    }

    [Theory]
    [InlineData("Tp0K", true,  ThermalComponent.Cpu,     SmcThermalKeys.PerformanceCores)]
    [InlineData("Te05", true,  ThermalComponent.Cpu,     SmcThermalKeys.EfficiencyCores)]
    [InlineData("Tg0D", true,  ThermalComponent.Gpu,     "")]
    [InlineData("TaLP", true,  ThermalComponent.Ambient, "")]
    [InlineData("TB0T", true,  ThermalComponent.Battery, "")]
    [InlineData("TB2T", false, ThermalComponent.Battery, "")]
    [InlineData("TC0D", false, ThermalComponent.Cpu,     "")]
    [InlineData("TC3C", false, ThermalComponent.Cpu,     "")]
    [InlineData("TCXC", false, ThermalComponent.Cpu,     "")]
    [InlineData("TG0P", false, ThermalComponent.Gpu,     "")]
    [InlineData("TA0P", false, ThermalComponent.Ambient, "")]
    public void Classify_Groups_Known_Temperature_Keys(
        string           key,
        bool             appleSilicon,
        ThermalComponent component,
        string           cluster)
    {
        Assert.Equal(new SmcThermalKeys.Group(component, cluster), SmcThermalKeys.Classify(key, appleSilicon));
    }

    [Fact]
    public void Hottest_Drops_A_Group_With_No_Plausible_Reading()
    {
        SmcThermalKeys.Group gpu = new(ThermalComponent.Gpu, string.Empty);

        Assert.Empty(SmcThermalKeys.Hottest([(gpu, 0.0), (gpu, -12.0)]));
    }

    [Fact]
    public void Hottest_Reports_The_Hottest_Plausible_Reading_Per_Group()
    {
        SmcThermalKeys.Group pCores = new(ThermalComponent.Cpu, SmcThermalKeys.PerformanceCores);
        SmcThermalKeys.Group eCores = new(ThermalComponent.Cpu, SmcThermalKeys.EfficiencyCores);

        Dictionary<SmcThermalKeys.Group, double> hottest = SmcThermalKeys.Hottest([
            (pCores, 41.4), (pCores, 67.1), (pCores, 52.0), (pCores, 140.0),
            (eCores, 49.1), (eCores, 3.0),
        ]).ToDictionary(reading => reading.Group, reading => reading.Celsius);

        Assert.Equal(67.1, hottest[pCores]);
        Assert.Equal(49.1, hottest[eCores]);
    }
}
#endif
