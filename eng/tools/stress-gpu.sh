#!/bin/bash

# Keeps the GPU busy, and can fill its memory, for trying the GPU rules in the HEALTH view. See
# "Stress Testing" in README.md.
#
# Builds a small Metal program with swiftc from the Xcode Command Line Tools and runs it as
# taskmon-stress-gpu, the name HEALTH shows as the cause. The GPU shares system memory on Apple
# silicon, so filling GPU memory also raises memory pressure. The program and the memory are removed
# when the time is up or on Ctrl+C.

set -e
set -o pipefail

seconds=120
percent=100
memory_free_percent=0

usage() {
    echo "Usage: $0 [OPTIONS]"
    echo ""
    echo "Options:"
    echo "  --seconds <n>               How long to run. Default: 120"
    echo "  --percent <n>               How busy to keep the GPU. GPU busy has no threshold in HEALTH, so this"
    echo "                              shows in the GPU figures without changing the status. Default: 100"
    echo "  --memory-free-percent <n>   Also fill GPU memory until this much of it is free, and keep it there."
    echo "  -h, --help                  Display this help message."
    exit 1
}

while [[ "$#" -gt 0 ]]; do
    case "$1" in
        --seconds) seconds="$2"; shift ;;
        --percent) percent="$2"; shift ;;
        --memory-free-percent) memory_free_percent="$2"; shift ;;
        -h|--help) usage ;;
        *) echo "Unknown option: $1"; usage ;;
    esac
    shift
done

if [[ ! "$seconds" =~ ^[0-9]+$ || "$seconds" -lt 1 || "$seconds" -gt 86400 ]]; then
    echo "--seconds must be from 1 to 86400."
    exit 1
fi

if [[ ! "$percent" =~ ^[0-9]+$ || "$percent" -lt 1 || "$percent" -gt 100 ]]; then
    echo "--percent must be from 1 to 100."
    exit 1
fi

if [[ ! "$memory_free_percent" =~ ^[0-9]+$ || "$memory_free_percent" -gt 95 ]]; then
    echo "--memory-free-percent must be from 1 to 95."
    exit 1
fi

if [[ "$(uname)" != "Darwin" || "$(uname -m)" != "arm64" ]]; then
    echo "This uses Metal on Apple silicon. On Windows, use stress-gpu.ps1."
    exit 1
fi

if ! xcrun --find swiftc > /dev/null 2>&1; then
    echo "This needs the Xcode Command Line Tools, to build its GPU program: xcode-select --install"
    exit 1
fi

folder=$(mktemp -d "${TMPDIR:-/tmp}/taskmon-stress-gpu.XXXXXX")
worker=""
started=false

stop_worker() {
    if [[ -n "$worker" ]]; then
        kill "$worker" 2>/dev/null || true
        wait "$worker" 2>/dev/null || true
    fi

    rm -rf "$folder"

    if [[ "$started" == true ]]; then
        echo "Stopped after $SECONDS seconds, and released the GPU memory."
    fi
}

trap stop_worker EXIT
trap 'exit 130' INT TERM

# The work goes to the GPU in short batches, as macOS stops GPU work that runs for several seconds,
# and that keeps the desktop working too. Each batch is timed again until the GPU's clocks settle,
# as it starts at idle clocks and speeds up under load.
cat > "$folder/stress-gpu.swift" <<'SWIFT'
import Foundation
import IOKit
import Metal

let batchTargetMs    = 20.0
let calibrateBatches = 10
let calibrateMinMs   = 5.0
let calibratePasses  = 3
let chunkBytes       = 256 * 1024 * 1024
let maxGroups        = 1 << 22
let periodMs         = 1000.0
let queued           = 4
let reportMs         = 10_000.0
let threadsPerGroup  = 256
let touchRounds      = 10
let workBytes        = 16 * 1024 * 1024

// Each step depends on the last and on the data, so the compiler can't fold the loop away.
let shader = """
    #include <metal_stdlib>
    using namespace metal;

    kernel void spin(device float4 *data [[buffer(0)]], uint id [[thread_position_in_grid]])
    {
        uint   index = id % 1048576;
        float4 value = data[index];

        for (uint i = 0; i < 1024; i++) {
            value = value * 0.999f + 0.001f;
        }

        data[index] = value;
    }
    """

func fail(_ message: String) -> Never {
    FileHandle.standardError.write(Data((message + "\n").utf8))
    exit(1)
}

func now() -> Double {
    Double(DispatchTime.now().uptimeNanoseconds) / 1_000_000
}

final class GpuWorker {
    let device:     MTLDevice
    let queue:      MTLCommandQueue
    let pipeline:   MTLComputePipelineState
    let work:       MTLBuffer
    let groupWidth: Int

    var batchMs   = 0.0
    var chunks    = [MTLBuffer]()
    var groups    = 1
    var nextTouch = 0

