#if __LINUX__
using System.Globalization;
using System.IO.Enumeration;
using System.Text;
using System.Text.RegularExpressions;
using Task.Monitor.Interop.Unix;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Process;

// Builds process samples from /proc/<pid>. What doesn't change while a process runs (its paths,
// command line, executable and name) is kept between cycles.
// Not thread safe: the worker keeps one, and a one-off read from the UI news-up its own.
internal sealed partial class ProcessSampleReader
{
    private const int  BufferSize          = 4096;
    private const int  InitialCapacity     = 2048;
    private const long KilobyteBytes       = 1024;
    private const int  KernelNameMaxBytes  = 15;
    private const long PF_KTHREAD          = 0x00200000;

    private const string VersionsFolder = "versions";

    // proc_pid_stat(5) field numbers.
    private const int StatFlags     = 9;
    private const int StatNice      = 19;
    private const int StatParentPid = 4;
    private const int StatStartTime = 22;
    private const int StatSysTime   = 15;
    private const int StatThreads   = 20;
    private const int StatUserTime  = 14;

    private readonly Dictionary<int, KnownProcess> known     = new(InitialCapacity);
    private readonly List<int>                     stalePids = new(InitialCapacity);
    private readonly Dictionary<uint, string>      userNames = new();

    private byte[] buffer = new byte[BufferSize];
    private int    generation;

    private sealed class KnownProcess(int pid)
    {
        public readonly string CmdLinePath = $"/proc/{pid}/cmdline";
        public readonly string ExePath     = $"/proc/{pid}/exe";
        public readonly string IoPath      = $"/proc/{pid}/io";
        public readonly string StatPath    = $"/proc/{pid}/stat";
        public readonly string StatusPath  = $"/proc/{pid}/status";

        public string CmdLine     = string.Empty;
        public string FileName    = string.Empty;
        public int    Generation;
        public byte[] Name        = [];
        public string ProcessName = string.Empty;
        public long   StartTime   = -1;
    }

    private static string FirstArgument(string cmdLine)
    {
        int end = cmdLine.IndexOf('\0');

        return end < 0 ? cmdLine : cmdLine[..end];
    }

    private string GetUserName(uint uid)
    {
        if (userNames.TryGetValue(uid, out string? name)) {
            return name;
        }

        // ps shows the number for a uid with no account.
        name = UserAccounts.GetUserName(uid) ?? uid.ToString(CultureInfo.InvariantCulture);

        userNames[uid] = name;
        return name;
    }

    internal bool Knows(int pid) => known.ContainsKey(pid);

    internal static List<int> ListPids()
    {
        // Lists the numeric directories of /proc, one per process.
        FileSystemEnumerable<int> pids = new(
            "/proc",
            static (ref FileSystemEntry entry) => int.Parse(entry.FileName, CultureInfo.InvariantCulture),
            new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true }) {
            ShouldIncludePredicate = static (ref FileSystemEntry entry) =>
                entry.IsDirectory && entry.FileName.Length > 0 && !entry.FileName.ContainsAnyExceptInRange('0', '9')
        };

