# Keeps the GPU busy, and can fill its memory, for trying the GPU rules in the HEALTH view. See
# "Stress Testing" in README.md.
#
# Usage (from the repo root):
#   .\eng\tools\stress-gpu.ps1 [-Seconds 120] [-Percent 100] [-MemoryFreePercent 8] [-Adapter 1]
#
# -Percent            How busy to keep the GPU. GPU busy has no threshold in HEALTH, so this shows in
#                     the GPU figures without changing the status.
# -MemoryFreePercent  Also fills GPU memory until this much of it is free, and keeps it there. Windows
#                     charges GPU memory against the commit limit too, so commit charge rises by as
#                     much. HEALTH counts an integrated GPU's shared memory as well, so on one this
#                     uses system memory.
# -Adapter            Which GPU to use, from the list this prints when there is more than one.
#                     Defaults to the one with the most memory of its own.
#
# The work goes to the GPU in short batches, as Windows resets the display driver when one runs for
# about 2 seconds, and that keeps the desktop working too. The memory is released when the time is
# up or on Ctrl+C.

[CmdletBinding(PositionalBinding=$false)]
Param(
    [ValidateRange(1, 86400)][int] $Seconds = 120,
    [ValidateRange(1, 100)][int] $Percent = 100,
    [ValidateRange(1, 95)][int] $MemoryFreePercent = 0,
    [ValidateRange(0, 63)][int] $Adapter = -1
)

$ErrorActionPreference = "Stop"

$PeriodMs           = 1000
$ReportSeconds      = 10
$IntegratedMaxBytes = 512MB

if (-not [Environment]::Is64BitProcess) {
    Write-Error "This needs a 64-bit PowerShell."
    exit 1
}

