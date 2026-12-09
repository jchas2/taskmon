#if __APPLE__
namespace Task.Monitor.System.Services.Power.Providers.MacOS;

// AppleCLPC energy report IDs are (table index << 32) | key. The keys differ per CLPC driver and the
// indices per macOS major version, and a wrong ID reads an unrelated counter, so a driver or version
// that is not listed gets nothing. The keys come from macmon (https://github.com/vladkens/macmon,
// MIT), whose scripts/clpc.py extracts them from Apple's restore images.
internal static class ClpcReportTable
{
    private static readonly Dictionary<int, (uint Cpu, uint Ane, uint Dram)> IndicesByOsMajor = new() {
        [27] = (16, 24, 26),
    };

    private static readonly Dictionary<string, (string Chips, uint Cpu, uint Ane, uint Dram)> KeysByDriver = new() {
        ["com.apple.driver.AppleT8103CLPCv3"] = ("M1",             0x2CDD31F2, 0x0667FB81, 0xC0C20839),
        ["com.apple.driver.AppleT6000CLPCv3"] = ("M1 Pro, M1 Max", 0x47479059, 0x9AAA17F8, 0xD6CA0CFB),
        ["com.apple.driver.AppleT6002CLPC"]   = ("M1 Ultra",       0xB501816B, 0x14D5A574, 0x76704B08),
        ["com.apple.driver.AppleT8112CLPC"]   = ("M2",             0xB5435137, 0xEA089C36, 0x8B6E0FAA),
        ["com.apple.driver.AppleT6020CLPC"]   = ("M2 Pro, M2 Max", 0xE301CD75, 0x7415FB0F, 0x26244BB6),
        ["com.apple.driver.AppleT6022CLPC"]   = ("M2 Ultra",       0x76F5FD21, 0x3C097307, 0xE8F2DDF9),
        ["com.apple.driver.AppleT8122CLPC"]   = ("M3",             0x54B51C99, 0x960AFE2F, 0x0B9641D3),
        ["com.apple.driver.AppleT6030CLPC"]   = ("M3 Pro",         0xBE03A01A, 0xB8990C38, 0x23809C0F),
        ["com.apple.driver.AppleT6031CLPC"]   = ("M3 Max",         0xD81E0084, 0x313A3BE1, 0x65FF699D),
        ["com.apple.driver.AppleT6032CLPC"]   = ("M3 Ultra",       0xF4A21308, 0x63DC8E25, 0x63DCAAE5),
        ["com.apple.driver.AppleT8132CLPC"]   = ("M4",             0x4A854D94, 0x1FF4A9EC, 0x9A44D225),
        ["com.apple.driver.AppleT6041CLPC"]   = ("M4 Pro, M4 Max", 0x263CF1F0, 0x7849FB5C, 0xFE932624),
        ["com.apple.driver.AppleT8140CLPC"]   = ("",               0x9BF54436, 0x569D941B, 0x035F5005),
        ["com.apple.driver.AppleT8142CLPC"]   = ("M5",             0x43708744, 0xBC5EFDF0, 0xE13633AA),
        ["com.apple.driver.AppleT6050CLPC"]   = ("M5 Pro, M5 Max", 0xD3AB60BB, 0x8C0F1C59, 0xF3C81737),
        ["com.apple.driver.AppleT6050dCLPC"]  = ("",               0x18B3010E, 0x188BD883, 0xA33196F9),
        ["com.apple.driver.AppleT8152CLPC"]   = ("M6",             0x485D4BFC, 0x9380C6BB, 0xE17C13BF),
    };

    public static string ChipsOf(string driver) =>
        KeysByDriver.TryGetValue(driver, out (string Chips, uint Cpu, uint Ane, uint Dram) keys) ? keys.Chips : string.Empty;

    private static ulong Id(uint index, uint key) => ((ulong)index << 32) | key;

    public static IReadOnlyList<ClpcReport>? TryGet(string driver, int osMajor)
    {
        if (!IndicesByOsMajor.TryGetValue(osMajor, out (uint Cpu, uint Ane, uint Dram) index)
            || !KeysByDriver.TryGetValue(driver, out (string Chips, uint Cpu, uint Ane, uint Dram) keys)) {
            return null;
        }

        return [
            new ClpcReport(
                PowerComponent.Cpu,
                PowerRails.Cpu,
                "CPU Energy",
                Id(index.Cpu, keys.Cpu)),
            new ClpcReport(
                PowerComponent.NeuralEngine,
                PowerRails.NeuralEngine,
                "ANE",
                Id(index.Ane, keys.Ane)),
            new ClpcReport(
                PowerComponent.Memory,
                PowerRails.Dram,
                "DRAM",
                Id(index.Dram, keys.Dram)),
        ];
    }
}
#endif
