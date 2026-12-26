#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Drivers;

// Kernel modules: the loaded ones from /proc/modules, and the ones built into the kernel from its
// modules.builtin list. 
internal static partial class DriverLookup
{
    internal const string KernelPublisher = "Linux";

    private const string KernelCommandLine = "/proc/cmdline";
    private const string KernelRelease     = "/proc/sys/kernel/osrelease";
    private const string ModulesFolder     = "/lib/modules";
    private const string ProcModules       = "/proc/modules";

    private static readonly Dictionary<(string Name, long Size), ModuleInfo?> described     = new();
    private static readonly Lock                                              describedLock = new();

    private static readonly string[] modinfoPaths = ["/usr/sbin/modinfo", "/sbin/modinfo", "/usr/bin/modinfo", "/bin/modinfo"];

    private static readonly string[] modprobeFolders = [
        "etc/modprobe.d", 
        "run/modprobe.d", 
        "usr/local/lib/modprobe.d", 
        "usr/lib/modprobe.d", 
        "lib/modprobe.d"];
    
    private static readonly string[] modulesLoadFolders = [
        "etc/modules-load.d", 
        "run/modules-load.d", 
        "usr/local/lib/modules-load.d", 
        "usr/lib/modules-load.d", 
        "lib/modules-load.d"];

    private static readonly string[] noOpCommands = [
        "/bin/false", 
        "/bin/true", 
        "/usr/bin/false", 
        "/usr/bin/true"];

    private static readonly ModuleInfo undescribedBuiltIn = new(
        FileName:    null,
        Description: null,
        Author:      null,
        Version:     null,
        InTree:      true);

    internal sealed record LoadedModule(string Name, long Size, DriverStatus Status);

    internal sealed record ModuleInfo(
        string? FileName,
        string? Description,
        string? Author,
        string? Version,
        bool    InTree);

    internal sealed record StartRules(HashSet<string> LoadedAtBoot, HashSet<string> Blocked);

    // The name without its email, as in "Jane Doe <jane@example.com>".
    internal static string? AuthorName(string? author) =>
        author?.Split('<', 2)[0].Trim() is { Length: > 0 } name 
            ? name 
            : null;

    internal static List<DriverInfo> BuildDrivers(
        IReadOnlyList<LoadedModule>             loaded,
        IReadOnlyDictionary<string, ModuleInfo> loadedInfo,
        IReadOnlyList<string>                   builtIn,
        IReadOnlyDictionary<string, ModuleInfo> builtInInfo,
        StartRules                              rules,
        string                                  release)
    {
        List<DriverInfo> drivers = new(loaded.Count + builtIn.Count);

        foreach (LoadedModule module in loaded) {
            ModuleInfo? info = loadedInfo.GetValueOrDefault(module.Name);

            drivers.Add(CreateDriver(
                module.Name,
                info,
                module.Status,
                StartTypeOf(module.Name, rules),
                release));
        }

        foreach (string name in builtIn) {
            drivers.Add(CreateDriver(
                name,
                builtInInfo.GetValueOrDefault(name) ?? undescribedBuiltIn,
                DriverStatus.Loaded,
                DriverStartType.BootStart,
                release));
        }

        return drivers;
    }

    private static IEnumerable<string> ConfigFiles(string root, string[] folders)
    {
        // The .conf files of a set of folders, a name in an earlier folder hiding one in a later.
        Dictionary<string, string> files = new(StringComparer.Ordinal);

        foreach (string folder in folders) {
            foreach (string path in SysFs.ListEntries(Path.Combine(root, folder))) {
                if (path.EndsWith(".conf", StringComparison.Ordinal)) {
                    files.TryAdd(Path.GetFileName(path), path);
                }
            }
        }

        return files
            .OrderBy(file => file.Key, StringComparer.Ordinal)
            .Select(file => file.Value);
    }

    private static IEnumerable<string[]> ConfigLines(string? text)
    {
        foreach (string line in (text ?? string.Empty).Split('\n')) {
            string trimmed = line.Trim();

            if (trimmed.Length > 0 && trimmed[0] is not ('#' or ';')) {
                yield return trimmed.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            }
        }
    }

    private static DriverInfo CreateDriver(
        string          name,
        ModuleInfo?     info,
        DriverStatus    status,
        DriverStartType startType,
        string          release) =>
        new() {
            Name        = name,
            DisplayName = name,
            Description = info?.Description,
            ImagePath   = info?.FileName,
            Version     = info?.Version ?? (info?.InTree == true && release.Length > 0 ? release : null),
            Publisher   = info is null ? null : info.InTree ? KernelPublisher : AuthorName(info.Author),
            Status      = status,
            StartType   = startType
        };

