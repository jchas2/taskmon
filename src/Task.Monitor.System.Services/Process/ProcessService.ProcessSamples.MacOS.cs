using System.Runtime.InteropServices;
using System.Text;
using Task.Monitor.Interop.Mach;
#if __APPLE__
using Task.Monitor.Interop.Unix;
#endif

namespace Task.Monitor.System.Services.Process;

public partial class ProcessService
{
#if __APPLE__
    private const int NanosecondsTo100NanosecondsFactor = 100;

    private static MachTime.mach_timebase_info_data_t cachedTimebase;
    private static bool                               timebaseInitialized;

    private readonly ProcessNameResolver nameResolver = new();

    private static unsafe TimeSpan CalculateSystemTime(ulong systemTime)
    {
        if (!timebaseInitialized) {
            MachTime.mach_timebase_info_data_t timeBase = default;

            if (MachTime.mach_timebase_info(&timeBase) != 0 || timeBase.denom == 0) {
                timeBase.numer = 1;
                timeBase.denom = 1;
            }

            cachedTimebase      = timeBase;
            timebaseInitialized = true;
        }

        return new TimeSpan(
            (long)(systemTime / NanosecondsTo100NanosecondsFactor * cachedTimebase.numer / cachedTimebase.denom));
    }

    private static void CountFailure(Dictionary<int, int>? readFailures)
    {
        int error = Marshal.GetLastPInvokeError();

        if (readFailures != null) {
            readFailures[error] = readFailures.GetValueOrDefault(error) + 1;
        }
    }

    private static unsafe ProcessSample? CreateProcessSample(
        int                   pid,
        ProcessNameResolver   nameResolver,
        Dictionary<int, int>? readFailures = null)
    {
        int size                               = sizeof(ProcInfo.proc_taskallinfo);
        ProcInfo.proc_taskallinfo procTaskInfo = default;

        int result = ProcInfo.proc_pidinfo(
            pid,
            ProcInfo.PROC_PIDTASKALLINFO,
            0,
            &procTaskInfo,
            size);

        if (result != size) {
            CountFailure(readFailures);
            return null;
        }

        SysResource.rusage_info_v3 usage = new();
        result = LibProc.proc_pid_rusage(pid, SysResource.RUSAGE_INFO_V3, &usage);

        if (result < 0) {
            CountFailure(readFailures);
            return null;
        }

        ProcInfo.proc_bsdinfo procBsdInfo = procTaskInfo.pbsd;
        IntPtr pbiCommPtr                 = new((void*)procBsdInfo.pbi_comm);
        IntPtr pbiNamePtr                 = new((void*)procTaskInfo.pbsd.pbi_name);

        ProcessSample sample = new() {
            Pid = pid
        };

        long startTicks =
            (long)procBsdInfo.pbi_start_tvsec * TimeSpan.TicksPerSecond +
            (long)procBsdInfo.pbi_start_tvusec * TimeSpan.TicksPerMicrosecond;

        string kernelName = Marshal.PtrToStringUTF8(pbiNamePtr) is { Length: > 0 } longName
            ? longName
            : Marshal.PtrToStringUTF8(pbiCommPtr) ?? string.Empty;

        sample.FileName        = GetProcPidPath(pid);

        sample.ProcessName     = nameResolver.Resolve(
            pid,
            startTicks,
            sample.FileName,
            kernelName);

        sample.FileDescription = sample.ProcessName;
        sample.ModuleName      = Path.GetFileName(sample.FileName);
        sample.ParentPid       = (int)procBsdInfo.pbi_ppid;
        sample.IsDaemon        = IsDaemon(pid, (int)procBsdInfo.pbi_ppid, procBsdInfo.pbi_uid);
        sample.IsLowPriority   = procBsdInfo.pbi_nice > 0;
        sample.Account         = ProcessAccounts.FromUid(procBsdInfo.pbi_uid);
        sample.UserName        = GetProcessUserName(ref procTaskInfo);
        sample.CmdLine         = sample.FileName;
        sample.ThreadCount     = procTaskInfo.ptinfo.pti_threadnum;
        sample.HandleCount     = 0;
        sample.BasePriority    = procBsdInfo.pbi_nice;
        sample.UsedMemory      = (long)procTaskInfo.ptinfo.pti_resident_size;
        sample.CommittedMemory = (long)usage.ri_phys_footprint;
        sample.KernelTime      = CalculateSystemTime(usage.ri_system_time).Ticks;
        sample.UserTime        = CalculateSystemTime(usage.ri_user_time).Ticks;
        sample.DiskReadBytes   = usage.ri_diskio_bytesread;
        sample.DiskWriteBytes  = usage.ri_diskio_byteswritten;
        sample.StartTimeUtc    = DateTime.UnixEpoch.AddTicks(startTicks);

        return sample;
    }

    private static unsafe int[] GetPids(out bool listed)
    {
        listed = false;

        int newSize = LibProc.proc_listallpids(null, 0);

        if (newSize <= 0) {
            return new[] { Environment.ProcessId };
        }

        int[] buffer;

        do {
            buffer = new int[(int)(newSize * 1.1)];

            fixed (int* pBuffer = &buffer[0]) {
                newSize = LibProc.proc_listallpids(pBuffer, buffer.Length * sizeof(int));

                if (newSize <= 0) {
                    return new[] { Environment.ProcessId };
                }
            }
        }
        while (newSize == buffer.Length);

        Array.Resize(ref buffer, newSize);

        listed = true;
        return buffer;
    }

    // Called from the UI thread, so it can't share the worker's nameResolver.
    internal ProcessSample? GetProcessSampleInternal(int pid) => CreateProcessSample(pid, new ProcessNameResolver());

    private List<ProcessSample> GetProcessSamples(Dictionary<int, int>? readFailures, out bool listed)
    {
        int[] pids                  = GetPids(out listed);
        List<ProcessSample> samples = new(pids.Length);

        for (int i = 0; i < pids.Length; i++) {
            ProcessSample? sample = CreateProcessSample(pids[i], nameResolver, readFailures);

            if (sample != null) {
                samples.Add(sample);
            }
        }

        return samples;
    }

    private static unsafe string GetProcessUserName(ref ProcInfo.proc_taskallinfo procTaskInfo)
    {
        uint uid = procTaskInfo.pbsd.pbi_uid;
        const int bufferSize = 256;
        byte* buf = stackalloc byte[bufferSize];

        int error = Pwd.GetPwUidR(
            uid,
            out Pwd.Passwd passwd,
            buf,
            bufferSize);

        if (error == 0 && passwd.Name != null) {
            return Marshal.PtrToStringUTF8((IntPtr)passwd.Name) ?? string.Empty;
        }

        return string.Empty;
    }

    private static unsafe string GetProcPidPath(int pid)
    {
        const int bufferSize = 4096;
        byte* buffer = stackalloc byte[bufferSize];

        int byteCount = LibProc.proc_pidpath(
            pid,
            buffer,
            bufferSize);

        if (byteCount <= 0) {
            return string.Empty;
        }

        return Encoding.UTF8.GetString(buffer, byteCount);
    }

    internal static bool IsDaemon(int pid, int parentPid, uint uid)
    {
        const int  KernelTaskPid = 0;
        const int  LaunchdPid    = 1;
        const uint FirstUserUid  = 500;

        return pid is KernelTaskPid or LaunchdPid || (parentPid == LaunchdPid && uid < FirstUserUid);
    }
#endif
}
