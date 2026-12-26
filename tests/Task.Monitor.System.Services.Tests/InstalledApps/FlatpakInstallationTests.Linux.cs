#if __LINUX__
using Task.Monitor.System.Services.InstalledApps;

namespace Task.Monitor.System.Services.Tests.InstalledApps;

public sealed class FlatpakInstallationTests : IDisposable
{
    private const string AppId = "org.gimp.GIMP";

    private const string Metainfo = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!-- Copyright the GIMP team -->
        <component type="desktop-application">
          <id>org.gimp.GIMP</id>
          <name>GNU Image Manipulation Program</name>
          <developer id="org.gimp">
            <name xml:lang="de">Das GIMP-Team</name>
            <name>The GIMP Team</name>
          </developer>
          <developer_name>Old GIMP Name</developer_name>
          <releases>
            <release version="3.0.4" date="2026-05-17"/>
            <release version="3.0.2" date="2026-03-27">
              <description><p>Older</p></description>
            </release>
          </releases>
        </component>
        """;

    private readonly string root = Directory.CreateTempSubdirectory("taskmon-flatpak-").FullName;

    // Lays out a deployment as Flatpak does: current and active are links to the branch and commit.
    private string Deploy(string? metainfo)
    {
        string app    = Path.Combine(root, "app", AppId);

        string commit = Directory.CreateDirectory(Path.Combine(
            app,
            "x86_64",
            "stable",
            "4a6b0c")).FullName;

        Directory.CreateSymbolicLink(Path.Combine(app, "current"), Path.Combine("x86_64", "stable"));

        Directory.CreateSymbolicLink(Path.Combine(
            app,
            "x86_64",
            "stable",
            "active"), "4a6b0c");

        File.WriteAllText(Path.Combine(commit, "deploy"), "");

        File.SetLastWriteTime(Path.Combine(commit, "deploy"), new DateTime(
            2026,
            6,
            1,
            9,
            30,
            0));

        if (metainfo is not null) {
            string share = Directory.CreateDirectory(Path.Combine(
                commit,
                "files",
                "share",
                "metainfo")).FullName;

            File.WriteAllText(Path.Combine(share, AppId + ".metainfo.xml"), metainfo);
        }

        return Path.Combine(app, "current", "active");
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void Find_Describes_An_Apps_Active_Deployment()
    {
        string deployment = Deploy(Metainfo);

        Assert.Equal(
            new PackageOwner(
                AppId,
                "Flatpak",
                "3.0.4",
                "The GIMP Team",
                new DateTime(
                    2026,
                    6,
                    1,
                    9,
                    30,
                    0),
                null,
                "flatpak uninstall --user org.gimp.GIMP",
                InstalledAppScope.User,
                deployment),
            FlatpakInstallation.Find(root, AppId, InstalledAppScope.User));
    }

    [Fact]
    public void Find_Is_Null_For_An_App_That_Is_Not_Deployed() =>
        Assert.Null(FlatpakInstallation.Find(root, AppId, InstalledAppScope.Machine));

    [Fact]
    public void Find_Lists_An_App_Without_Metainfo()
    {
        Deploy(metainfo: null);

        PackageOwner owner = FlatpakInstallation.Find(root, AppId, InstalledAppScope.Machine)!;

        Assert.Null(owner.Version);
        Assert.Equal("flatpak uninstall org.gimp.GIMP", owner.UninstallCommand);
    }

    [Fact]
    public void Find_Lists_An_App_With_Broken_Metainfo()
    {
        Deploy("<component><releases><release version=");

        Assert.Null(FlatpakInstallation.Find(root, AppId, InstalledAppScope.Machine)!.Version);
    }

    private static (string? Version, string? Developer) Parse(string xml) =>
        FlatpakInstallation.ParseMetainfo(new StringReader(xml));

    [Fact]
    public void ParseMetainfo_Falls_Back_To_The_Old_Developer_Name()
    {
        (string? version, string? developer) = Parse("""
            <component>
              <developer_name xml:lang="fr">L'équipe</developer_name>
              <developer_name><![CDATA[The Team & Friends]]></developer_name>
              <releases type="external"/>
            </component>
            """);

        Assert.Null(version);
        Assert.Equal("The Team & Friends", developer);
    }

    [Fact]
    public void ParseMetainfo_Reads_The_Newest_Release_And_The_Untranslated_Developer() =>
        Assert.Equal(("3.0.4", "The GIMP Team"), Parse(Metainfo));

    [Fact]
    public void ParseMetainfo_Skips_A_Name_Outside_The_Developer() =>
        Assert.Equal((null, null), Parse("<component><name>App</name><developer/><releases/></component>"));
}
#endif
