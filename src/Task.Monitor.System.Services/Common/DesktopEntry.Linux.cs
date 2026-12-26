#if __LINUX__
using System.Globalization;
using System.Text;

namespace Task.Monitor.System.Services.Common;

// A .desktop file's [Desktop Entry] group, read as the freedesktop.org Desktop Entry Specification
// describes. Other groups, such as [Desktop Action new-window], are skipped: their Name and Exec
// keys belong to the action, not the app.
public sealed class DesktopEntry
{
    private const string EntryGroup = "[Desktop Entry]";

    private const UnixFileMode AnyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    // Searched after PATH, which sudo replaces with its own secure_path.
    private static readonly string[] defaultProgramFolders = [
        "/usr/local/sbin", 
        "/usr/local/bin", 
        "/usr/sbin", 
        "/usr/bin", 
        "/sbin", 
        "/bin", 
        "/usr/games", 
        "/usr/local/games", 
        "/snap/bin"
    ];

    private readonly Dictionary<string, string> keys;

    private DesktopEntry(
        string                     id,
        string                     path,
        Dictionary<string, string> keys)
    {
        Id        = id;
        Path      = path;
        this.keys = keys;
    }

    public string? Get(string key) => keys.GetValueOrDefault(key);

    // The specification allows only true and false; older files still use 1 and 0.
    public bool GetBoolean(string key) => Get(key) is "true" or "1";

    public string? GetLocalized(string key, IReadOnlyList<string> locales)
    {
        foreach (string locale in locales) {
            if (Get($"{key}[{locale}]") is { Length: > 0 } localized) {
                return localized;
            }
        }

        return Get(key);
    }

    public string Id { get; }

#pragma warning disable CA1416
    private static bool IsExecutable(string path)
    {
        try {
            return File.Exists(path) && (File.GetUnixFileMode(path) & AnyExecute) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return false;
        }
    }
#pragma warning restore CA1416

    public static IReadOnlyList<string> LocalesOf(CultureInfo culture)
    {
        string[] parts = culture.Name.Split('-');

        if (parts[0].Length == 0) {
            return [];
        }

        return parts.Length > 1 && parts[^1].Length == 2
            ? [$"{parts[0]}_{parts[^1]}", parts[0]]
            : [parts[0]];
    }

    public static DesktopEntry? Parse(string id, string path, string text)
    {
        Dictionary<string, string> keys    = new(StringComparer.Ordinal);
        bool                       inEntry = false;
        bool                       found   = false;

        foreach (string rawLine in text.Split('\n')) {
            string line = rawLine.Trim();

            if (line.Length == 0 || line[0] == '#') {
                continue;
            }

            if (line[0] == '[') {
                inEntry = line == EntryGroup;
                found  |= inEntry;
                continue;
            }

            int equals = line.IndexOf('=');

            if (!inEntry || equals <= 0) {
                continue;
            }

            keys.TryAdd(line[..equals].TrimEnd(), Unescape(line[(equals + 1)..].TrimStart()));
        }

        return found
            ? new DesktopEntry(id, path, keys)
            : null;
    }

    public string Path { get; }

    public static string? ProgramOf(string? exec)
    {
        bool afterEnv = false;

        // exec string example: "env BAMF_DESKTOP_FILE_HINT=... /snap/bin/firefox %u"
        foreach (string word in SplitExec(exec ?? string.Empty)) {
            if (!afterEnv && word == "env") {
                afterEnv = true;
                continue;
            }

            if (afterEnv && word.Contains('=')) {
                continue;
            }

            return word;
        }

        return null;
    }

    public static string? ResolveProgram(string? program, string? searchPath)
    {
        if (string.IsNullOrWhiteSpace(program)) {
            return null;
        }

        if (program.Contains('/')) {
            return global::System.IO.Path.IsPathRooted(program) && IsExecutable(program)
                ? program
                : null;
        }

        IEnumerable<string> folders = (searchPath ?? string.Empty)
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Concat(defaultProgramFolders)
            .Where(global::System.IO.Path.IsPathRooted);

        foreach (string folder in folders) {
            string candidate = global::System.IO.Path.Combine(folder, program);

            if (IsExecutable(candidate)) {
                return candidate;
            }
        }

        return null;
    }

    private static IEnumerable<string> SplitExec(string exec)
    {
        StringBuilder word    = new();
        bool          quoted  = false;
        bool          hasWord = false;

        // Exec words are split on spaces; a word in double quotes keeps its spaces, and a backslash
        // in it escapes the next character.
        for (int i = 0; i < exec.Length; i++) {
            char ch = exec[i];

            if (quoted) {
                if (ch == '\\' && i + 1 < exec.Length) {
                    word.Append(exec[++i]);
                }
                else if (ch == '"') {
                    quoted = false;
                }
                else {
                    word.Append(ch);
                }

                continue;
            }

            if (ch is ' ' or '\t') {
                if (hasWord) {
                    yield return word.ToString();
                    word.Clear();
                    hasWord = false;
                }

                continue;
            }

            hasWord = true;

            if (ch == '"') {
                quoted = true;
            }
            else {
                word.Append(ch);
            }
        }

        if (hasWord) {
            yield return word.ToString();
        }
    }

    private static string Unescape(string value)
    {
        if (!value.Contains('\\')) {
            return value;
        }

        StringBuilder text = new(value.Length);

        for (int i = 0; i < value.Length; i++) {
            if (value[i] != '\\' || i + 1 == value.Length) {
                text.Append(value[i]);
                continue;
            }

            char next = value[++i];

            text.Append(next switch {
                's'  => " ",
                'n'  => "\n",
                't'  => "\t",
                'r'  => "\r",
                '\\' => "\\",
                   _ => $"\\{next}"
            });
        }

        return text.ToString();
    }
}
#endif
