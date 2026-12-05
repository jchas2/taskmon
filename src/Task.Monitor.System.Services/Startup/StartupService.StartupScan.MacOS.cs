#if __APPLE__
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.LaunchdServices;

namespace Task.Monitor.System.Services.Startup;

public partial class StartupService
{
    private const string MachineLaunchAgentsPath  = "/Library/LaunchAgents";
    private const string MachineLaunchDaemonsPath = "/Library/LaunchDaemons";
    private const string UserLaunchAgentsFolder   = "Library/LaunchAgents";
    private const string ApplicationsPath         = "/Applications";
    private const string UserApplicationsFolder   = "Applications";
    private const string OpenAtLoginOrigin        = "Login Items (Open at Login)";
    private const string OpenAtLoginUnavailable   = "Open at Login needs Full Disk Access under sudo";
    private const string AppleLabelPrefix         = "com.apple.";

    private const uint NobodyUid = unchecked((uint)-2);

    private readonly Dictionary<string, string?> publisherCache = new(StringComparer.Ordinal);

    private sealed class BackgroundItems
    {
        private readonly Dictionary<string, BackgroundItemRecord> byIdentifier         = new(StringComparer.Ordinal);
        private readonly Dictionary<string, bool>                 legacyApprovalByPath = new(StringComparer.Ordinal);

        public string? FindDeveloperName(BackgroundItemRecord record)
        {
            BackgroundItemRecord? current = record;

            for (int depth = 0; current is not null && depth < 4; depth++) {
                if (!string.IsNullOrEmpty(current.DeveloperName)) {
                    return current.DeveloperName;
                }

                if (current.Is(BackgroundItemType.Developer) && !string.IsNullOrEmpty(current.Name)) {
                    return current.Name;
                }

                current = FindParent(current);
            }

            return null;
        }

        private BackgroundItemRecord? FindParent(BackgroundItemRecord record) =>
            record.ParentIdentifier is { } parent && byIdentifier.TryGetValue(parent, out BackgroundItemRecord? found)
                ? found
                : null;

        public string? FindParentPath(BackgroundItemRecord record) =>
            FindParent(record)?.ResolvePath(null);

        public static BackgroundItems? From(BackgroundItemsDatabase? database, TargetUser user)
        {
            if (database is null || user.Uuid is null) {
                return null;
            }

            BackgroundItems items = new();
            items.Records.AddRange(database.RecordsFor(user.Uuid));
            items.Records.AddRange(database.RecordsFor(UserAccounts.GetUserUuid(NobodyUid)));

            foreach (BackgroundItemRecord record in items.Records) {
                if (record.Identifier is { } identifier) {
                    items.byIdentifier.TryAdd(identifier, record);
                }

                if (record.IsLegacy && record.ResolvePath(null) is { } plistPath) {
                    items.legacyApprovalByPath[plistPath] = record.IsApproved;
                }
            }

            return items;
        }

        public bool? IsLegacyApproved(string plistPath) =>
            legacyApprovalByPath.TryGetValue(plistPath, out bool approved) ? approved : null;

        public List<BackgroundItemRecord> Records { get; } = new();
    }

    private void AddBackgroundLaunchdJob(
        StartupSpecs         specs,
        BackgroundItems      background,
        BackgroundItemRecord record,
        TargetUser           user,
        LaunchdOverrides     userOverrides,
        LaunchdOverrides     systemOverrides)
    {
        string? parentPath = background.FindParentPath(record);

        if (record.ResolvePath(parentPath) is not { } plistPath ||
            LaunchdJobDefinition.Parse(PropertyList.ReadFile(plistPath), parentPath) is not { StartsAtLoad: true } definition) {

            return;
        }

        bool isDaemon = record.Is(BackgroundItemType.Daemon);
        
        string label = definition.Label 
            ?? record.Name 
            ?? Path.GetFileNameWithoutExtension(plistPath);
        
        LaunchdOverrides overrides = isDaemon 
            ? systemOverrides 
            : userOverrides;

        StartupEntry entry = CreateLaunchdEntry(
            definition,
            label,
            isDaemon ? StartupEntrySource.LaunchDaemon : StartupEntrySource.LaunchAgent,
            isDaemon ? StartupEntryScope.Machine : StartupEntryScope.User,
            plistPath);

        entry.Publisher ??= background.FindDeveloperName(record);
        entry.State       = ToState(overrides.IsDisabled(label, definition.Disabled, record.IsApproved));

        entry.Launchd     = ToLaunchdTarget(
            entry.Source,
            user.Uid,
            label,
            record.IsApproved);

        specs.Entries.Add(entry);
    }

