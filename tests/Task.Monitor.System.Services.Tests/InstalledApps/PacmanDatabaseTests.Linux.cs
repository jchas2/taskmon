#if __LINUX__
using Task.Monitor.System.Services.InstalledApps;

namespace Task.Monitor.System.Services.Tests.InstalledApps;

public sealed class PacmanDatabaseTests : IDisposable
{
    private const string Desc =
        "%NAME%\ngnome-calculator\n\n" +
        "%VERSION%\n1:47.1-1\n\n" +
        "%DESC%\nGNOME Scientific calculator\n\n" +
        "%PACKAGER%\nJan Alexander Steffens (heftig) <heftig@archlinux.org>\n\n" +
        "%INSTALLDATE%\n1735000000\n\n" +
        "%SIZE%\n9437184\n\n" +
        "%DEPENDS%\ngtk4\nlibadwaita\n\n";

    private readonly string local = Directory.CreateTempSubdirectory("taskmon-pacman-").FullName;

    public void Dispose() => Directory.Delete(local, recursive: true);

    [Fact]
    public void FindOwners_Describes_The_Package_That_Lists_A_Launcher()
    {
        string package = Directory.CreateDirectory(Path.Combine(local, "gnome-calculator-1:47.1-1")).FullName;
        File.WriteAllText(Path.Combine(package, "desc"), Desc);
        File.WriteAllText(Path.Combine(package, "files"), "%FILES%\nusr/\nusr/bin/gnome-calculator\nusr/share/applications/org.gnome.Calculator.desktop\n\n%BACKUP%\n");

        string library = Directory.CreateDirectory(Path.Combine(local, "gtk4-4.16-1")).FullName;
        File.WriteAllText(Path.Combine(library, "desc"), "%NAME%\ngtk4\n");
        File.WriteAllText(Path.Combine(library, "files"), "%FILES%\nusr/lib/libgtk-4.so\n");

        PacmanDatabase database = new(PackagedFiles.Launchers, local);
        List<string>   notes    = [];

        Dictionary<string, PackageOwner> owners = database.FindOwners(["/usr/share/applications/org.gnome.Calculator.desktop", "/usr/share/applications/other.desktop"], notes);

        Assert.Equal(["/usr/share/applications/org.gnome.Calculator.desktop"], owners.Keys);
        Assert.Equal("gnome-calculator", owners.Values.Single().Name);
        Assert.StartsWith("pacman: 2 packages, 1 launchers indexed in ", Assert.Single(notes));

        List<string> unchanged = [];
        database.FindOwners([], unchanged);
        Assert.Empty(unchanged);
    }

    [Fact]
    public void FindOwners_Is_Empty_Without_A_Database()
    {
        List<string> notes = [];

        Assert.Empty(new PacmanDatabase(PackagedFiles.Launchers, Path.Combine(local, "missing")).FindOwners(["/usr/share/applications/a.desktop"], notes));
        Assert.Empty(notes);
    }

    [Fact]
    public void ParseSections_Reads_Each_Section_Values()
    {
        Dictionary<string, List<string>> sections = PacmanDatabase.ParseSections(Desc);

        Assert.Equal(["gtk4", "libadwaita"], sections["DEPENDS"]);
        Assert.Equal(["gnome-calculator"], sections["NAME"]);
    }

    [Fact]
    public void ToOwner_Takes_The_Packages_Details()
    {
        Assert.Equal(
            new PackageOwner(
                "gnome-calculator",
                "pacman",
                "47.1-1",
                "Jan Alexander Steffens (heftig)",
                DateTimeOffset.FromUnixTimeSeconds(1735000000).LocalDateTime,
                9216,
                "pacman -R gnome-calculator"),
            PacmanDatabase.ToOwner(PacmanDatabase.ParseSections(Desc)));

        // makepkg's default packager means nobody set one.
        Assert.Null(PacmanDatabase.ToOwner(PacmanDatabase.ParseSections("%NAME%\nmine\n\n%PACKAGER%\nUnknown Packager\n"))!.Publisher);
        Assert.Null(PacmanDatabase.ToOwner(PacmanDatabase.ParseSections("%VERSION%\n1.0\n")));
    }
}
#endif
