#if __LINUX__
using Task.Monitor.System.Services.InstalledApps;

namespace Task.Monitor.System.Services.Tests.InstalledApps;

public sealed class RpmDatabaseTests : IDisposable
{
    private const string Calculator = "/usr/share/applications/org.gnome.Calculator.desktop";
    private const string Mine       = "/usr/local/share/applications/mine.desktop";

    // What rpm -qf prints with the query format: every file of each owning package, and a message
    // for a file no package owns.
    private const string Output =
        "/usr/bin/gnome-calculator\tgnome-calculator\t47.1-1.fc41\tFedora Project\t1735000000\t9437184\n" +
        "/usr/share/applications/org.gnome.Calculator.desktop\tgnome-calculator\t47.1-1.fc41\tFedora Project\t1735000000\t9437184\n" +
        "file /usr/local/share/applications/mine.desktop is not owned by any package\n";

    private readonly List<IReadOnlyList<string>> calls    = [];
    private readonly string                      database = Directory.CreateTempSubdirectory("taskmon-rpm-").FullName;

    public RpmDatabaseTests() => File.WriteAllText(Path.Combine(database, "rpmdb.sqlite"), "");

    public void Dispose() => Directory.Delete(database, recursive: true);

    private RpmDatabase Fake(string? output = Output) =>
        new(arguments => {
            calls.Add(arguments);
            return output;
        }, [Path.Combine(database, "missing"), database]);

    [Fact]
    public void FindOwners_Asks_Rpm_Once_Until_The_Database_Changes()
    {
        RpmDatabase database = Fake();
        List<string> notes   = [];

        Dictionary<string, PackageOwner> owners = database.FindOwners([Calculator, Mine], notes);

        Assert.Equal([Calculator], owners.Keys);
        Assert.Equal(["-qf", "--queryformat", RpmDatabase.QueryFormat, Calculator, Mine], Assert.Single(calls));
        Assert.Equal(["rpm: 1 of 2 launchers owned"], notes);

        database.FindOwners([Mine, Calculator], notes);
        Assert.Single(calls);

        File.SetLastWriteTimeUtc(Path.Combine(this.database, "rpmdb.sqlite"), DateTime.UtcNow.AddMinutes(1));
        database.FindOwners([Calculator, Mine], notes);
        Assert.Equal(2, calls.Count);
    }

    [Fact]
    public void FindOwners_Notes_A_Query_That_Did_Not_Run()
    {
        List<string> notes = [];

        Assert.Empty(Fake(output: null).FindOwners([Calculator], notes));
        Assert.Equal(["rpm FAILED: rpm -qf didn't run"], notes);
    }

    [Fact]
    public void FindOwners_Skips_Rpm_Without_A_Database()
    {
        RpmDatabase database = new(arguments => {
            calls.Add(arguments);
            return Output;
        }, [Path.Combine(this.database, "missing")]);

        Assert.Empty(database.FindOwners([Calculator], []));
        Assert.Empty(calls);
    }

    [Fact]
    public void ParseQuery_Ties_Each_Launcher_To_Its_Package()
    {
        Dictionary<string, PackageOwner> owners = RpmDatabase.ParseQuery(
            Output + "/usr/share/applications/vendorless.desktop\tvendorless\t1.0-1\t(none)\tjunk\t\n",
            new HashSet<string>([Calculator, Mine, "/usr/share/applications/vendorless.desktop"]));

        Assert.Equal(
            new PackageOwner(
                "gnome-calculator",
                "rpm",
                "47.1-1.fc41",
                "Fedora Project",
                DateTimeOffset.FromUnixTimeSeconds(1735000000).LocalDateTime,
                9216,
                "rpm -e gnome-calculator"),
            owners[Calculator]);

        Assert.False(owners.ContainsKey(Mine));

        PackageOwner vendorless = owners["/usr/share/applications/vendorless.desktop"];
        Assert.Null(vendorless.Publisher);
        Assert.Null(vendorless.InstallDate);
        Assert.Null(vendorless.SizeKb);
    }
}
#endif