    private void AddBackgroundLoginHelper(
        StartupSpecs         specs,
        BackgroundItems      background,
        BackgroundItemRecord record,
        TargetUser           user,
        LaunchdOverrides     userOverrides)
    {
        if (record.ResolvePath(background.FindParentPath(record)) is not { } helperPath) {
            return;
        }

        (string? bundleId, string? executable) = AppBundle.ReadBundleInfo(helperPath);
        
        string label = record.BundleIdentifier 
            ?? bundleId 
            ?? record.Name 
            ?? Path.GetFileNameWithoutExtension(helperPath);

        specs.Entries.Add(new StartupEntry {
            Name           = label,
            Command        = helperPath,
            ExecutablePath = executable ?? helperPath,
            Publisher      = ResolvePublisher(helperPath) ?? background.FindDeveloperName(record),
            Source         = StartupEntrySource.LoginHelper,
            Scope          = StartupEntryScope.User,
            State          = ToState(userOverrides.IsDisabled(label, null, record.IsApproved)),
            Origin         = helperPath,
            Launchd        = ToLaunchdTarget(
                StartupEntrySource.LoginHelper,
                user.Uid,
                label,
                record.IsApproved)
        });
    }

    private StartupEntry CreateLaunchdEntry(
        LaunchdJobDefinition definition,
        string               label,
        StartupEntrySource   source,
        StartupEntryScope    scope,
        string               plistPath)
    {
        StartupEntry entry = new() {
            Name           = label,
            Command        = definition.Command,
            ExecutablePath = definition.ExecutablePath,
            Arguments      = definition.Arguments,
            Source         = source,
            Scope          = scope,
            Origin         = plistPath
        };

        if (definition.ExecutablePath is { } executablePath) {
            entry.Publisher = ResolvePublisher(executablePath);
        }

        return entry;
    }

    private StartupEntry CreateOpenAtLoginEntry(string? name, string appPath, string? developerName) =>
        new() {
            Name           = name ?? Path.GetFileNameWithoutExtension(appPath),
            Command        = appPath,
            ExecutablePath = AppBundle.ReadBundleInfo(appPath).Executable ?? appPath,
            Publisher      = ResolvePublisher(appPath) ?? developerName,
            Source         = StartupEntrySource.OpenAtLogin,
            Scope          = StartupEntryScope.User,
            State          = StartupEntryState.Enabled,
            Origin         = OpenAtLoginOrigin
        };

    // TODO: Use IFileSystem abstraction.
    private static bool? GetLegacyApproval(string plistPath, bool isAnswerable)
    {
        if (!isAnswerable) {
            return null;
        }

        return LaunchdJobs.GetLegacyStatus(plistPath) switch {
            ServiceManagement.LegacyServiceStatus.Enabled          => true,
            ServiceManagement.LegacyServiceStatus.RequiresApproval => false,
                                                                 _ => null
        };
    }

    private static Func<string, bool> IsLoadedInUserDomain(TargetUser user) =>
        user.IsSessionOwner
            ? LaunchdJobs.IsLoadedInUserDomain
            : static _ => false;

    private static bool IsRegistered(string label, LaunchdOverrides overrides, Func<string, bool> isLoaded) =>
        overrides.Contains(label) || isLoaded(label);

    private string? ResolvePublisher(string path)
    {
        if (publisherCache.TryGetValue(path, out string? cached)) {
            return cached;
        }

        string? publisher = CodeSigningPublisher.Parse(CodeSignature.GetSigningCertificateSummary(path));
        publisherCache[path] = publisher;

        return publisher;
    }

    private void ScanBackgroundItems(
        StartupSpecs     specs,
        BackgroundItems  background,
        TargetUser       user,
        LaunchdOverrides userOverrides,
        LaunchdOverrides systemOverrides)
    {
        foreach (BackgroundItemRecord record in background.Records) {
            if (record.IsLegacy) {
                continue;
            }

            if (record.Is(BackgroundItemType.App)) {
                // A disabled app record is only the parent of embedded items, not Open at Login.
                if (record.IsApproved && record.ResolvePath(null) is { } appPath) {
                    specs.Entries.Add(CreateOpenAtLoginEntry(record.Name, appPath, background.FindDeveloperName(record)));
                }
            }
            else if (record.Is(BackgroundItemType.LoginItem)) {
                AddBackgroundLoginHelper(
                    specs,
                    background,
                    record,
                    user,
                    userOverrides);
            }
            else if (record.Is(BackgroundItemType.Agent) || record.Is(BackgroundItemType.Daemon)) {
                AddBackgroundLaunchdJob(
                    specs,
                    background,
                    record,
                    user,
                    userOverrides,
                    systemOverrides);
            }
        }
    }