    private static Dictionary<string, ModuleInfo> Describe(IReadOnlyList<LoadedModule> loaded, List<string> notes)
    {
        lock (describedLock) {
            List<LoadedModule> unknown = [.. loaded.Where(module => !described.ContainsKey((module.Name, module.Size)))];

            if (unknown.Count > 0) {
                string? modinfo = ExternalCommand.Find(modinfoPaths);
                string? output  = modinfo is null 
                    ? null 
                    : ExternalCommand.Run(modinfo, [.. unknown.Select(module => module.Name)]);

                if (output is null) {
                    notes.Add(modinfo is null
                        ? "modinfo NOT FOUND, the loaded modules have no description"
                        : "modinfo FAILED, the loaded modules have no description");
                }
                else {
                    Dictionary<string, ModuleInfo> parsed = ParseModinfo(output);

                    foreach (LoadedModule module in unknown) {
                        described[(module.Name, module.Size)] = parsed.GetValueOrDefault(module.Name);
                    }

                    notes.Add($"modinfo OK, {unknown.Count(module => parsed.ContainsKey(module.Name))} of {unknown.Count} modules described");
                }
            }

            Dictionary<string, ModuleInfo> infos = new(StringComparer.Ordinal);

            foreach (LoadedModule module in loaded) {
                if (described.GetValueOrDefault((module.Name, module.Size)) is { } info) {
                    infos[module.Name] = info;
                }
            }

            return infos;
        }
    }

    internal static List<DriverInfo> GetDrivers(List<string> notes)
    {
        string release = SysFs.ReadText(KernelRelease) ?? string.Empty;
        string modules = Path.Combine(ModulesFolder, release);

        List<LoadedModule> loaded = ParseProcModules(SysFs.ReadText(ProcModules));

        notes.Add(loaded.Count > 0 ? $"{ProcModules} OK, {loaded.Count} loaded" : $"{ProcModules} FAILED, no modules read");

        List<string>                   builtIn     = ParseBuiltinList(SysFs.ReadText(Path.Combine(modules, "modules.builtin")));
        Dictionary<string, ModuleInfo> builtInInfo = ParseBuiltinModinfo(SysFs.ReadText(Path.Combine(modules, "modules.builtin.modinfo")));

        notes.Add(builtIn.Count > 0
            ? $"modules.builtin OK, {builtIn.Count} built in, {builtIn.Count(name => builtInInfo.GetValueOrDefault(name)?.Description is not null)} described"
            : $"modules.builtin NOT FOUND in {modules}, no built-in modules");

        StartRules rules = ReadStartRules("/", SysFs.ReadText(KernelCommandLine));

        return BuildDrivers(
            loaded,
            Describe(loaded, notes),
            builtIn,
            builtInInfo,
            rules,
            release);
    }

    internal static string NameFromFile(string path)
    {
        string file = Path.GetFileName(path);
        int    ko   = file.IndexOf(".ko", StringComparison.Ordinal);

        return Normalise(ko < 0 ? file : file[..ko]);
    }

    private static string Normalise(string name) => name.Replace('-', '_');