        return [.. pids];
    }

    internal ProcessSample? Read(int pid, out int error)
    {
        if (!known.TryGetValue(pid, out KnownProcess? process)) {
            process = new KnownProcess(pid);
            known.Add(pid, process);
        }

        process.Generation = generation;

        int length = ProcFs.Read(process.StatPath, ref buffer, out error);

        if (length < 0) {
            return null;
        }

        if (!ProcFs.TrySplitStat(buffer.AsSpan(0, length), out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> fields) ||
            !ProcFs.TryGetStatField(fields, StatParentPid, out long parentPid) ||
            !ProcFs.TryGetStatField(fields, StatFlags, out long flags) ||
            !ProcFs.TryGetStatField(fields, StatUserTime, out long userTicks) ||
            !ProcFs.TryGetStatField(fields, StatSysTime, out long systemTicks) ||
            !ProcFs.TryGetStatField(fields, StatNice, out long nice) ||
            !ProcFs.TryGetStatField(fields, StatThreads, out long threads) ||
            !ProcFs.TryGetStatField(fields, StatStartTime, out long startTime)) {

            return null;
        }

        byte[]? changedName = process.StartTime != startTime || !name.SequenceEqual(process.Name) 
            ? name.ToArray() 
            : null;

        length = ProcFs.Read(process.StatusPath, ref buffer, out error);

        if (length < 0) {
            return null;
        }

        ReadOnlySpan<byte> status = buffer.AsSpan(0, length);

        if (!ProcFs.TryGetValue(
            status,
            "Uid:"u8,
            1,
            out long uid)) {
            return null;
        }

        ProcFs.TryGetValue(
            status,
            "VmRSS:"u8,
            0,
            out long residentKb);

        ProcFs.TryGetValue(
            status,
            "RssAnon:"u8,
            0,
            out long anonymousKb);

        ProcFs.TryGetValue(
            status,
            "VmSwap:"u8,
            0,
            out long swappedKb);

        long readBytes  = 0;
        long writeBytes = 0;

        // Only the owner or root can read io.
        length = ProcFs.Read(process.IoPath, ref buffer, out _);

        if (length > 0) {
            ProcFs.TryGetValue(
                buffer.AsSpan(0, length),
                "read_bytes:"u8,
                0,
                out readBytes);

            ProcFs.TryGetValue(
                buffer.AsSpan(0, length),
                "write_bytes:"u8,
                0,
                out writeBytes);
        }

        bool isKernelThread = (flags & PF_KTHREAD) != 0;

        if (changedName != null) {
            process.Name      = changedName;
            process.StartTime = startTime;
            ReadIdentity(process, isKernelThread);
        }

        long ticksPerSecond = ProcFs.ClockTicksPerSecond;

        error = 0;

        return new ProcessSample {
            Pid             = pid,
            ParentPid       = (int)parentPid,
            ProcessName     = process.ProcessName,
            ModuleName      = Path.GetFileName(process.FileName),
            FileName        = process.FileName,
            FileDescription = process.ProcessName,
            IsDaemon        = ProcessService.IsDaemon(
                pid,
                (int)parentPid,
                (uint)uid,
                isKernelThread),
            IsLowPriority   = nice > 0,
            Account         = ProcessAccounts.FromLinuxUid((uint)uid),
            UserName        = GetUserName((uint)uid),
            CmdLine         = process.CmdLine,
            ThreadCount     = (int)threads,
            BasePriority    = nice,
            UsedMemory      = residentKb * KilobyteBytes,

            // The memory the process alone is responsible for: its anonymous pages, resident or
            // swapped out. Shared libraries and the page cache are left out.
            CommittedMemory = (anonymousKb + swappedKb) * KilobyteBytes,
            KernelTime      = systemTicks * TimeSpan.TicksPerSecond / ticksPerSecond,
            UserTime        = userTicks * TimeSpan.TicksPerSecond / ticksPerSecond,
            DiskReadBytes   = (ulong)readBytes,
            DiskWriteBytes  = (ulong)writeBytes,
            StartTimeUtc    = ProcFs.BootTimeUtc.AddTicks(startTime * TimeSpan.TicksPerSecond / ticksPerSecond)
        };
    }

    internal List<ProcessSample> ReadAll(Dictionary<int, int>? readFailures)
    {
        generation++;

        List<int>           pids    = ListPids();
        List<ProcessSample> samples = new(pids.Count);

        for (int i = 0; i < pids.Count; i++) {
            ProcessSample? sample = Read(pids[i], out int error);

            if (sample != null) {
                samples.Add(sample);
            }
            else if (readFailures != null) {
                readFailures[error] = readFailures.GetValueOrDefault(error) + 1;
            }
        }

        stalePids.Clear();

        foreach ((int pid, KnownProcess process) in known) {
            if (process.Generation != generation) {
                stalePids.Add(pid);
            }
        }

        for (int i = 0; i < stalePids.Count; i++) {
            known.Remove(stalePids[i]);
        }

        return samples;
    }

    private unsafe void ReadIdentity(KnownProcess process, bool isKernelThread)
    {
        string name = Encoding.UTF8.GetString(process.Name);

        // Kernel threads have no command line or executable.
        if (isKernelThread) {
            process.CmdLine     = string.Empty;
            process.FileName    = string.Empty;
            process.ProcessName = name;
            return;
        }

        int    length  = ProcFs.Read(process.CmdLinePath, ref buffer, out _);
        string cmdLine = length > 0 ? Encoding.UTF8.GetString(buffer, 0, length).TrimEnd('\0') : string.Empty;
        string argv0   = FirstArgument(cmdLine);

        fixed (byte* target = buffer) {
            // Only the owner, or root, can follow another process's exe link.
            length = Sys.ReadLink(process.ExePath, target, buffer.Length);
        }

        process.FileName = length > 0
            ? Encoding.UTF8.GetString(buffer, 0, length)
            : Path.IsPathRooted(argv0) ? argv0 : string.Empty;

        process.CmdLine     = cmdLine.Replace('\0', ' ');
        process.ProcessName = ResolveName(name, argv0, process.FileName);
    }

    internal static string ResolveName(string kernelName, string argv0, string executablePath)
    {
        string launchName = Path.GetFileName(argv0);

        // The kernel keeps only the first 15 bytes of a process's name.
        string name = Encoding.UTF8.GetByteCount(kernelName) >= KernelNameMaxBytes &&
            launchName.StartsWith(kernelName, StringComparison.Ordinal)
                ? launchName
                : kernelName;

        if (!VersionName().IsMatch(name)) {
            return name;
        }

        // Some programs keep each release in a file named after its version.
        if (launchName.Length > 0 && !VersionName().IsMatch(launchName)) {
            return launchName;
        }

        string? folder = Path.GetDirectoryName(executablePath);

        return Path.GetFileName(folder) == VersionsFolder &&
            Path.GetFileName(Path.GetDirectoryName(folder)) is { Length: > 0 } program
                ? program
                : name;
    }

    // Matches for a version: 2.1.358, v20.1.0 or 1.2.3-beta.4, but not python3.14.
    [GeneratedRegex(@"^v?[0-9]+(\.[0-9]+)+([-+][0-9A-Za-z.+-]+)?$")]
    private static partial Regex VersionName();
}
#endif