    private void ScanBundledLaunchdFolder(
        StartupSpecs       specs,
        string             appPath,
        string             folderPath,
        StartupEntrySource source,
        StartupEntryScope  scope,
        TargetUser         user,
        LaunchdOverrides   overrides,
        Func<string, bool> isLoaded)
    {
        foreach (string file in LaunchdJobDefinition.EnumeratePlists(folderPath)) {
            LaunchdJobDefinition? definition = LaunchdJobDefinition.Parse(PropertyList.ReadFile(file), appPath);

            if (definition is not { StartsAtLoad: true, Label: { } label } || !IsRegistered(label, overrides, isLoaded)) {
                continue;
            }

            StartupEntry entry = CreateLaunchdEntry(
                definition, 
                label, 
                source, 
                scope, 
                file);
            
            entry.State   = ToState(overrides.IsDisabled(label, definition.Disabled));

            entry.Launchd = ToLaunchdTarget(
                source,
                user.Uid,
                label,
                approved: null);

            specs.Entries.Add(entry);
        }
    }

    private void ScanBundledLaunchdJobs(
        StartupSpecs     specs,
        string           appPath,
        TargetUser       user,
        LaunchdOverrides userOverrides,
        LaunchdOverrides systemOverrides)
    {
        string libraryPath = Path.Combine(appPath, "Contents", "Library");

        ScanBundledLaunchdFolder(
            specs,
            appPath,
            Path.Combine(libraryPath, "LaunchAgents"),
            StartupEntrySource.LaunchAgent,
            StartupEntryScope.User,
            user,
            userOverrides,
            IsLoadedInUserDomain(user));

        ScanBundledLaunchdFolder(
            specs,
            appPath,
            Path.Combine(libraryPath, "LaunchDaemons"),
            StartupEntrySource.LaunchDaemon,
            StartupEntryScope.Machine,
            user,
            systemOverrides,
            LaunchdJobs.IsLoadedInSystemDomain);
    }

    private void ScanLaunchdFolder(
        StartupSpecs        specs,
        string              folderPath,
        StartupEntrySource  source,
        StartupEntryScope   scope,
        TargetUser          user,
        LaunchdOverrides    overrides,
        Func<string, bool?> getApproval)
    {
        foreach (string file in LaunchdJobDefinition.EnumeratePlists(folderPath)) {
            string fileLabel = Path.GetFileNameWithoutExtension(file);

            if (fileLabel.StartsWith(AppleLabelPrefix, StringComparison.Ordinal)) {
                continue;
            }

            LaunchdJobDefinition? definition = LaunchdJobDefinition.Parse(PropertyList.ReadFile(file));

            if (definition is null) {
                specs.Entries.Add(new StartupEntry {
                    Name   = fileLabel,
                    Source = source,
                    Scope  = scope,
                    State  = StartupEntryState.Unknown,
                    Origin = file
                });

                continue;
            }

            string label = definition.Label ?? fileLabel;

            if (!definition.StartsAtLoad || label.StartsWith(AppleLabelPrefix, StringComparison.Ordinal)) {
                continue;
            }

            StartupEntry entry = CreateLaunchdEntry(
                definition, 
                label, 
                source, 
                scope, 
                file);

            bool? approved = getApproval(file);

            entry.State   = ToState(overrides.IsDisabled(label, definition.Disabled, approved));

            entry.Launchd = ToLaunchdTarget(
                source,
                user.Uid,
                label,
                approved);

            specs.Entries.Add(entry);
        }
    }

