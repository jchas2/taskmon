#if __LINUX__
using System.Globalization;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Text;
using Task.Monitor.Interop.Linux;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Process;

// Builds process samples from /proc/<pid>. What doesn't change while a process runs (its paths,
// command line, executable and name) is kept between cycles, so a cycle reads only stat, status
// and io. Not thread safe: the worker keeps one, and a one-off read from the UI makes its own.
internal sealed class ProcessSampleReader
{
    private const int  BufferSize          = 4096;
    private const int  InitialCapacity     = 2048;
    private const long KilobyteBytes       = 1024;
    private const int  KernelNameMaxBytes  = 15;
    private const long PF_KTHREAD          = 0x00200000;
    private const int  UserNameBufferSize  = 1024;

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

    private unsafe string GetUserName(uint uid)
    {
        if (userNames.TryGetValue(uid, out string? name)) {
            return name;
        }

        byte* passwdBuffer = stackalloc byte[UserNameBufferSize];

        int error = Pwd.GetPwUidR(
            uid,
            out Pwd.Passwd passwd,
            passwdBuffer,
            UserNameBufferSize);

        // ps shows the number for a uid with no account.
        name = error == 0 && passwd.Name != null
            ? Marshal.PtrToStringUTF8((nint)passwd.Name) ?? string.Empty
            : uid.ToString(CultureInfo.InvariantCulture);

        userNames[uid] = name;
        return name;
    }

    internal bool Knows(int pid) => known.ContainsKey(pid);

    // Lists the numeric directories of /proc, one per process.
    internal static List<int> ListPids()
    {
        FileSystemEnumerable<int> pids = new(
            "/proc",
            static (ref FileSystemEntry entry) => int.Parse(entry.FileName, CultureInfo.InvariantCulture),
            new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true }) {
            ShouldIncludePredicate = static (ref FileSystemEntry entry) =>
                entry.IsDirectory && entry.FileName.Length > 0 && !entry.FileName.ContainsAnyExceptInRange('0', '9')
        };

        return [.. pids];
    }

    // Reads one process. Null with the errno in error when it can't be read, usually because it
    // exited after it was listed.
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

        // A new process on a recycled pid has another start time, and one that called exec has
        // another name: read their command line and executable again. name points into the
        // buffer, which the reads below reuse, so a new one is copied.
        byte[]? changedName = process.StartTime != startTime || !name.SequenceEqual(process.Name) ? name.ToArray() : null;

        // The buffer is reused from here on, so nothing above may be read after this point.
        length = ProcFs.Read(process.StatusPath, ref buffer, out error);

        if (length < 0) {
            return null;
        }

        ReadOnlySpan<byte> status = buffer.AsSpan(0, length);

        // The effective uid, the second of the four, as ps shows it.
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

        // Only the owner, or root, can read io: other users' processes count no disk use.
        long readBytes  = 0;
        long writeBytes = 0;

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

        // Only once the process has been read, so a read that fails before this tries again next cycle.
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

    // Reads every process, counting the ones that couldn't be read by errno, then forgets the
    // processes that have gone.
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
        process.ProcessName = ResolveName(name, argv0);
    }

    // The kernel keeps only the first 15 bytes of a process's name. When it was cut short, the
    // command line's first word, if it starts the same way, has the full name.
    internal static string ResolveName(string kernelName, string argv0)
    {
        if (Encoding.UTF8.GetByteCount(kernelName) < KernelNameMaxBytes || argv0.Length == 0) {
            return kernelName;
        }

        string fullName = Path.GetFileName(argv0);

        return fullName.StartsWith(kernelName, StringComparison.Ordinal) ? fullName : kernelName;
    }
}
#endif
