#if __LINUX__
using System.Net.Sockets;
using System.Text;
using Task.Monitor.System.Services.InstalledApps;

namespace Task.Monitor.System.Services.Tests.InstalledApps;

public sealed class SnapdClientTests : IDisposable
{
    private const string Snaps = """
        {"type":"sync","status-code":200,"status":"OK","result":[
          {"name":"firefox","version":"154.0-1","installed-size":272957440,"install-date":"2026-08-26T15:34:43+10:00",
           "publisher":{"id":"OgeoZuqQpVvSr9eGKJdNof5NUxWzRjHo","username":"mozilla","display-name":"Mozilla","validation":"verified"},"type":"app"},
          {"name":"ghostty","version":"v1.4.0","installed-size":119316480,"install-date":"2026-12-20T11:29:32.299230222+10:00","type":"app"},
          {"version":"no name"}
        ]}
        """;

    private readonly string folder = Directory.CreateTempSubdirectory("taskmon-snapd-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void GetSnaps_Asks_Snapd_Over_Its_Socket()
    {
        string socketPath = Path.Combine(folder, "snapd.socket");
        string request    = string.Empty;

        using Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(socketPath));
        listener.Listen(1);

        Thread server = new(() => {
            using Socket client = listener.Accept();
            byte[]       buffer = new byte[4096];
            int          read   = client.Receive(buffer);

            request = Encoding.ASCII.GetString(buffer, 0, read);
            client.Send(Encoding.UTF8.GetBytes("HTTP/1.0 200 OK\r\nContent-Type: application/json\r\n\r\n" + Snaps));
        });

        server.Start();

        Dictionary<string, PackageOwner>? snaps = SnapdClient.GetSnaps(out string? error, socketPath);
        server.Join();

        Assert.StartsWith("GET /v2/snaps HTTP/1.0\r\n", request);
        Assert.Null(error);
        Assert.Equal(["firefox", "ghostty"], snaps!.Keys);
    }

    [Fact]
    public void GetSnaps_Is_Null_Without_Snapd()
    {
        Assert.Null(SnapdClient.GetSnaps(out string? error, Path.Combine(folder, "missing.socket")));
        Assert.Equal("no snapd socket", error);
    }

    [SkippableFact]
    public void GetSnaps_Lists_This_Machines_Snaps()
    {
        Skip.IfNot(File.Exists(SnapdClient.SocketPath), "snapd isn't installed");

        Dictionary<string, PackageOwner>? snaps = SnapdClient.GetSnaps(out string? error);

        Assert.True(snaps is not null, error);
        Assert.All(snaps.Values, snap => Assert.Equal("snap", snap.Manager));
    }

    [Theory]
    [InlineData("")]
    [InlineData("yesterday")]
    [InlineData(null)]
    public void ParseDate_Is_Null_For_Anything_Else(string? text) => Assert.Null(SnapdClient.ParseDate(text));

    [Theory]
    [InlineData("2026-12-20T11:29:32.299230222+10:00", "2026-12-20T01:29:32.2992302Z")]
    [InlineData("2026-12-20T11:29:32.2992302+10:00", "2026-12-20T01:29:32.2992302Z")]
    [InlineData("2026-08-26T15:34:43+10:00", "2026-08-26T05:34:43Z")]
    public void ParseDate_Reads_Snapds_Nanoseconds(string text, string utc) =>
        Assert.Equal(DateTime.Parse(utc, null, global::System.Globalization.DateTimeStyles.RoundtripKind).ToLocalTime(), SnapdClient.ParseDate(text));

    [Fact]
    public void ParseSnaps_Describes_Each_Snap()
    {
        Dictionary<string, PackageOwner> snaps = SnapdClient.ParseSnaps(Snaps);

        Assert.Equal(
            new PackageOwner(
                "firefox",
                "snap",
                "154.0-1",
                "Mozilla",
                SnapdClient.ParseDate("2026-08-26T15:34:43+10:00"),
                266560,
                "snap remove firefox",
                InstalledAppScope.Machine,
                "/snap/firefox/current"),
            snaps["firefox"]);

        Assert.Null(snaps["ghostty"].Publisher);
    }

    [Fact]
    public void ParseSnaps_Is_Empty_Without_A_Result_List() =>
        Assert.Empty(SnapdClient.ParseSnaps("""{"type":"error","result":{"message":"access denied"}}"""));

    [Fact]
    public void ReadBody_Takes_The_Body_Of_A_Successful_Response()
    {
        Assert.Equal("{}", SnapdClient.ReadBody("HTTP/1.0 200 OK\r\nContent-Type: application/json\r\n\r\n{}", out string? error));
        Assert.Null(error);

        Assert.Null(SnapdClient.ReadBody("HTTP/1.0 403 Forbidden\r\n\r\n{}", out error));
        Assert.Equal("HTTP/1.0 403 Forbidden", error);

        Assert.Null(SnapdClient.ReadBody("HTTP/1.0 200 OK\r\n", out error));
        Assert.Equal("incomplete response", error);
    }
}
#endif
