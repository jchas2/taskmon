#if __LINUX__
using System.Runtime.Versioning;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.InstalledApps;
using Task.Monitor.Tests.Common;
using Folder = global::Task.Monitor.System.Services.InstalledApps.DesktopApplications.Folder;
using Launcher = global::Task.Monitor.System.Services.InstalledApps.DesktopApplications.Launcher;
using Source = global::Task.Monitor.System.Services.InstalledApps.DesktopApplications.Source;

namespace Task.Monitor.System.Services.Tests.InstalledApps;

public sealed partial class InstalledAppsServiceTests
{
    private static readonly Folder systemFolder = new("/usr/share/applications", Source.Package, InstalledAppScope.Machine);
    private static readonly Folder userFolder   = new("/home/alice/.local/share/applications", Source.Package, InstalledAppScope.User);

    [Fact]
    public void InstalledApp_Canary_Test() =>
        Assert.Equal(11, CanaryTestHelper.GetPropertyCount<InstalledApp>());

    [Fact]
    [SupportedOSPlatform("linux")]
    public void BuildApp_Describes_An_AppImage_By_Its_File()
    {
        string folder = Directory.CreateTempSubdirectory("taskmon-appimage-").FullName;

        try {
            string image = Path.Combine(folder, "Tool-1.2-x86_64.AppImage");
            File.WriteAllBytes(image, new byte[5000]);
            File.SetUnixFileMode(image, UnixFileMode.UserRead | UnixFileMode.UserExecute);

            File.SetLastWriteTime(image, new DateTime(
                2026,
                11,
                2,
                8,
                0,
                0));

            InstalledApp app = new InstalledAppsService().BuildApp(
                LauncherFor("appimagekit-tool.desktop", $"Name=Tool\nExec=\"{image}\" %F\nX-AppImage-Version=1.2\n", userFolder),
                owner: null,
                [],
                searchPath: null);

            Assert.Equal((image, (long?)5, "1.2", (DateTime?)new DateTime(
                2026,
                11,
                2,
                8,
                0,
                0)), (app.InstallLocation, app.EstimatedSizeKb, app.Version, app.InstallDate));

            Assert.Equal(InstalledAppScope.User, app.Scope);
            Assert.Null(app.Package);
        }
        finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void BuildApp_Describes_An_App_By_Its_Package()
    {
        PackageOwner owner = new(
            "gnome-calculator",
            "dpkg",
            "50.0-1ubuntu1",
            "Ubuntu Developers",
            new DateTime(2026, 8, 26),
            3464,
            "apt remove gnome-calculator");

        InstalledApp app = new InstalledAppsService().BuildApp(
            LauncherFor("org.gnome.Calculator.desktop", "Name=Calculator\nName[de]=Rechner\nExec=/bin/sh %U\n", userFolder),
            owner,
            ["de"],
            searchPath: null);

        Assert.Equal("Rechner", app.Name);
        Assert.Equal(("50.0-1ubuntu1", "Ubuntu Developers", (DateTime?)new DateTime(2026, 8, 26)), (app.Version, app.Publisher, app.InstallDate));
        Assert.Equal(("/bin/sh", (long?)3464, false), (app.InstallLocation, app.EstimatedSizeKb, app.SizePending));
        Assert.Equal("apt remove gnome-calculator", app.UninstallCommand);

        // A user's copy of a package's launcher is still the package's app, installed for everyone.
        Assert.Equal(InstalledAppScope.Machine, app.Scope);
        Assert.Equal("/home/alice/.local/share/applications/org.gnome.Calculator.desktop", app.Origin);
        Assert.Equal("gnome-calculator (dpkg)", app.Package);
    }

    [Fact]
    public void BuildApp_Leaves_A_Flatpaks_Size_To_Be_Measured()
    {
        PackageOwner owner = new(
            "org.gimp.GIMP",
            "Flatpak",
            "3.0.4",
            "The GIMP Team",
            null,
            null,
            "flatpak uninstall --user org.gimp.GIMP",
            InstalledAppScope.User,
            "/home/alice/.local/share/flatpak/app/org.gimp.GIMP/current/active");

        InstalledApp app = new InstalledAppsService().BuildApp(
            LauncherFor("org.gimp.GIMP.desktop", "Name=GIMP\nExec=/usr/bin/flatpak run org.gimp.GIMP\n", systemFolder),
            owner,
            [],
            searchPath: null);

        Assert.True(app.SizePending);
        Assert.Equal((owner.Location, InstalledAppScope.User, "org.gimp.GIMP (Flatpak)"), (app.InstallLocation, app.Scope, app.Package));
    }

    [Fact]
    public void BuildApp_Lists_A_Launcher_No_Package_Owns_By_Its_Program()
    {
        InstalledApp app = new InstalledAppsService().BuildApp(
            LauncherFor("mine.desktop", "Name=  My Script  \nExec=sh -c 'echo hi'\n", userFolder),
            owner: null,
            [],
            searchPath: "/bin");

        Assert.Equal(("My Script", "/bin/sh", InstalledAppScope.User), (app.Name, app.InstallLocation, app.Scope));
        Assert.Null(app.Version);
        Assert.Null(app.EstimatedSizeKb);
        Assert.False(app.SizePending);
    }

    private static Launcher LauncherFor(
        string id,
        string keys,
        Folder folder)
    {
        string path = Path.Combine(folder.Path, id);

        return new Launcher(DesktopEntry.Parse(id, path, "[Desktop Entry]\nType=Application\n" + keys)!, folder, [path]);
    }

    private static HashSet<string> ListDpkgLaunchers() =>
        Directory.EnumerateFiles(DpkgDatabase.InfoFolder, "*.list")
            .SelectMany(File.ReadLines)
            .Where(file => file.StartsWith(systemFolder.Path + "/", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

    [SkippableFact]
    public void Should_Find_This_Machines_Launchers()
    {
        List<Launcher> launchers = DesktopApplications.Find([systemFolder], Environment.GetEnvironmentVariable("PATH"));
        bool           usesDpkg  = File.Exists(DpkgDatabase.StatusPath);

        Skip.If(launchers.Count == 0, $"no desktop apps in {systemFolder.Path}");
        Skip.If(usesDpkg && !ListDpkgLaunchers().Overlaps(launchers.SelectMany(launcher => launcher.Paths)), "no desktop app from a dpkg package");

        List<InstalledApp>? apps = RunUntil(apps => apps.Count > 0, TimeSpan.FromSeconds(30));

        Assert.NotNull(apps);
        Assert.NotEmpty(apps);
        Assert.All(apps, app => Assert.EndsWith(".desktop", app.Origin));

        if (usesDpkg) {
            Assert.Contains(apps, app => app is { Package: not null, Version: not null, EstimatedSizeKb: > 0, InstallDate: not null } && app.Package.EndsWith(" (dpkg)", StringComparison.Ordinal));
        }
    }
}
#endif
