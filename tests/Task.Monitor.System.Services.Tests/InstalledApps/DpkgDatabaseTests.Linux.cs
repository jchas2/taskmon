#if __LINUX__
using Task.Monitor.System.Services.InstalledApps;

namespace Task.Monitor.System.Services.Tests.InstalledApps;

public sealed class DpkgDatabaseTests : IDisposable
{
    private const string Status =
        "Package: gnome-calculator\n" +
        "Status: install ok installed\n" +
        "Installed-Size: 3464\n" +
        "Maintainer: Ubuntu Developers <ubuntu-devel-discuss@lists.ubuntu.com>\n" +
        "Architecture: amd64\n" +
        "Version: 1:50.0-1ubuntu1\n" +
        "Description: GNOME desktop calculator\n" +
        " Calculator is an application that solves mathematical equations.\n" +
        " Version: not a field\n" +
        "\n" +
        "Package: libfoo-data\n" +
        "Status: install ok installed\n" +
        "Multi-Arch: same\n" +
        "Architecture: amd64\n" +
        "Version: 2.1\n" +
        "Maintainer: Foo Team\n" +
        "\n" +
        "Package: removed-app\n" +
        "Status: deinstall ok config-files\n" +
        "Architecture: amd64\n" +
        "Version: 1.0\n";

    private readonly string info;
    private readonly string root = Directory.CreateTempSubdirectory("taskmon-dpkg-").FullName;
    private readonly string status;

    public DpkgDatabaseTests()
    {
        info   = Directory.CreateDirectory(Path.Combine(root, "info")).FullName;
        status = Path.Combine(root, "status");

        File.WriteAllText(status, Status);
        File.WriteAllLines(Path.Combine(info, "gnome-calculator.list"), [
            "/.", "/usr", "/usr/bin/gnome-calculator", "/usr/share/applications/org.gnome.Calculator.desktop",
            "/usr/share/gnome-shell/search-providers/org.gnome.Calculator-search-provider.ini"
        ]);
        File.WriteAllLines(Path.Combine(info, "libfoo-data:amd64.list"), ["/usr/share/ubuntu/applications/foo.desktop"]);
        File.WriteAllLines(Path.Combine(info, "removed-app.list"), ["/usr/share/applications/removed.desktop"]);

        File.SetLastWriteTime(Path.Combine(info, "gnome-calculator.list"), new DateTime(
            2026,
            8,
            26,
            15,
            34,
            0));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void FindOwners_Describes_Each_Launchers_Package()
    {
        DpkgDatabase database = new(status, info);
        List<string> notes    = [];

        Dictionary<string, PackageOwner> owners = database.FindOwners(
            ["/usr/share/applications/org.gnome.Calculator.desktop", "/usr/share/ubuntu/applications/foo.desktop", "/usr/share/applications/removed.desktop", "/home/alice/.local/share/applications/mine.desktop"],
            notes);

        Assert.Equal(2, owners.Count);

        Assert.Equal(
            new PackageOwner(
                "gnome-calculator",
                "dpkg",
                "50.0-1ubuntu1",
                "Ubuntu Developers",
                new DateTime(
                    2026,
                    8,
                    26,
                    15,
                    34,
                    0),
                3464,
                "apt remove gnome-calculator"),
            owners["/usr/share/applications/org.gnome.Calculator.desktop"]);

        // A Multi-Arch: same package's file list carries its architecture in its name.
        Assert.Equal(("libfoo-data", "Foo Team", null), (owners["/usr/share/ubuntu/applications/foo.desktop"].Name, owners["/usr/share/ubuntu/applications/foo.desktop"].Publisher, owners["/usr/share/ubuntu/applications/foo.desktop"].SizeKb));

        Assert.StartsWith("dpkg: 2 packages, 2 launchers indexed in ", Assert.Single(notes));
    }

    [Fact]
    public void FindOwners_Indexes_Again_Only_When_The_Status_File_Changes()
    {
        DpkgDatabase database = new(status, info);
        database.FindOwners([], []);

        List<string> unchanged = [];
        database.FindOwners(["/usr/share/applications/org.gnome.Calculator.desktop"], unchanged);
        Assert.Empty(unchanged);

        File.WriteAllLines(Path.Combine(info, "removed-app.list"), []);
        File.AppendAllText(status, "\nPackage: new-app\nStatus: install ok installed\nArchitecture: all\nVersion: 3\n");

        List<string> changed = [];
        database.FindOwners([], changed);
        Assert.StartsWith("dpkg: 3 packages, ", Assert.Single(changed));
    }

    [Fact]
    public void FindOwners_Is_Empty_Without_A_Status_File()
    {
        List<string> notes = [];

        Assert.Empty(new DpkgDatabase(Path.Combine(root, "missing"), info).FindOwners(["/usr/share/applications/org.gnome.Calculator.desktop"], notes));
        Assert.Empty(notes);
    }

    [Fact]
    public void LaunchersIn_Keeps_Desktop_Files_In_An_Applications_Folder() =>
        Assert.Equal(
            ["/usr/share/applications/a.desktop", "/usr/share/applications/kde4/b.desktop"],
            DpkgDatabase.LaunchersIn([
                "/usr/share/applications/a.desktop", "/usr/share/applications", "/usr/share/applications/kde4/b.desktop",
                "/etc/xdg/autostart/c.desktop", "/usr/share/applications/mimeinfo.cache"
            ]));

    [Fact]
    public void ParseStatus_Keeps_Installed_Packages_And_Skips_Continuation_Lines()
    {
        List<DpkgDatabase.Package> packages = DpkgDatabase.ParseStatus(Status);

        Assert.Equal(
            [
                new DpkgDatabase.Package(
                    "gnome-calculator",
                    "amd64",
                    "1:50.0-1ubuntu1",
                    "Ubuntu Developers <ubuntu-devel-discuss@lists.ubuntu.com>",
                    3464),
                new DpkgDatabase.Package(
                    "libfoo-data",
                    "amd64",
                    "2.1",
                    "Foo Team",
                    null)
            ],
            packages);
    }
}
#endif
