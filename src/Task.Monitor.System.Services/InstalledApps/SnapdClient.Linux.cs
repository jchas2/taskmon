#if __LINUX__
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Task.Monitor.System.Services.InstalledApps;

internal static class SnapdClient
{
    internal const string SocketPath = "/run/snapd.socket";

    private const int    MaxFractionDigits = 7;
    private const int    TimeoutMs         = 3000;
    private const string SnapsRequest      = "GET /v2/snaps HTTP/1.0\r\nHost: localhost\r\n\r\n";

    public static Dictionary<string, PackageOwner>? GetSnaps(out string? error, string socketPath = SocketPath)
    {
        if (!File.Exists(socketPath)) {
            error = "no snapd socket";
            return null;
        }

        try {
            string? body = ReadBody(Request(socketPath, SnapsRequest), out error);

            return body is null
                ? null
                : ParseSnaps(body);
        }
        catch (Exception ex) when (ex is SocketException or IOException or JsonException or InvalidOperationException) {
            error = ex.Message;
            return null;
        }
    }

    internal static DateTime? ParseDate(string? text)
    {
        if (string.IsNullOrEmpty(text)) {
            return null;
        }

        // snapd writes nanoseconds (2026-12-20T20:21:56.528617557+10:00); .NET reads at most 7 digits.
        int dot = text.IndexOf('.');

        if (dot > 0) {
            int end = dot + 1;

            while (end < text.Length && char.IsAsciiDigit(text[end])) {
                end++;
            }

            if (end - dot - 1 > MaxFractionDigits) {
                text = text[..(dot + 1 + MaxFractionDigits)] + text[end..];
            }
        }

        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out DateTimeOffset date)
            ? date.LocalDateTime
            : null;
    }

    internal static Dictionary<string, PackageOwner> ParseSnaps(string json)
    {
        Dictionary<string, PackageOwner> snaps = new(StringComparer.Ordinal);
        using JsonDocument document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("result", out JsonElement result) || result.ValueKind != JsonValueKind.Array) {
            return snaps;
        }

        foreach (JsonElement snap in result.EnumerateArray()) {
            if (Text(snap, "name") is not { } name) {
                continue;
            }

            string? publisher = snap.TryGetProperty("publisher", out JsonElement account) ? Text(account, "display-name") : null;

            snaps.TryAdd(name, new PackageOwner(
                Name:             name,
                Manager:          "snap",
                Version:          Text(snap, "version"),
                Publisher:        publisher,
                InstallDate:      ParseDate(Text(snap, "install-date")),
                SizeKb:           PackageOwner.KbFromBytes(snap.TryGetProperty("installed-size", out JsonElement size) && size.TryGetInt64(out long bytes) ? bytes : null),
                UninstallCommand: $"snap remove {name}",
                Location:         $"/snap/{name}/current"));
        }

        return snaps;
    }

    internal static string? ReadBody(string response, out string? error)
    {
        int headerEnd = response.IndexOf("\r\n\r\n", StringComparison.Ordinal);

        if (headerEnd < 0) {
            error = "incomplete response";
            return null;
        }

        string statusLine = response[..response.IndexOf("\r\n", StringComparison.Ordinal)];

        if (statusLine.Split(' ') is not [_, "200", ..]) {
            error = statusLine;
            return null;
        }

        error = null;
        return response[(headerEnd + 4)..];
    }

    private static string Request(string socketPath, string request)
    {
        // snapd's REST API on its local socket (does not require elevated permissions to read).
        // An HTTP/1.0 request is answered with the whole body and the connection closed.
        using Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) {
            ReceiveTimeout = TimeoutMs,
            SendTimeout    = TimeoutMs
        };

        socket.Connect(new UnixDomainSocketEndPoint(socketPath));
        socket.Send(Encoding.ASCII.GetBytes(request));

        using MemoryStream response = new();
        byte[]             buffer   = new byte[16384];
        int                read;

        while ((read = socket.Receive(buffer)) > 0) {
            response.Write(buffer, 0, read);
        }

        return Encoding.UTF8.GetString(response.GetBuffer(), 0, (int)response.Length);
    }

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;
}
#endif
