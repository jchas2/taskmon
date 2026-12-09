#if __APPLE__
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Services.Power.Providers.MacOS;

internal sealed class ClpcDriver(
    string                     bundle,
    ulong                      registryId,
    int                        osMajor,
    IReadOnlyList<ClpcReport>? reports)
{
    internal const string Group    = "CLPC";
    internal const string SubGroup = "Energy Counters";

    // CLPC's energy reports are missing from the IOReport legend, so each channel is described by
    // hand. IOReportTypes.h: a simple integer in the power category with one element, in nanojoules.
    private const long ChannelType   = 1 | (2L << 16) | (1L << 32);
    private const long NanojouleUnit = (3L << 56) | (118L << 32);

    private static readonly Lazy<ClpcDriver?> Installed = new(Find);

    public string Bundle => bundle;

    private XElement Channel(ClpcReport report) =>
        PlistDict(
            ("DriverID",             PlistInteger((long)registryId)),
            ("DriverName",           PlistString("AppleCLPC")),
            ("IOReportGroupName",    PlistString(Group)),
            ("IOReportSubGroupName", PlistString(SubGroup)),
            ("IOReportChannelInfo",  PlistDict(("IOReportChannelUnit", PlistInteger(NanojouleUnit)))),
            ("LegendChannel",        PlistArray(PlistInteger((long)report.Id), PlistInteger(ChannelType), PlistString(report.Name))));

    public nint CreateChannels()
    {
        if (reports is not { Count: > 0 }) {
            return nint.Zero;
        }

        XElement plist = new(
            "plist",
            new XAttribute("version", "1.0"),
            PlistDict(("IOReportChannels", PlistArray([.. reports.Select(Channel)]))));

        return PropertyList.CreateMutable(Encoding.UTF8.GetBytes(plist.ToString(SaveOptions.DisableFormatting)));
    }

    public static ClpcDriver? Current => Installed.Value;

    private static ClpcDriver? Find()
    {
        using IOObjectScope service = new(IOKit.IOServiceGetMatchingService(0, IOKit.IOServiceMatching("AppleCLPC")));

        if (service.IsNull
            || IOKit.IORegistryEntryGetRegistryEntryID(service, out ulong id) != 0
            || IOKitProperties.SearchProperty(service, "CFBundleIdentifier") is not string driver) {
            return null;
        }

        int major = ParseOsMajor(Sysctl.GetString("kern.osproductversion"));

        return new ClpcDriver(
            driver,
            id,
            major,
            ClpcReportTable.TryGet(driver, major));
    }

    public int OsMajor => osMajor;

    internal static int ParseOsMajor(string? version) =>
        int.TryParse(version?.Split('.')[0], CultureInfo.InvariantCulture, out int major) ? major : 0;

    private static XElement PlistArray(params XElement[] items) => new("array", items);

    private static XElement PlistDict(params (string Key, XElement Value)[] entries) =>
        new("dict", entries.SelectMany(entry => new[] { new XElement("key", entry.Key), entry.Value }));

    private static XElement PlistInteger(long value) => new("integer", value.ToString(CultureInfo.InvariantCulture));

    private static XElement PlistString(string value) => new("string", value);

    public IReadOnlyList<ClpcReport>? Reports => reports;
}
#endif
