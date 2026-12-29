#if __LINUX__
namespace Task.Monitor.System.Services.InstalledApps;

internal sealed record PackageOwner(
    string            Name,
    string            Manager,
    string?           Version,
    string?           Publisher,
    DateTime?         InstallDate,
    long?             SizeKb,
    string            UninstallCommand,
    InstalledAppScope Scope    = InstalledAppScope.Machine,
    string?           Location = null)
{
    public static long? KbFromBytes(long? bytes) =>
        bytes is { } size and >= 0
            ? (size + 1023) / 1024
            : null;

    public static string? WithoutEmail(string? person)
    {
        if (string.IsNullOrWhiteSpace(person)) {
            return null;
        }

        // "Ubuntu Developers <ubuntu-devel-discuss@lists.ubuntu.com>" gives Ubuntu Developers.
        int bracket = person.IndexOf('<');
        string name = (bracket >= 0 ? person[..bracket] : person).Trim();

        return name.Length > 0 ? name : null;
    }

    public static string? WithoutEpoch(string? version)
    {
        // Epochs (the 1: in 1:50.0-1ubuntu1) only order a package's versions, and would sort it first.
        int colon = version?.IndexOf(':') ?? -1;

        return colon > 0 && version![..colon].All(char.IsAsciiDigit)
            ? version[(colon + 1)..]
            : version;
    }
}
#endif
