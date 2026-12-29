#if __LINUX__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Startup;
using Entry = global::Task.Monitor.System.Services.Startup.XdgAutostart.Entry;
using Folder = global::Task.Monitor.System.Services.Startup.XdgAutostart.Folder;
using Session = global::Task.Monitor.System.Services.Startup.XdgAutostart.Session;

namespace Task.Monitor.System.Services.Tests.Startup;

public sealed class XdgAutostartTests : IDisposable
{
    private static readonly Session gnome = new(["ubuntu", "GNOME"], UnderSystemd: true, SearchPath: null);
    private static readonly Session kde   = new(["KDE"], UnderSystemd: true, SearchPath: null);

    private readonly string root = Directory.CreateTempSubdirectory("taskmon-autostart-").FullName;

    private string Add(
        string folder,
        string fileName,
        string text)
    {
        string path = Path.Combine(root, folder, fileName);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);

        return path;
    }

    private string AddEntry(
        string folder,
        string fileName,
        string keys) =>
        Add(folder, fileName, "[Desktop Entry]\n" + keys + "Type=Application\nName=App\nExec=/usr/bin/true\n");

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static DesktopEntry EntryOf(string keys) =>
        DesktopEntry.Parse("app.desktop", "/etc/xdg/autostart/app.desktop", "[Desktop Entry]\n" + keys)!;

    private List<Entry> Find(Session session) =>
        XdgAutostart.Find(
            [new Folder(Path.Combine(root, "home"), StartupEntryScope.User), new Folder(Path.Combine(root, "etc"), StartupEntryScope.Machine)],
            session);

    [Fact]
    public void Find_Describes_A_System_Entry_The_User_Turned_Off_From_The_System_File()
    {
        string system = AddEntry("etc", "backup.desktop", "Name=Backup Monitor\n");
        string user   = Add("home", "backup.desktop", XdgAutostart.TurnOffFile);

        Entry entry = Assert.Single(Find(gnome));

        Assert.Equal(("backup.desktop", "Backup Monitor", user, system, true), (entry.Id, entry.Description.Get("Name"), entry.UserFile, entry.SystemFile, entry.TurnedOff));
    }

    [Fact]
    public void Find_Keeps_Only_Entries_For_This_Session()
    {
        AddEntry("etc", "everywhere.desktop", string.Empty);
        AddEntry("etc", "gnome-only.desktop", "OnlyShowIn=GNOME;Unity;\n");
        AddEntry("etc", "not-gnome.desktop", "NotShowIn=GNOME;\n");
        AddEntry("etc", "missing-tryexec.desktop", "TryExec=taskmon-no-such-program\n");
        AddEntry("etc", "systemd-skip.desktop", "X-systemd-skip=true\n");
        AddEntry("etc", "hidden-under-systemd.desktop", "X-GNOME-HiddenUnderSystemd=true\n");
        AddEntry("etc", "phase.desktop", "X-GNOME-Autostart-Phase=Initialization\n");
        Add("etc", "link.desktop", "[Desktop Entry]\nType=Link\nName=Link\nExec=/usr/bin/true\n");
        Add("etc", "no-exec.desktop", "[Desktop Entry]\nType=Application\nName=No Exec\n");
        AddEntry("etc/nested", "nested.desktop", string.Empty);

        Assert.Equal(["everywhere.desktop", "gnome-only.desktop"], Find(gnome).Select(entry => entry.Id));
        Assert.Equal(["everywhere.desktop", "not-gnome.desktop", "phase.desktop"], Find(kde).Select(entry => entry.Id));

        // Without systemd, gnome-session and other session managers start the entries systemd would
        // have started another way.
        Assert.Contains("systemd-skip.desktop", Find(gnome with { UnderSystemd = false }).Select(entry => entry.Id));
    }

    [Fact]
    public void Find_Lets_A_User_File_Replace_The_System_File_With_The_Same_Name()
    {
        string system = AddEntry("etc", "notifier.desktop", "Name=System Notifier\n");
        string user   = AddEntry("home", "notifier.desktop", "Name=My Notifier\nHidden=false\n");

        Entry entry = Assert.Single(Find(gnome));

        Assert.Equal(("My Notifier", user, system, false), (entry.Description.Get("Name"), entry.UserFile, entry.SystemFile, entry.TurnedOff));
    }

    [Fact]
    public void Find_Lists_The_Users_Own_Entry_Without_A_System_File()
    {
        string user = AddEntry("home", "mine.desktop", "Hidden=true\n");

        Entry entry = Assert.Single(Find(gnome));

        Assert.Equal((user, null, true), (entry.UserFile, entry.SystemFile, entry.TurnedOff));
    }

    [Fact]
    public void Find_Skips_An_Override_For_A_System_Entry_That_Is_Gone()
    {
        Add("home", "gone.desktop", XdgAutostart.TurnOffFile);

        Assert.Empty(Find(gnome));
    }

    [Fact]
    public void Folders_Put_The_Users_Folder_First_And_Default_To_Etc_Xdg()
    {
        Assert.Equal(
            [new Folder("/home/alice/.config/autostart", StartupEntryScope.User), new Folder("/etc/xdg/autostart", StartupEntryScope.Machine)],
            XdgAutostart.Folders("/home/alice", configHome: null, configDirs: null));

        Assert.Equal(
            ["/cfg/autostart", "/etc/xdg/xdg-ubuntu/autostart", "/etc/xdg/autostart"],
            XdgAutostart.Folders("/home/alice", "/cfg", "/etc/xdg/xdg-ubuntu:relative:/etc/xdg/:/etc/xdg").Select(folder => folder.Path));
    }

    [Fact]
    public void IsEmpty_Is_True_For_A_File_With_No_Keys_Left()
    {
        Assert.True(XdgAutostart.IsEmpty("[Desktop Entry]\n# turned off by taskmon\n\n"));
        Assert.False(XdgAutostart.IsEmpty("[Desktop Entry]\nName=App\n"));
    }

    [Fact]
    public void IsForDesktop_Keeps_Every_Entry_When_The_Desktop_Is_Not_Known() =>
        Assert.True(XdgAutostart.IsForDesktop(EntryOf("OnlyShowIn=KDE;\n"), []));

    [Theory]
    [InlineData("", true)]
    [InlineData("OnlyShowIn=GNOME;\n", true)]
    [InlineData("OnlyShowIn=KDE;\n", false)]
    [InlineData("NotShowIn=GNOME;\n", false)]
    [InlineData("NotShowIn=KDE;\n", true)]
    // The first of the session's desktops that a list names decides: ubuntu comes before GNOME.
    [InlineData("OnlyShowIn=ubuntu;\nNotShowIn=GNOME;\n", true)]
    [InlineData("OnlyShowIn=GNOME;\nNotShowIn=ubuntu;\n", false)]
    public void IsForDesktop_Reads_The_Lists_As_GLib_Does(string keys, bool expected) =>
        Assert.Equal(expected, XdgAutostart.IsForDesktop(EntryOf(keys), ["ubuntu", "GNOME"]));

    [Theory]
    [InlineData("Hidden=true\n", true, true)]
    [InlineData("Hidden=false\n", false, false)]
    [InlineData("X-GNOME-Autostart-enabled=false\n", true, false)]
    [InlineData("X-GNOME-Autostart-enabled=true\n", false, false)]
    public void IsTurnedOff_Honours_The_Gnome_Key_Only_On_Gnome(string keys, bool onGnome, bool onKde)
    {
        Assert.Equal(onGnome, XdgAutostart.IsTurnedOff(EntryOf(keys), gnome.Desktops));
        Assert.Equal(onKde, XdgAutostart.IsTurnedOff(EntryOf(keys), kde.Desktops));
    }

    [Fact]
    public void WithHidden_Adds_The_Group_To_A_File_Without_One() =>
        Assert.Equal("[Desktop Entry]\nHidden=true\nName=App\n", XdgAutostart.WithHidden("Name=App\n"));

    [Fact]
    public void WithHidden_Puts_Hidden_True_In_The_Desktop_Entry_Group_Only() =>
        Assert.Equal(
            "# comment\n[Desktop Entry]\nHidden=true\nName=App\nExec=app\n\n[Desktop Action new]\nHidden=false\nExec=app --new\n",
            XdgAutostart.WithHidden("# comment\n[Desktop Entry]\nName=App\nHidden = false\nExec=app\n\n[Desktop Action new]\nHidden=false\nExec=app --new\n"));

    [Fact]
    public void WithoutTurnOff_Takes_Out_Hidden_And_A_False_Gnome_Key() =>
        Assert.Equal(
            "[Desktop Entry]\nName=App\nX-GNOME-Autostart-enabled=true\n[Desktop Action new]\nHidden=true\n",
            XdgAutostart.WithoutTurnOff(
                "[Desktop Entry]\nHidden=true\nName=App\nX-GNOME-Autostart-enabled=true\nX-GNOME-Autostart-enabled=false\n[Desktop Action new]\nHidden=true\n"));
}
#endif
