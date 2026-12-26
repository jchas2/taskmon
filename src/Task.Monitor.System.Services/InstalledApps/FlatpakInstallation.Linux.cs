#if __LINUX__
using System.Xml;

namespace Task.Monitor.System.Services.InstalledApps;

// A Flatpak installation: the system one in /var/lib/flatpak or a user's in
// ~/.local/share/flatpak. 
internal static class FlatpakInstallation
{
    private static readonly XmlReaderSettings xmlSettings = new() {
        DtdProcessing    = DtdProcessing.Ignore,
        IgnoreComments   = true,
        IgnoreWhitespace = true,
        XmlResolver      = null
    };

    public static PackageOwner? Find(
        string            root,
        string            appId,
        InstalledAppScope scope)
    {
        string deployment = Path.Combine(
            root,
            "app",
            appId,
            "current",
            "active");

        if (!Directory.Exists(deployment)) {
            return null;
        }

        (string? version, string? developer) = ReadMetainfo(deployment, appId);

        // Flatpak writes the deploy file when it deploys a commit, at install and at each update.
        string   deployFile  = Path.Combine(deployment, "deploy");
        DateTime installDate = File.Exists(deployFile) ? File.GetLastWriteTime(deployFile) : Directory.GetLastWriteTime(deployment);

        return new PackageOwner(
            Name:             appId,
            Manager:          "Flatpak",
            Version:          version,
            Publisher:        developer,
            InstallDate:      installDate,
            SizeKb:           null,
            UninstallCommand: scope == InstalledAppScope.User ? $"flatpak uninstall --user {appId}" : $"flatpak uninstall {appId}",
            Scope:            scope,
            Location:         deployment);
    }

    private static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    internal static (string? Version, string? Developer) ParseMetainfo(TextReader text)
    {
        string? version          = null;
        string? developer        = null;
        string? developerName    = null;
        bool    inReleases       = false;
        bool    inDeveloper      = false;
        bool    readingDeveloper = false;
        bool    readingName      = false;

        using XmlReader reader = XmlReader.Create(text, xmlSettings);

        while (reader.Read()) {
            switch (reader.NodeType) {
                case XmlNodeType.Element:
                    bool translated = reader.GetAttribute("xml:lang") is not null;
                    bool hasContent = !reader.IsEmptyElement;

                    switch (reader.Name) {
                        case "releases":
                            inReleases = hasContent;
                            break;

                        case "release" when inReleases:
                            version ??= reader.GetAttribute("version");
                            break;

                        case "developer":
                            inDeveloper = hasContent;
                            break;

                        case "name" when inDeveloper && !translated:
                            readingDeveloper = hasContent && developer is null;
                            break;

                        case "developer_name" when !translated:
                            readingName = hasContent && developerName is null;
                            break;
                    }

                    break;

                case XmlNodeType.Text or XmlNodeType.CDATA:
                    if (readingDeveloper) {
                        developer = reader.Value.Trim();
                    }
                    else if (readingName) {
                        developerName = reader.Value.Trim();
                    }

                    break;

                case XmlNodeType.EndElement:
                    readingDeveloper = false;
                    readingName      = false;
                    inReleases      &= reader.Name != "releases";
                    inDeveloper     &= reader.Name != "developer";
                    break;
            }
        }

        return (version, NullIfEmpty(developer) ?? NullIfEmpty(developerName));
    }

    private static (string? Version, string? Developer) ReadMetainfo(string deployment, string appId)
    {
        string share = Path.Combine(deployment, "files", "share");

        string[] candidates = [
            Path.Combine(share, "metainfo", appId + ".metainfo.xml"),
            Path.Combine(share, "metainfo", appId + ".appdata.xml"),
            Path.Combine(share, "appdata", appId + ".appdata.xml")
        ];

        foreach (string candidate in candidates.Where(File.Exists)) {
            try {
                using StreamReader text = new(candidate);
                return ParseMetainfo(text);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException) {
                return (null, null);
            }
        }

        return (null, null);
    }
}
#endif