# Calls Direct3D 11 through its COM interface tables, by position, with an HLSL compute shader
# compiled at startup by the d3dcompiler_47.dll that ships with Windows. C# 5 only, so it also
# compiles in Windows PowerShell.
$source = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public sealed class GpuWorker : IDisposable
{
    public const long ChunkBytes = 64L * 1024 * 1024;

    private const int  BatchTargetMs     = 20;
    private const int  CalibrateBatches  = 10;
    private const int  CalibrateMinMs    = 5;
    private const int  CalibratePasses   = 3;
    private const int  GroupsPerRow      = 256;
    private const int  MaxRows           = 65535;
    private const int  Queries           = 4;
    private const int  TouchRounds       = 10;
    private const int  WorkBytes         = 16 * 1024 * 1024;

    private const int  BindUnorderedAccess    = 0x80;
    private const int  BufferUavFlagRaw       = 0x1;
    private const int  DriverTypeUnknown      = 0;
    private const int  FeatureLevel11         = 0xB000;
    private const int  FormatR32Typeless      = 39;
    private const int  MiscAllowRawViews      = 0x20;
    private const int  QueryEvent             = 0;
    private const int  SdkVersion             = 7;
    private const int  UavDimensionBuffer     = 1;
    private const uint AdapterFlagSoftware    = 2;
    private const int  ErrorNotFound          = unchecked((int)0x887A0002);
    private const int  ErrorOutOfMemory       = unchecked((int)0x8007000E);
    private const uint MicrosoftVendorId      = 0x1414;

    // Positions in the COM interface tables, from d3d11.h, dxgi.h and d3dcommon.h.
    private const int SlotRelease                = 2;
    private const int SlotBlobGetBufferPointer   = 3;
    private const int SlotBlobGetBufferSize      = 4;
    private const int SlotAdapterGetDesc1        = 10;
    private const int SlotFactoryEnumAdapters1   = 12;
    private const int SlotDeviceCreateBuffer     = 3;
    private const int SlotDeviceCreateUav        = 8;
    private const int SlotDeviceCreateCompute    = 18;
    private const int SlotDeviceCreateQuery      = 24;
    private const int SlotDeviceRemovedReason    = 39;
    private const int SlotContextEnd             = 28;
    private const int SlotContextGetData         = 29;
    private const int SlotContextDispatch        = 41;
    private const int SlotContextClearUavUint    = 51;
    private const int SlotContextCsSetUavs       = 68;
    private const int SlotContextCsSetShader     = 69;
    private const int SlotContextFlush           = 111;

    // Each step depends on the last and on the data, so the compiler can't fold the loop away.
    private const string Shader = @"
RWByteAddressBuffer data : register(u0);

[numthreads(256, 1, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    uint   address = ((id.y * 65536 + id.x) % 1048576) * 16;
    float4 value   = asfloat(data.Load4(address));

    [loop]
    for (uint i = 0; i < 1024; i++) {
        value = value * 0.999f + 0.001f;
    }

    data.Store4(address, asuint(value));
}";

    private static readonly Guid FactoryId = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint    ReleaseFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate IntPtr  BlobPointerFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate UIntPtr BlobSizeFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int     EnumAdapters1Fn(IntPtr self, uint index, out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int     GetDesc1Fn(IntPtr self, out AdapterDesc desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int     CreateBufferFn(IntPtr self, ref BufferDesc desc, IntPtr data, out IntPtr buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int     CreateUavFn(IntPtr self, IntPtr resource, ref UavDesc desc, out IntPtr view);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int     CreateComputeFn(IntPtr self, IntPtr code, UIntPtr size, IntPtr linkage, out IntPtr shader);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int     CreateQueryFn(IntPtr self, ref QueryDesc desc, out IntPtr query);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int     RemovedReasonFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void    EndFn(IntPtr self, IntPtr query);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int     GetDataFn(IntPtr self, IntPtr query, IntPtr data, uint size, uint flags);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void    DispatchFn(IntPtr self, uint x, uint y, uint z);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void    ClearUavUintFn(IntPtr self, IntPtr view, uint[] values);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void    CsSetUavsFn(IntPtr self, uint slot, uint count, IntPtr[] views, IntPtr counts);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void    CsSetShaderFn(IntPtr self, IntPtr shader, IntPtr instances, uint count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void    FlushFn(IntPtr self);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string  Description;
        public uint    VendorId;
        public uint    DeviceId;
        public uint    SubSysId;
        public uint    Revision;
        public UIntPtr DedicatedVideoMemory;
        public UIntPtr DedicatedSystemMemory;
        public UIntPtr SharedSystemMemory;
        public uint    LuidLowPart;
        public int     LuidHighPart;
        public uint    Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BufferDesc
    {
        public uint ByteWidth;
        public uint Usage;
        public uint BindFlags;
        public uint CpuAccessFlags;
        public uint MiscFlags;
        public uint StructureByteStride;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UavDesc
    {
        public uint Format;
        public uint ViewDimension;
        public uint FirstElement;
        public uint NumElements;
        public uint Flags;
        public uint Unused;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryDesc
    {
        public uint Query;
        public uint MiscFlags;
    }

    public sealed class GpuAdapter
    {
        public int    Index;
        public string Name;
        public long   DedicatedBytes;
        public long   SharedBytes;
        public uint   LuidLowPart;
        public int    LuidHighPart;
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid id, out IntPtr factory);

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(
        IntPtr     adapter,
        int        driverType,
        IntPtr     software,
        uint       flags,
        int[]      levels,
        uint       levelCount,
        uint       sdkVersion,
        out IntPtr device,
        out int    level,
        out IntPtr context);

    [DllImport("d3dcompiler_47.dll")]
    private static extern int D3DCompile(
        byte[]                                 source,
        UIntPtr                                size,
        [MarshalAs(UnmanagedType.LPStr)]string name,
        IntPtr                                 defines,
        IntPtr                                 include,
        [MarshalAs(UnmanagedType.LPStr)]string entry,
        [MarshalAs(UnmanagedType.LPStr)]string target,
        uint                                   flags1,
        uint                                   flags2,
        out IntPtr                             code,
        out IntPtr                             errors);

    private readonly IntPtr       device;
    private readonly IntPtr       context;
    private readonly IntPtr       shader;
    private readonly IntPtr       workBuffer;
    private readonly IntPtr       workView;
    private readonly IntPtr[]     queries = new IntPtr[Queries];
    private readonly List<IntPtr> chunks  = new List<IntPtr>();
    private readonly List<IntPtr> views   = new List<IntPtr>();
    private readonly uint[]       zero    = new uint[4];

    private readonly CreateBufferFn  createBuffer;
    private readonly CreateUavFn     createUav;
    private readonly RemovedReasonFn removedReason;
    private readonly EndFn           end;
    private readonly GetDataFn       getData;
    private readonly DispatchFn      dispatch;
    private readonly ClearUavUintFn  clearUav;
    private readonly FlushFn         flush;

    private uint   rows = 1;
    private double batchMs;
    private int    nextTouch;

    public GpuWorker(int adapterIndex)
    {
        IntPtr factory = CreateFactory();
        IntPtr adapter = IntPtr.Zero;

        try {
            Check(Method<EnumAdapters1Fn>(factory, SlotFactoryEnumAdapters1)(factory, (uint)adapterIndex, out adapter), "EnumAdapters1");

            int level;
            Check(D3D11CreateDevice(
                adapter,
                DriverTypeUnknown,
                IntPtr.Zero,
                0,
                new[] { FeatureLevel11 },
                1,
                SdkVersion,
                out device,
                out level,
                out context), "D3D11CreateDevice");
        }
        finally {
            Release(adapter);
            Release(factory);
        }

        createBuffer  = Method<CreateBufferFn>(device, SlotDeviceCreateBuffer);
        createUav     = Method<CreateUavFn>(device, SlotDeviceCreateUav);
        removedReason = Method<RemovedReasonFn>(device, SlotDeviceRemovedReason);
        end           = Method<EndFn>(context, SlotContextEnd);
        getData       = Method<GetDataFn>(context, SlotContextGetData);
        dispatch      = Method<DispatchFn>(context, SlotContextDispatch);
        clearUav      = Method<ClearUavUintFn>(context, SlotContextClearUavUint);
        flush         = Method<FlushFn>(context, SlotContextFlush);

        shader = CompileShader();

        BufferDesc bufferDesc = BufferDescFor(WorkBytes);
        UavDesc    uavDesc    = UavDescFor(WorkBytes);
        QueryDesc  queryDesc  = new QueryDesc { Query = QueryEvent };

        Check(createBuffer(device, ref bufferDesc, IntPtr.Zero, out workBuffer), "CreateBuffer");
        Check(createUav(device, workBuffer, ref uavDesc, out workView), "CreateUnorderedAccessView");

        for (int i = 0; i < Queries; i++) {
            Check(Method<CreateQueryFn>(device, SlotDeviceCreateQuery)(device, ref queryDesc, out queries[i]), "CreateQuery");
        }

        clearUav(context, workView, zero);
        Method<CsSetShaderFn>(context, SlotContextCsSetShader)(context, shader, IntPtr.Zero, 0);
        Method<CsSetUavsFn>(context, SlotContextCsSetUavs)(context, 0, 1, new[] { workView }, IntPtr.Zero);

        Calibrate();
    }

    public double BatchMs
    {
        get { return batchMs; }
    }

    public long HeldBytes
    {
        get { return chunks.Count * ChunkBytes; }
    }

    public int AddChunks(int count)
    {
        BufferDesc bufferDesc = BufferDescFor(ChunkBytes);
        UavDesc    uavDesc    = UavDescFor(ChunkBytes);
        int        added      = 0;

        for (; added < count; added++) {
            IntPtr chunk;
            int    result = createBuffer(device, ref bufferDesc, IntPtr.Zero, out chunk);

            if (result == ErrorOutOfMemory) {
                break;
            }

            Check(result, "CreateBuffer");
            chunks.Add(chunk);

            IntPtr view;
            Check(createUav(device, chunk, ref uavDesc, out view), "CreateUnorderedAccessView");
            views.Add(view);

            // Windows only places a buffer in GPU memory once the GPU uses it.
            clearUav(context, view, zero);
        }

        end(context, queries[0]);
        Wait(queries[0], false);

        return added;
    }

    private static BufferDesc BufferDescFor(long bytes)
    {
        return new BufferDesc {
            ByteWidth = (uint)bytes,
            BindFlags = BindUnorderedAccess,
            MiscFlags = MiscAllowRawViews
        };
    }

    // The GPU starts at idle clocks and speeds up under load, so the batch size is measured again
    // until it settles, with enough batches back to back to keep it at full speed.
    private void Calibrate()
    {
        double ms = TimeBatches(1);

        while (ms < CalibrateMinMs && rows < MaxRows) {
            rows = (uint)Math.Min(rows * 4L, MaxRows);
            ms   = TimeBatches(1);
        }

        for (int pass = 0; pass < CalibratePasses; pass++) {
            rows = (uint)Math.Max(1, Math.Min(MaxRows, (long)(rows * BatchTargetMs / Math.Max(ms, 0.001))));
            ms   = TimeBatches(CalibrateBatches);
        }

        batchMs = ms;
    }

    private static void Check(int result, string call)
    {
        if (result < 0) {
            throw new InvalidOperationException(string.Format("{0} failed, error 0x{1:X8}.", call, result));
        }
    }

    private void CheckDevice()
    {
        int reason = removedReason(device);

        if (reason != 0) {
            throw new InvalidOperationException(string.Format(
                "The GPU stopped taking work, error 0x{0:X8}. Windows may have reset the display driver.", reason));
        }
    }

    private IntPtr CompileShader()
    {
        byte[] text   = Encoding.ASCII.GetBytes(Shader);
        IntPtr code   = IntPtr.Zero;
        IntPtr errors = IntPtr.Zero;

        try {
            int result = D3DCompile(
                text,
                (UIntPtr)text.Length,
                "stress-gpu",
                IntPtr.Zero,
                IntPtr.Zero,
                "main",
                "cs_5_0",
                0,
                0,
                out code,
                out errors);

            if (result < 0) {
                string message = errors != IntPtr.Zero
                    ? Marshal.PtrToStringAnsi(Method<BlobPointerFn>(errors, SlotBlobGetBufferPointer)(errors))
                    : string.Empty;

                throw new InvalidOperationException(string.Format("D3DCompile failed, error 0x{0:X8}. {1}", result, message));
            }

            IntPtr bytes = Method<BlobPointerFn>(code, SlotBlobGetBufferPointer)(code);
            UIntPtr size = Method<BlobSizeFn>(code, SlotBlobGetBufferSize)(code);
            IntPtr compute;

            Check(Method<CreateComputeFn>(device, SlotDeviceCreateCompute)(device, bytes, size, IntPtr.Zero, out compute), "CreateComputeShader");
            return compute;
        }
        finally {
            Release(code);
            Release(errors);
        }
    }

    private static IntPtr CreateFactory()
    {
        Guid   id = FactoryId;
        IntPtr factory;

        Check(CreateDXGIFactory1(ref id, out factory), "CreateDXGIFactory1");
        return factory;
    }

    public void Dispose()
    {
        foreach (IntPtr view in views) {
            Release(view);
        }

        foreach (IntPtr chunk in chunks) {
            Release(chunk);
        }

        views.Clear();
        chunks.Clear();

        foreach (IntPtr query in queries) {
            Release(query);
        }

        Release(workView);
        Release(workBuffer);
        Release(shader);
        Release(context);
        Release(device);
    }

    public static List<GpuAdapter> ListAdapters()
    {
        List<GpuAdapter> adapters = new List<GpuAdapter>();
        IntPtr           factory  = CreateFactory();

        try {
            EnumAdapters1Fn enumAdapters = Method<EnumAdapters1Fn>(factory, SlotFactoryEnumAdapters1);

            for (uint index = 0; ; index++) {
                IntPtr adapter;
                int    result = enumAdapters(factory, index, out adapter);

                if (result == ErrorNotFound) {
                    break;
                }

                Check(result, "EnumAdapters1");

                try {
                    AdapterDesc desc;
                    Check(Method<GetDesc1Fn>(adapter, SlotAdapterGetDesc1)(adapter, out desc), "GetDesc1");

                    // Leaves out the Basic Render Driver and remote desktop adapters, which have no GPU of their own.
                    if ((desc.Flags & AdapterFlagSoftware) != 0 || desc.VendorId == MicrosoftVendorId) {
                        continue;
                    }

                    adapters.Add(new GpuAdapter {
                        Index          = (int)index,
                        Name           = desc.Description,
                        DedicatedBytes = (long)desc.DedicatedVideoMemory.ToUInt64(),
                        SharedBytes    = (long)desc.SharedSystemMemory.ToUInt64(),
                        LuidLowPart    = desc.LuidLowPart,
                        LuidHighPart   = desc.LuidHighPart
                    });
                }
                finally {
                    Release(adapter);
                }
            }
        }
        finally {
            Release(factory);
        }

        return adapters;
    }

    private static T Method<T>(IntPtr instance, int slot) where T : class
    {
        IntPtr table = Marshal.ReadIntPtr(instance);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, slot * IntPtr.Size), typeof(T));
    }

    private static void Release(IntPtr instance)
    {
        if (instance != IntPtr.Zero) {
            Method<ReleaseFn>(instance, SlotRelease)(instance);
        }
    }

    // Keeps up to Queries batches queued, so the GPU never waits on this thread, and returns how long
    // the GPU was kept busy. Below 100%, it stops adding batches early enough for the queue to drain
    // by the end of the busy part. Each batch is flushed, as the driver otherwise holds it back and
    // the GPU sits idle between batches.
    public double Run(int busyMs, int periodMs)
    {
        Stopwatch clock   = Stopwatch.StartNew();
        bool      isPaced = busyMs < periodMs;
        int       queued  = 0;
        int       oldest  = 0;

        TouchChunks();

        while (true) {
            if (queued == Queries) {
                Wait(queries[oldest], false);
                oldest = (oldest + 1) % Queries;
                queued--;
            }

            if (clock.Elapsed.TotalMilliseconds + (isPaced ? queued * batchMs : 0) >= busyMs) {
                break;
            }

            dispatch(context, GroupsPerRow, rows, 1);
            end(context, queries[(oldest + queued) % Queries]);
            flush(context);
            queued++;
        }

        for (; queued > 0; queued--) {
            Wait(queries[oldest], false);
            oldest = (oldest + 1) % Queries;
        }

        double busy = clock.Elapsed.TotalMilliseconds;

        if (busy < periodMs) {
            Thread.Sleep(periodMs - (int)busy);
        }

        CheckDevice();
        return busy;
    }

    private double TimeBatches(int count)
    {
        Stopwatch clock = Stopwatch.StartNew();

        for (int i = 0; i < count; i++) {
            dispatch(context, GroupsPerRow, rows, 1);
        }

        end(context, queries[0]);
        Wait(queries[0], true);

        return clock.Elapsed.TotalMilliseconds / count;
    }

    // Windows moves memory the GPU hasn't used lately out to system memory when another program
    // needs room, so every held buffer gets used again over TouchRounds periods.
    private void TouchChunks()
    {
        int count = Math.Min(views.Count, Math.Max(1, (views.Count + TouchRounds - 1) / TouchRounds));

        for (int i = 0; i < count; i++) {
            clearUav(context, views[nextTouch], zero);
            nextTouch = (nextTouch + 1) % views.Count;
        }
    }

    private static UavDesc UavDescFor(long bytes)
    {
        return new UavDesc {
            Format        = FormatR32Typeless,
            ViewDimension = UavDimensionBuffer,
            NumElements   = (uint)(bytes / 4),
            Flags         = BufferUavFlagRaw
        };
    }

    private void Wait(IntPtr query, bool spin)
    {
        while (true) {
            int result = getData(context, query, IntPtr.Zero, 0, 0);

            if (result == 0) {
                return;
            }

            if (result != 1) {
                CheckDevice();
                Check(result, "GetData");
            }

            if (spin) {
                Thread.SpinWait(100);
            }
            else {
                Thread.Sleep(1);
            }
        }
    }
}
'@

# Named after a hash of the source, as a loaded type can't be replaced, so an edited copy of this
# script still runs in the same session.
$sha      = [System.Security.Cryptography.SHA256]::Create()
$hash     = -join ($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($source))[0..3] | ForEach-Object { $_.ToString("x2") })
$typeName = "GpuWorker$hash"

if (-not ($typeName -as [type])) {
    Add-Type -TypeDefinition $source.Replace("GpuWorker", $typeName) -Language CSharp
}

$workerType = $typeName -as [type]
$adapters   = @($workerType::ListAdapters())

if ($adapters.Count -eq 0) {
    Write-Error "No GPU found that Direct3D 11 can use."
    exit 1
}

if ($Adapter -lt 0) {
    $gpu = $adapters | Sort-Object DedicatedBytes -Descending | Select-Object -First 1
}
else {
    $gpu = $adapters | Where-Object { $_.Index -eq $Adapter } | Select-Object -First 1

    if ($null -eq $gpu) {
        Write-Error ("There is no GPU {0}. The GPUs are: {1}." -f
            $Adapter, (($adapters | ForEach-Object { "$($_.Index) $($_.Name)" }) -join ", "))
        exit 1
    }
}

# The same rule HEALTH uses: a discrete GPU's own memory, or an integrated GPU's own and shared together.
$isDiscrete = $gpu.DedicatedBytes -ge $IntegratedMaxBytes
$totalBytes = if ($isDiscrete) { $gpu.DedicatedBytes } else { $gpu.DedicatedBytes + $gpu.SharedBytes }
$instance   = "luid_0x{0:X8}_0x{1:X8}_*" -f $gpu.LuidHighPart, $gpu.LuidLowPart

if ($adapters.Count -gt 1) {
    Write-Host "GPUs, for -Adapter:"

    foreach ($entry in $adapters) {
        Write-Host ("  {0}  {1}, {2:0.0} GB of its own" -f $entry.Index, $entry.Name, ($entry.DedicatedBytes / 1GB))
    }
}

Write-Host ("Using {0}, {1}, with {2:0.0} GB of GPU memory as HEALTH counts it." -f
    $gpu.Name, $(if ($isDiscrete) { "discrete" } else { "integrated" }), ($totalBytes / 1GB))

# Windows' own GPU memory counters, which, unlike Get-Counter, have the same names in every language.
function Get-FreePercent {
    $usage = @(Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory -Verbose:$false |
        Where-Object { $_.Name -like $instance })

    if ($usage.Count -eq 0) {
        throw "Windows isn't reporting GPU memory use for $($gpu.Name)."
    }

    $used = ($usage | Measure-Object DedicatedUsage -Sum).Sum

    if (-not $isDiscrete) {
        $used += ($usage | Measure-Object SharedUsage -Sum).Sum
    }

    return 100.0 * ($totalBytes - $used) / $totalBytes
}

function Show-State([string] $label) {
    $line = "{0}: GPU busy {1:0}% of the time" -f $label, (100.0 * $busyMs / [math]::Max(1, $elapsedMs))

    if ($MemoryFreePercent -gt 0) {
        $line += ", holding {0:0.0} GB of GPU memory, {1:0}% free" -f ($worker.HeldBytes / 1GB), (Get-FreePercent)
    }

    Write-Host $line
}

# Adds memory in steps of half what's missing, as Windows takes a moment to count what was added,
# and stops short of holding more than the whole GPU, which would only mean it went to system memory.
function Add-Memory {
    while ($worker.HeldBytes -lt $totalBytes) {
        $free = Get-FreePercent

        if ($free -le $MemoryFreePercent) {
            return
        }

        $missing = ($free - $MemoryFreePercent) / 100 * $totalBytes
        $count   = [int][math]::Max(1, [math]::Floor($missing / $workerType::ChunkBytes / 2))

        if ($worker.AddChunks($count) -lt $count) {
            Write-Warning "The GPU refused more memory, so holding what was allocated."
            return
        }
    }

    Write-Warning "Holding as much as the whole GPU without reaching the target, so holding what was allocated."
}

$worker    = $null
$busyMs    = 0.0
$elapsedMs = 0.0
$clock     = [System.Diagnostics.Stopwatch]::StartNew()

try {
    $worker = New-Object $typeName $gpu.Index
    Write-Verbose ("Each batch of GPU work takes about {0:0.0} ms." -f $worker.BatchMs)

    if ($MemoryFreePercent -gt 0) {
        Write-Host ("Filling GPU memory until {0}% is free. {1:0}% is free now." -f $MemoryFreePercent, (Get-FreePercent))
        Add-Memory
        Write-Host ("Holding {0:0.0} GB of GPU memory, {1:0}% free." -f ($worker.HeldBytes / 1GB), (Get-FreePercent))
    }

    Write-Host "Running at $Percent% for $Seconds seconds. Ctrl+C stops it early."

    $busyPeriodMs = [int]($PeriodMs * $Percent / 100)
    $lastReport   = 0.0
    $clock.Restart()

    while ($clock.Elapsed.TotalSeconds -lt $Seconds) {
        $started    = $clock.Elapsed.TotalMilliseconds
        $busyMs    += $worker.Run($busyPeriodMs, $PeriodMs)
        $elapsedMs += $clock.Elapsed.TotalMilliseconds - $started

        if ($clock.Elapsed.TotalSeconds - $lastReport -ge $ReportSeconds) {
            $lastReport = $clock.Elapsed.TotalSeconds

            # Tops up memory that other programs got Windows to take back, as stress-memory.ps1 does.
            if ($MemoryFreePercent -gt 0) {
                Add-Memory
            }

            Show-State "Running"
            $busyMs    = 0.0
            $elapsedMs = 0.0
        }
    }
}
finally {
    if ($null -ne $worker) {
        $worker.Dispose()
    }

    Write-Host "Stopped after $([int]$clock.Elapsed.TotalSeconds) seconds, and released the GPU memory."
}
