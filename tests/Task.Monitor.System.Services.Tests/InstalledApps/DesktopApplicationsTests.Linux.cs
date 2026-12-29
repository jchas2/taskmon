#if __LINUX__
using Task.Monitor.System.Services.InstalledApps;
using Folder = global::Task.Monitor.System.Services.InstalledApps.DesktopApplications.Folder;
using Launcher = global::Task.Monitor.System.Services.InstalledApps.DesktopApplications.Launcher;
using Source = global::Task.Monitor.System.Services.InstalledApps.DesktopApplications.Source;

namespace Task.Monitor.System.Services.Tests.InstalledApps;

public sealed class DesktopApplicationsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("taskmon-launchers-").FullName;

    private string AddLauncher(
        string folder,
        string relativePath,
        string keys)
    {
        string path = Path.Combine(root, folder, relativePath);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "[Desktop Entry]\nType=Application\n" + keys);

        return path;
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private List<Launcher> Find(params Folder[] folders) => DesktopApplications.Find(folders, searchPath: null);

    [Fact]
    public void Find_Keeps_A_Snap_Or_Flatpak_Apart_From_A_Package_With_The_Same_Id()
    {
        AddLauncher("usr", "org.gnome.Calculator.desktop", "Name=Calculator\n");
        AddLauncher("flatpak", "org.gnome.Calculator.desktop", "Name=Calculator\nX-Flatpak=org.gnome.Calculator\n");

        List<Launcher> launchers = Find(
            Package("usr"),
            new Folder(
                Path.Combine(root, "flatpak"),
                Source.Flatpak,
                InstalledAppScope.Machine,
                "/var/lib/flatpak"));

        Assert.Equal([Source.Package, Source.Flatpak], launchers.Select(launcher => launcher.Folder.Source));
    }

    [Fact]
    public void Find_Lets_A_Hidden_Copy_Hide_The_App_It_Replaces()
    {
        AddLauncher("home", "org.gnome.Yelp.desktop", "Name=Help\nNoDisplay=true\n");
        AddLauncher("usr", "org.gnome.Yelp.desktop", "Name=Help\n");

        Assert.Empty(Find(Package("home", InstalledAppScope.User), Package("usr")));
    }

    [Fact]
    public void Find_Lets_The_First_Launcher_With_An_Id_Win_And_Remembers_The_Ones_It_Replaced()
    {
        string user   = AddLauncher("home", "org.gnome.TextEditor.desktop", "Name=My Editor\n");
        string system = AddLauncher("usr", "org.gnome.TextEditor.desktop", "Name=Text Editor\n");

        Launcher launcher = Assert.Single(Find(Package("home", InstalledAppScope.User), Package("usr")));

        Assert.Equal("My Editor", launcher.Entry.Get("Name"));
        Assert.Equal(InstalledAppScope.User, launcher.Folder.Scope);
        Assert.Equal([user, system], launcher.Paths);
    }

    [Fact]
    public void Find_Names_A_Launcher_In_A_Subfolder_By_Its_Path()
    {
        AddLauncher("usr", Path.Combine("kde4", "kate.desktop"), "Name=Kate\n");

        Assert.Equal("kde4-kate.desktop", Assert.Single(Find(Package("usr"))).Entry.Id);
    }

    [Fact]
    public void Find_Skips_Launchers_A_Menu_Would_Not_Show()
    {
        AddLauncher("usr", "shown.desktop", "Name=Shown\nTryExec=/bin/sh\n");
        AddLauncher("usr", "helper.desktop", "Name=URL Handler\nNoDisplay=true\n");
        AddLauncher("usr", "deleted.desktop", "Name=Deleted\nHidden=true\n");
        AddLauncher("usr", "removed.desktop", "Name=Removed\nTryExec=taskmon-no-such-program\n");
        AddLauncher("usr", "unnamed.desktop", "Exec=/bin/true\n");
        File.WriteAllText(Path.Combine(root, "usr", "link.desktop"), "[Desktop Entry]\nType=Link\nName=Link\nURL=https://example.com\n");
        File.WriteAllText(Path.Combine(root, "usr", "mimeinfo.cache"), "[MIME Cache]\n");

        Assert.Equal(["Shown"], Find(Package("usr")).Select(launcher => launcher.Entry.Get("Name")));
    }

    [Fact]
    public void Folders_Add_The_Flatpak_And_Snap_Folders_That_Sudo_Leaves_Out()
    {
        List<Folder> folders = DesktopApplications.Folders("/home/alice", dataHome: null, dataDirs: null);

        Assert.Equal(
            [
                new Folder("/home/alice/.local/share/applications", Source.Package, InstalledAppScope.User),
                new Folder("/usr/local/share/applications", Source.Package, InstalledAppScope.Machine),
                new Folder("/usr/share/applications", Source.Package, InstalledAppScope.Machine),
                new Folder(
                    "/home/alice/.local/share/flatpak/exports/share/applications",
                    Source.Flatpak,
                    InstalledAppScope.User,
                    "/home/alice/.local/share/flatpak"),
                new Folder(
                    "/var/lib/flatpak/exports/share/applications",
                    Source.Flatpak,
                    InstalledAppScope.Machine,
                    "/var/lib/flatpak"),
                new Folder("/var/lib/snapd/desktop/applications", Source.Snap, InstalledAppScope.Machine)
            ],
            folders);
    }

    [Fact]
    public void Folders_Follow_The_Session_Order_Once_Each()
    {
        List<Folder> folders = DesktopApplications.Folders(
            "/home/alice",
            dataHome: "/home/alice/data",
            dataDirs: "/home/alice/.local/share/flatpak/exports/share:/var/lib/flatpak/exports/share/:/usr/share/ubuntu:relative:/usr/share/:/var/lib/snapd/desktop");

        Assert.Equal(
            [
                "/home/alice/data/applications",
                "/home/alice/.local/share/flatpak/exports/share/applications",
                "/var/lib/flatpak/exports/share/applications",
                "/usr/share/ubuntu/applications",
                "/usr/share/applications",
                "/var/lib/snapd/desktop/applications"
            ],
            folders.Select(folder => folder.Path));

        Assert.Equal(InstalledAppScope.User, folders[0].Scope);
    }

    private Folder Package(string folder, InstalledAppScope scope = InstalledAppScope.Machine) =>
        new(Path.Combine(root, folder), Source.Package, scope);
}
#endif