    private void ScanLoginHelpers(
        StartupSpecs     specs,
        string           appPath,
        TargetUser       user,
        LaunchdOverrides userOverrides)
    {
        string loginItemsPath = Path.Combine(
            appPath, 
            "Contents", 
            "Library", 
            "LoginItems");

        foreach (string helperPath in AppBundle.EnumerateDirectories(loginItemsPath, "*.app")) {
            (string? bundleId, string? executable) = AppBundle.ReadBundleInfo(helperPath);

            if (bundleId is null || !IsRegistered(bundleId, userOverrides, IsLoadedInUserDomain(user))) {
                continue;
            }

            specs.Entries.Add(new StartupEntry {
                Name           = bundleId,
                Command        = helperPath,
                ExecutablePath = executable ?? helperPath,
                Publisher      = ResolvePublisher(helperPath),
                Source         = StartupEntrySource.LoginHelper,
                Scope          = StartupEntryScope.User,
                State          = ToState(userOverrides.IsDisabled(bundleId, null)),
                Origin         = helperPath,
                Launchd        = ToLaunchdTarget(
                    StartupEntrySource.LoginHelper,
                    user.Uid,
                    bundleId,
                    approved: null)
            });
        }
    }

    private void ScanOpenAtLoginItems(StartupSpecs specs, TargetUser user)
    {
        if (!user.IsSessionOwner) {
            specs.Notes.Add(OpenAtLoginUnavailable);
            return;
        }

        foreach (LoginItem item in LoginItems.GetSessionItems()) {
            specs.Entries.Add(item.Path is { Length: > 0 } path
                ? CreateOpenAtLoginEntry(item.Name, path, null)
                : new StartupEntry {
                    Name   = item.Name,
                    Source = StartupEntrySource.OpenAtLogin,
                    Scope  = StartupEntryScope.User,
                    State  = StartupEntryState.Enabled,
                    Origin = OpenAtLoginOrigin
                });
        }
    }

    private partial StartupSpecs ScanStartup()
    {
        publisherCache.Clear();

        StartupSpecs specs = new();
        TargetUser user    = TargetUser.Current();

        LaunchdOverrides systemOverrides = LaunchdOverrides.ReadSystem();
        LaunchdOverrides userOverrides   = LaunchdOverrides.ReadUser(user.Uid);

        BackgroundItems? background = user.IsRoot
            ? BackgroundItems.From(BackgroundItemsDatabase.Read(), user)
            : null;

        scanNotes.Add(user.Describe());
        scanNotes.Add(
            !user.IsRoot       ? "background items database SKIPPED, needs root, using the per-session lists" :
            background is null ? "background items database NOT FOUND or unreadable, using the per-session lists" :
                                 $"background items database OK, {background.Records.Count} records");

        if (background is not null) {
            ScanBackgroundItems(
                specs,
                background,
                user,
                userOverrides,
                systemOverrides);
        }
        else {
            ScanOpenAtLoginItems(specs, user);

            string[] applicationRoots = [ApplicationsPath, Path.Combine(user.HomeDirectory, UserApplicationsFolder)];

            foreach (string appPath in AppBundle.EnumerateApplications(applicationRoots)) {
                ScanLoginHelpers(
                    specs, 
                    appPath, 
                    user, 
                    userOverrides);
                
                ScanBundledLaunchdJobs(
                    specs, 
                    appPath, 
                    user, 
                    userOverrides, 
                    systemOverrides);
            }
        }

        ScanLaunchdFolder(
            specs,
            Path.Combine(user.HomeDirectory, UserLaunchAgentsFolder),
            StartupEntrySource.LaunchAgent,
            StartupEntryScope.User,
            user,
            userOverrides,
            plistPath => background?.IsLegacyApproved(plistPath) ?? GetLegacyApproval(plistPath, user.IsSessionOwner));

        ScanLaunchdFolder(
            specs,
            MachineLaunchAgentsPath,
            StartupEntrySource.LaunchAgent,
            StartupEntryScope.Machine,
            user,
            userOverrides,
            plistPath => background?.IsLegacyApproved(plistPath) ?? GetLegacyApproval(plistPath, user.IsSessionOwner));

        ScanLaunchdFolder(
            specs,
            MachineLaunchDaemonsPath,
            StartupEntrySource.LaunchDaemon,
            StartupEntryScope.Machine,
            user,
            systemOverrides,
            plistPath => background?.IsLegacyApproved(plistPath) ?? GetLegacyApproval(plistPath, isAnswerable: true));

        return specs;
    }

    internal static LaunchdTarget ToLaunchdTarget(
        StartupEntrySource source,
        uint               uid,
        string             label,
        bool?              approved) =>
        new(
            source == StartupEntrySource.LaunchDaemon ? LaunchdDomain.System : LaunchdDomain.User,
            uid,
            label,
            approved == false);

    private static StartupEntryState ToState(bool disabled) =>
        disabled ? StartupEntryState.Disabled : StartupEntryState.Enabled;
}
#endif