    internal static List<string> ParseBuiltinList(string? text) =>
        [.. (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(NameFromFile)];

    internal static Dictionary<string, ModuleInfo> ParseBuiltinModinfo(string? text)
    {
        // modules.builtin.modinfo is "module.key=value" fields, each ended by a NUL.
        Dictionary<string, (string? Description, string? Author, string? Version)> fields = new(StringComparer.Ordinal);

        foreach (string field in (text ?? string.Empty).Split('\0', StringSplitOptions.RemoveEmptyEntries)) {
            int dot    = field.IndexOf('.');
            int equals = dot < 0 ? -1 : field.IndexOf('=', dot);

            if (dot <= 0 || equals < 0) {
                continue;
            }

            string name  = Normalise(field[..dot]);
            string key   = field[(dot + 1)..equals];
            string value = field[(equals + 1)..].Trim();

            (string? description, string? author, string? version) = fields.GetValueOrDefault(name);

            fields[name] = key switch {
                "description" => (description ?? value, author, version),
                "author"      => (description, author ?? value, version),
                "version"     => (description, author, version ?? value),
                            _ => (description, author, version)
            };
        }

        return fields.ToDictionary(
            module => module.Key,
            module => new ModuleInfo(
                null,
                module.Value.Description,
                module.Value.Author,
                module.Value.Version,
                InTree: true),
            StringComparer.Ordinal);
    }

    internal static Dictionary<string, ModuleInfo> ParseModinfo(string output)
    {
        Dictionary<string, ModuleInfo> modules = new(StringComparer.Ordinal);

        string? fileName    = null;
        string? name        = null;
        string? description = null;
        string? author      = null;
        string? version     = null;
        bool    inTree      = false;

        void Close()
        {
            if (fileName is not null && (name ?? NameFromFile(fileName)) is { Length: > 0 } key) {
                modules[key] = new ModuleInfo(
                    fileName.StartsWith('/') ? fileName : null,
                    description,
                    author,
                    version,
                    inTree);
            }

            (fileName, name, description, author, version, inTree) = (null, null, null, null, null, false);
        }

        // modinfo prints each module's fields as "key:   value" lines, starting with its filename. A
        // field such as author can repeat; the first is kept.
        foreach (string line in output.Split('\n')) {
            int colon = line.IndexOf(':');

            if (colon <= 0) {
                continue;
            }

            string value = line[(colon + 1)..].Trim();

            switch (line[..colon]) {
                case "filename":
                    Close();
                    fileName = value;
                    break;
                case "name":
                    name ??= value;
                    break;
                case "description":
                    description ??= value.Length > 0 ? value : null;
                    break;
                case "author":
                    author ??= value.Length > 0 ? value : null;
                    break;
                case "version":
                    version ??= value.Length > 0 ? value : null;
                    break;
                case "intree":
                    inTree = value == "Y";
                    break;
            }
        }

        Close();
        return modules;
    }

    internal static List<LoadedModule> ParseProcModules(string? text)
    {
        List<LoadedModule> modules = [];

        // Each line is "name size users dependencies state address".
        foreach (string line in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries)) {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (fields.Length < 5 || !long.TryParse(fields[1], out long size)) {
                continue;
            }

            DriverStatus status = fields[4] switch {
                "Loading"   => DriverStatus.StartPending,
                "Unloading" => DriverStatus.StopPending,
                          _ => DriverStatus.Loaded
            };

            modules.Add(new LoadedModule(fields[0], size, status));
        }

        return modules;
    }

    // Modules loaded at boot: those in modules-load.d, Debian's /etc/modules and the kernel's
    // modules-load= option. 
    internal static StartRules ReadStartRules(string root, string? commandLine)
    {
        HashSet<string> atBoot  = new(StringComparer.Ordinal);
        HashSet<string> blocked = new(StringComparer.Ordinal);

        IEnumerable<string> loadFiles = ConfigFiles(root, modulesLoadFolders).Append(Path.Combine(root, "etc/modules"));

        foreach (string[] words in loadFiles.SelectMany(file => ConfigLines(SysFs.ReadText(file)))) {
            atBoot.Add(Normalise(words[0]));
        }

        foreach (string[] words in ConfigFiles(root, modprobeFolders).SelectMany(file => ConfigLines(SysFs.ReadText(file)))) {
            // Modules kept from loading: modprobe.d blacklists, install commands that
            // do nothing, and the kernel's module_blacklist= option.
            string? name = words switch {
                ["blacklist", string module, ..]                                                    => module,
                ["install", string module, string command, ..] when noOpCommands.Contains(command)  => module,
                                                                                                  _ => null
            };

            if (name is not null) {
                blocked.Add(Normalise(name));
            }
        }

        foreach (string option in (commandLine ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
            int    equals = option.IndexOf('=');
            string key    = equals < 0 ? option : option[..equals];

            HashSet<string>? target = key switch {
                "modules-load" or "rd.modules-load"           => atBoot,
                "module_blacklist" or "modprobe.blacklist"    => blocked,
                                                            _ => null
            };

            if (target is not null) {
                foreach (string name in option[(equals + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries)) {
                    target.Add(Normalise(name));
                }
            }
        }

        return new StartRules(atBoot, blocked);
    }

    // A module loaded at boot starts with the system even if it's blacklisted, as the blacklist
    // only stops udev loading it for a device.
    internal static DriverStartType StartTypeOf(string name, StartRules rules) =>
        rules.LoadedAtBoot.Contains(name) ? DriverStartType.SystemStart
        : rules.Blocked.Contains(name)    ? DriverStartType.Disabled
                                          : DriverStartType.OnDemand;
}
#endif