    init() {
        guard let device = MTLCreateSystemDefaultDevice(), let queue = device.makeCommandQueue() else {
            fail("No Metal GPU found.")
        }

        guard let work = device.makeBuffer(length: workBytes, options: .storageModePrivate) else {
            fail("The GPU refused memory for its work.")
        }

        let pipeline: MTLComputePipelineState

        do {
            let library = try device.makeLibrary(source: shader, options: nil)

            guard let function = library.makeFunction(name: "spin") else {
                fail("The GPU program has no spin kernel.")
            }

            pipeline = try device.makeComputePipelineState(function: function)
        }
        catch {
            fail("The GPU program didn't compile: \(error)")
        }

        self.device   = device
        self.queue    = queue
        self.pipeline = pipeline
        self.work     = work
        groupWidth    = min(threadsPerGroup, pipeline.maxTotalThreadsPerThreadgroup)

        calibrate()
    }

    var heldBytes: Int {
        chunks.count * chunkBytes
    }

    // Memory the GPU hasn't used isn't counted as in use, so each buffer is filled as it's added.
    // Returns how many buffers the GPU took.
    func addChunks(_ count: Int) -> Int {
        let commandBuffer = makeCommandBuffer()

        guard let blit = commandBuffer.makeBlitCommandEncoder() else {
            fail("Metal couldn't make a blit encoder.")
        }

        var added = [MTLBuffer]()

        while added.count < count, let chunk = device.makeBuffer(length: chunkBytes, options: .storageModePrivate) {
            blit.fill(buffer: chunk, range: 0..<chunkBytes, value: 1)
            added.append(chunk)
        }

        blit.endEncoding()
        commandBuffer.commit()
        commandBuffer.waitUntilCompleted()

        if commandBuffer.error != nil {
            return 0
        }

        chunks += added
        return added.count
    }

    private func calibrate() {
        var ms = timeBatches(1)

        while ms < calibrateMinMs && groups < maxGroups {
            groups = min(groups * 4, maxGroups)
            ms     = timeBatches(1)
        }

        for _ in 0..<calibratePasses {
            groups = max(1, min(maxGroups, Int(Double(groups) * batchTargetMs / max(ms, 0.001))))
            ms     = timeBatches(calibrateBatches)
        }

        batchMs = ms
    }

    private func check(_ commandBuffer: MTLCommandBuffer) {
        if let error = commandBuffer.error {
            fail("The GPU stopped taking work: \(error.localizedDescription)")
        }
    }

    private func encodeBatch(_ commandBuffer: MTLCommandBuffer) {
        guard let encoder = commandBuffer.makeComputeCommandEncoder() else {
            fail("Metal couldn't make a compute encoder.")
        }

        encoder.setComputePipelineState(pipeline)
        encoder.setBuffer(work, offset: 0, index: 0)
        encoder.dispatchThreadgroups(
            MTLSize(width: groups * threadsPerGroup / groupWidth, height: 1, depth: 1),
            threadsPerThreadgroup: MTLSize(width: groupWidth, height: 1, depth: 1))
        encoder.endEncoding()
    }

    private func makeCommandBuffer() -> MTLCommandBuffer {
        guard let commandBuffer = queue.makeCommandBuffer() else {
            fail("Metal couldn't make a command buffer.")
        }

        return commandBuffer
    }

    // Keeps up to queued batches in flight, so the GPU never waits on this thread, and returns how
    // long the GPU was kept busy. Below 100%, it stops adding batches early enough for them to finish
    // by the end of the busy part.
    func run(busyMs: Double) -> Double {
        let start   = now()
        let isPaced = busyMs < periodMs
        var pending = [MTLCommandBuffer]()

        touchChunks()

        while true {
            if pending.count == queued {
                let oldest = pending.removeFirst()
                oldest.waitUntilCompleted()
                check(oldest)
            }

            if now() - start + (isPaced ? Double(pending.count) * batchMs : 0) >= busyMs {
                break
            }

            let commandBuffer = makeCommandBuffer()
            encodeBatch(commandBuffer)
            commandBuffer.commit()
            pending.append(commandBuffer)
        }

        for commandBuffer in pending {
            commandBuffer.waitUntilCompleted()
            check(commandBuffer)
        }

        let busy = now() - start

        if busy < periodMs {
            usleep(useconds_t((periodMs - busy) * 1000))
        }

        return busy
    }

    private func timeBatches(_ count: Int) -> Double {
        let start = now()
        var last: MTLCommandBuffer?

        for _ in 0..<count {
            let commandBuffer = makeCommandBuffer()
            encodeBatch(commandBuffer)
            commandBuffer.commit()
            last = commandBuffer
        }

        last?.waitUntilCompleted()

        if let last = last {
            check(last)
        }

        return (now() - start) / Double(count)
    }

    // macOS can move memory the GPU hasn't used lately out of the way when another program needs
    // room, so every held buffer gets used again over touchRounds periods.
    private func touchChunks() {
        if chunks.isEmpty {
            return
        }

        let commandBuffer = makeCommandBuffer()

        guard let blit = commandBuffer.makeBlitCommandEncoder() else {
            fail("Metal couldn't make a blit encoder.")
        }

        for _ in 0..<min(chunks.count, max(1, (chunks.count + touchRounds - 1) / touchRounds)) {
            blit.fill(buffer: chunks[nextTouch], range: 0..<chunkBytes, value: 1)
            nextTouch = (nextTouch + 1) % chunks.count
        }

        blit.endEncoding()
        commandBuffer.commit()
    }
}

// The same figures HEALTH uses: GPU memory in use against the wired limit, or against Metal's
// recommended working set when that isn't set.
func gpuMemory(_ worker: GpuWorker) -> (total: Double, freePercent: Double) {
    // 0 is the default main port.
    let service = IOServiceGetMatchingService(0, IOServiceMatching("IOAccelerator"))

    guard service != 0 else {
        fail("macOS isn't reporting GPU memory use.")
    }

    defer {
        IOObjectRelease(service)
    }

    guard let value = IORegistryEntryCreateCFProperty(service, "PerformanceStatistics" as CFString, kCFAllocatorDefault, 0),
          let statistics = value.takeRetainedValue() as? [String: Any] else {
        fail("macOS isn't reporting GPU memory use.")
    }

    let allocated = (statistics["Alloc system memory"] as? NSNumber)?.int64Value ?? 0
    let inUse     = (statistics["In use system memory"] as? NSNumber)?.int64Value ?? 0

    var wiredLimitMb: Int32 = 0
    var size                = MemoryLayout<Int32>.size

    if sysctlbyname("iogpu.wired_limit_mb", &wiredLimitMb, &size, nil, 0) != 0 {
        wiredLimitMb = 0
    }

    var total = wiredLimitMb > 0
        ? Int64(wiredLimitMb) * 1024 * 1024
        : Int64(worker.device.recommendedMaxWorkingSetSize)

    if total <= 0 {
        total = allocated
    }

    total = max(total, inUse)

    return total > 0
        ? (Double(total), 100.0 * Double(total - inUse) / Double(total))
        : (0, 100.0)
}

// Adds memory in steps of half what's missing, as macOS takes a moment to count what was added,
// and stops short of holding more than the whole GPU.
func addMemory(_ worker: GpuWorker, _ target: Double) {
    while Double(worker.heldBytes) < gpuMemory(worker).total {
        let memory = gpuMemory(worker)

        if memory.freePercent <= target {
            return
        }

        let missing = (memory.freePercent - target) / 100 * memory.total
        let count   = max(1, Int(missing / Double(chunkBytes) / 2))

        if worker.addChunks(count) < count {
            print("The GPU refused more memory, so holding what was allocated.")
            return
        }
    }

    print("Holding as much as the whole GPU without reaching the target, so holding what was allocated.")
}

func gigabytes(_ bytes: Int) -> String {
    String(format: "%.1f", Double(bytes) / 1024 / 1024 / 1024)
}

setvbuf(stdout, nil, _IOLBF, 0)

let arguments = CommandLine.arguments

guard arguments.count == 4,
      let seconds = Double(arguments[1]),
      let percent = Double(arguments[2]),
      let memoryFreePercent = Double(arguments[3]) else {
    fail("Usage: taskmon-stress-gpu <seconds> <percent> <memory-free-percent>")
}

func percentFree(_ worker: GpuWorker) -> Int {
    Int(gpuMemory(worker).freePercent.rounded())
}

let worker = GpuWorker()

print("Using \(worker.device.name), with \(gigabytes(Int(gpuMemory(worker).total))) GB of GPU memory as HEALTH counts it.")

if memoryFreePercent > 0 {
    print("Filling GPU memory until \(Int(memoryFreePercent))% is free. \(percentFree(worker))% is free now.")
    addMemory(worker, memoryFreePercent)
    print("Holding \(gigabytes(worker.heldBytes)) GB of GPU memory, \(percentFree(worker))% free.")
}

print("Running at \(Int(percent))% for \(Int(seconds)) seconds. Ctrl+C stops it early.")

let start      = now()
var lastReport = start
var busyMs     = 0.0
var elapsedMs  = 0.0

while now() - start < seconds * 1000 {
    let periodStart = now()
    busyMs    += worker.run(busyMs: periodMs * percent / 100)
    elapsedMs += now() - periodStart

    if now() - lastReport >= reportMs {
        lastReport = now()

        // Tops up memory that other programs got macOS to take back.
        if memoryFreePercent > 0 {
            addMemory(worker, memoryFreePercent)
        }

        var line = "Running: GPU busy \(Int((100 * busyMs / max(1, elapsedMs)).rounded()))% of the time"

        if memoryFreePercent > 0 {
            line += ", holding \(gigabytes(worker.heldBytes)) GB of GPU memory, \(percentFree(worker))% free"
        }

        print(line)
        busyMs    = 0
        elapsedMs = 0
    }
}
SWIFT

echo "Building the GPU program."
xcrun swiftc -O -o "$folder/taskmon-stress-gpu" "$folder/stress-gpu.swift"

SECONDS=0
started=true

"$folder/taskmon-stress-gpu" "$seconds" "$percent" "$memory_free_percent" &
worker=$!

status=0
wait "$worker" || status=$?
worker=""

exit "$status"
