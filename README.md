<h1>
  <img src="./docs/images/app_icon.png" alt="Task Monitor icon" height="40" align="left" />
  Task Monitor
</h1>
<p><b>System and process monitoring for the terminal.</b> A modern TUI task monitor for macOS, Windows and Linux, with 24-bit color charts, GPU metrics and deep process analysis: a terminal replacement for Task Manager and Activity Monitor. Free and open source, with no Pro tier and no account.</p>
<p><b>New in 2.0:</b> HEALTH, THERMALS, DISK SPACE, STARTUP, APPS, SERVICES, DRIVERS and SYSTEM INFO views, a Layout Designer for the SUMMARY screen, and 10 languages.</p>

[![Homebrew](https://img.shields.io/badge/homebrew-orange?style=flat-square&logo=homebrew&logoColor=white)](#macos-on-apple-silicon)
[![Chocolatey](https://img.shields.io/badge/chocolatey-blue?style=flat-square&logo=chocolatey&logoColor=white)](#windows-on-x64-and-arm64)

[![macOS](https://img.shields.io/badge/mac%20os-000000?style=for-the-badge&logo=macos&logoColor=F0F0F0)](#macos-on-apple-silicon)
[![Windows](https://img.shields.io/badge/Windows-0078D6?style=for-the-badge&logo=windows&logoColor=white)](#windows-on-x64-and-arm64)
[![Linux](https://img.shields.io/badge/Linux-FCC624?style=for-the-badge&logo=linux&logoColor=black)](#linux-on-x64-and-arm64)

![Task Monitor terminal application showing charts and processes](./docs/images/taskmon_main.jpg)
<p align="center"><i>The customizable main UI showing CPU, GPU, Memory, Processes and Health views, with theme Tokyo Night.</i></p>

## More than a process list

Task Monitor goes beyond CPU, memory and a list of processes. It shows what every chip is doing, explains why the machine is slow, and keeps a record of what went wrong.

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="./docs/images/perf-cpu.jpg" width="100%" alt="Task Monitor PERFORMANCE view with a chart for each of 12 CPU cores, an overall CPU chart, kernel and user time, and CPU specifications">
      <p><b>Every core, every chip</b><br>A chart for each logical core, with live speed, tasks, threads and kernel and user time, beside panels for memory, GPU, disks, network and, on a Mac, the Neural Engine.</p>
    </td>
    <td width="50%" valign="top">
      <img src="./docs/images/perf-gpu.jpg" width="100%" alt="Task Monitor PERFORMANCE view for the GPU, with utilization, dedicated GPU memory and GPU memory charts, and power draw, frequency and throttling figures">
      <p><b>The GPU, front and center</b><br>Utilization, GPU memory and power draw, charted live, with frequency and throttling on Apple Silicon. Ideal for watching a local LLM at work.</p>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="./docs/images/diskspace-results.jpg" width="100%" alt="Task Monitor DISK SPACE view with a heat map of the largest folders and a list of the largest files on the drive">
      <p><b>Find what's filling the drive</b><br>Scan a drive or folder for a heat map of its biggest folders and a list of its largest files. It only reads, so nothing is ever deleted by accident.</p>
    </td>
    <td width="50%" valign="top">
      <img src="./docs/images/proc-list.jpg" width="100%" alt="Task Monitor PROCESSES view listing processes with CPU, GPU, memory, disk and power columns, and the details of the selected process below">
      <p><b>Now, average and peak</b><br>CPU, GPU, memory, disk and power for every process, each with average and peak columns, and its threads and loaded modules a keypress away.</p>
    </td>
  </tr>
</table>

## Features

### Highlights

- **Perfect for HomeLab and Local LLM monitoring**
- **No sudo or administrator privilege required**

### Real-Time System Monitoring

- Live updates of CPU, GPU, memory, swap, disk I/O and Network I/O.
- High resolution charts in 24-bit color.
- Switch layouts (`F4`) to focus charts on specific system metrics.
- Ships with 13 built-in layouts. Design custom layouts using the Layout Designer (`F2` Setup function).
- Customize update interval (default 1500ms).

### Real-Time Process Monitoring

- View Process, Pid, User, Priority, CPU%, Avg CPU%, Max CPU%, Threads, GPU%, Avg GPU%, Max GPU%, Memory, Avg Memory, Max Memory, Disk MB/s, Avg Disk MB/s, Max Disk MB/s, Power and Command Path.
- Process list formatted similar to the original **htop** and **top**.
- Process CPU% defaults to Irix mode (individual core saturation) for *nix systems (`i` to toggle on/off).
- Process deep dive (`→`) to view process detail, live thread times, loaded libraries (system and user) and handles.
- **Module Analysis**: Full dynamic and static library enumeration for selected process.
- Freeze process list updates (`z`).

### Process Management

- Filter by process name, description, username, command path or PID (`f`).
- Sort the process list by any visible column (`s`).
- Quick sort by CPU%, GPU% or Memory (`p`, `g` or `m` respectively).
- Toggle process sorting between ascending (using the `a` key) and descending (using the `d` key).
- Multiple process selection (`x` toggle show checkboxes, `spacebar` for selection, `u` to uncheck all selections).
- Select and terminate multiple processes simultaneously, including child processes (`k`).
- Navigate scrollable lists using the &#x2193;, &#x2191; arrow keys and `Pg Up` and `Pg Down` keys.

### Health

- Show which system resource is under pressure and why (`HEALTH` menu).
- Resource status of OK, Warning or Critical, based on utilization, saturation and errors.
- Show the processes most likely causing the issue (`Enter` to open the process).
- History of recent health events.
- Detect application windows that stop responding (Windows).
- List crashes, hangs and hardware errors recorded by the system in the last 24 hours.
- Linux: reports come from the system journal, and include processes killed for running out of memory. Your account needs to be in the `adm` or `systemd-journal` group to see them all.
- Footer status showing the highest `HEALTH` level (OK, Warning or Critical) in its status color.
- Customize all health thresholds in `taskmon.ini`.

### Thermals

- Live temperature charts (`THERMALS` menu).
- No kernel driver required.
- Windows: NVMe / SATA drives (SMART), NVIDIA (NVAPI) and AMD (ADL) GPUs and ACPI thermal zones. CPU die temperature is not read (requires a signed kernel helper driver).
- macOS: CPU, GPU and drive temperatures, fan speeds and thermal pressure.
- Linux: CPU, GPU, drive, memory module and motherboard temperatures and fan speeds from the kernel's `hwmon` drivers, NVIDIA GPUs (NVML) and thermal zones.
- Current temperature shown on the CPU, GPU and Disk performance panels, where it can be read.

### Power

- GPU power draw on the performance panels, and whole-system power while on battery.
- Windows: NVIDIA (NVML) and AMD (ADL) GPUs, and NVMe drive rated peak power. CPU package power is not read (requires a kernel driver).
- macOS: CPU, GPU, Neural Engine and whole-system power on Apple Silicon.
- Linux: NVIDIA (NVML) and other GPUs whose driver reports it. CPU package and memory power require sudo on most machines.
- Process power usage rating (`Very Low` to `Very High`, similar to Task Manager) as a process list column. Per-process watts are not read.

### Disk Space

- Scan a drive or folder for a heat map of the biggest folders and a list of the largest files (`DISK SPACE` menu).
- Choose a drive or custom path and start scanning (`s`), or cancel a running scan (`c`).
- Read-only scan. Nothing is changed, moved or deleted.
- Disk Space pane for SUMMARY layouts.

### Startup

- List applications configured to run at logon, with publisher, type, enabled/disabled state and command (`STARTUP` menu).
- Windows: `Run` / `RunOnce` registry keys, per-user and all-users Startup folders, and scheduled tasks that run at logon or boot.
- macOS: Open at Login items, app login helpers, and launch agents and daemons.
- Linux: desktop autostart entries (`~/.config/autostart` and `/etc/xdg/autostart`) and systemd user units.
- Enable or disable the selected entry immediately (`spacebar`), similar to Task Manager.
- Windows machine-wide entries and most scheduled tasks require administrator privilege. `RunOnce` entries can't be disabled.
- macOS changes are made as launchd overrides (`launchctl enable` / `disable`) and take effect at the next login or boot.
- macOS launch daemons require sudo. Open at Login items are changed in System Settings, and items with *Allow in the Background* switched off must be allowed there first.
- System Settings doesn't show launchd overrides, so its switch stays on for items disabled by taskmon.
- Linux changes to autostart entries are made in your own `~/.config/autostart`. Disabling a systemd unit that is enabled for every user requires sudo.

### Apps

- List installed applications, with version, publisher, install date, size, scope and location (`APPS` menu).
- Windows: programs registered under the Uninstall registry keys, for all users (Machine) and the current user (User).
- macOS: application bundles in `/Applications`, `/System/Applications` and `~/Applications`.
- Linux: desktop applications, with details from the package that installed them (deb, RPM, pacman, snap or Flatpak).
- Filter (`f`), sort (`s`) and refresh (`r` or `F5`) the list.
- Read-only. Nothing is installed, updated or removed.

### Services

- List services, with status and start type (`SERVICES` menu).
- Windows: show service names and startup parameters, not just generic `svchost.exe` entries.
- Windows: start or stop the selected service immediately (`spacebar`). Checked services are running or starting, unchecked services are stopped or stopping.
- Windows: most services require administrator privilege to start or stop. Services with running dependents, or that refuse a stop request, are left running with the reason shown.
- macOS: launchd agents and daemons. View only.
- Linux: systemd services, for the system and the current user. View only.

### Drivers

- List drivers, with version, status, start type and path (`DRIVERS` menu).
- Windows: kernel and file system drivers, with running status and start type (Boot Start, System Start, Automatic, Manual or Disabled).
- macOS: kernel extensions (`.kext`) in `/System/Library/Extensions` and `/Library/Extensions`, with loaded status.
- Linux: kernel modules, both loaded and built into the kernel.
- Filter (`f`), sort (`s`) and refresh (`r` or `F5`) the list.
- Read-only. Nothing is loaded, unloaded or changed.

### System Info

- Display full hardware and OS specifications, including machine, OS, CPU, every memory module, GPU, Neural Engine (macOS), physical disks (with volumes) and network adapters (`SYSTEM INFO` menu).

### Themes and Configuration

- **Multiple Themes**: Ships with 25 popular, modern 24-bit color themes.
- Switch to the next theme (`F3`).
- Modern terminal detection to support color desaturation.
- **Customize Configuration**: Manage configuration settings using the (`F2`) Setup function. Interactive UI for modifying and saving settings.

### Languages

- British English (default), US English, Brazilian Portuguese, Danish, Dutch, French, German, Italian, Polish and Spanish.
- Language selected from system settings, or using the (`F2`) Setup function (see [Language](https://taskmon.io/docs/setup/#language)).

### Cross-Platform Native Performance

- Platform-specific optimizations using C APIs (Win32, Mach kernel) and the Linux kernel's `/proc` and `/sys`.
- .net native build with small memory footprint.
- Zero third-party dependencies on libraries such as ncurses.

## Installation

Note: taskmon does NOT require the .net SDK or runtime to be installed on any platform to run. The application is a native-code, self-contained executable on all platforms.

### macOS on Apple Silicon

[![Homebrew](https://img.shields.io/badge/homebrew-orange?style=flat-square&logo=homebrew&logoColor=white)](#macos-on-apple-silicon)
The easiest way to install on macOS ARM64 (Apple Silicon) is using homebrew:

```bash
brew tap jchas2/taskmon
brew trust jchas2/taskmon
brew install taskmon
```

To update to the latest version:

```bash
brew update
brew upgrade taskmon
```

Task Monitor does not require sudo permission on MacOS for system monitoring, however some system process detail won't be available unless run with sudo.

### Windows on x64 and ARM64

[![Chocolatey](https://img.shields.io/badge/chocolatey-blue?style=flat-square&logo=chocolatey&logoColor=white)](#windows-on-x64-and-arm64)
The easiest way to install on Windows is using Chocolatey:

```powershell
choco install taskmon
```

To update to the latest version:

```powershell
choco upgrade taskmon
```

### Windows (Direct Download)

- [Windows x64](https://github.com/jchas2/taskmon/releases/latest)
- [Windows ARM64](https://github.com/jchas2/taskmon/releases/latest)

After downloading:
1. Extract the archive
2. Run PowerShell or Command Prompt, then run `.\taskmon.exe`

Task Monitor does not require elevated permission on Windows for system monitoring, however some system process detail won't be available unless run as Administrator.

### Linux on x64 and ARM64

[![Homebrew](https://img.shields.io/badge/homebrew-orange?style=flat-square&logo=homebrew&logoColor=white)](#linux-on-x64-and-arm64)
The easiest way to install on Linux is using [Homebrew](https://brew.sh), on these distributions and others based on them:

| Distribution | Versions | Build tools Homebrew needs |
|--------------|----------|----------------------------|
| Debian and Ubuntu | Debian 13 or later, Ubuntu 24.04 or later | `sudo apt install build-essential procps curl file git` |
| Fedora | 40 or later | `sudo dnf group install development-tools`<br>`sudo dnf install procps-ng curl file` |
| RHEL, AlmaLinux, Rocky Linux and CentOS Stream | 10 or later | `sudo dnf group install 'Development Tools'`<br>`sudo dnf install procps-ng curl file` |
| Arch Linux | Current | `sudo pacman -S base-devel procps-ng curl file git` |

Install the build tools, then [Homebrew](https://brew.sh) if you don't have it, then Task Monitor:

```bash
brew tap jchas2/taskmon
brew trust jchas2/taskmon
brew install taskmon
```

To update to the latest version:

```bash
brew update
brew upgrade taskmon
```

Older versions with glibc 2.28 or later, such as Ubuntu 22.04, Debian 12 and RHEL 9, work too, but Homebrew also downloads its own `gcc` and `glibc` there, which take several hundred MB. Distributions that don't use glibc, such as Alpine, aren't supported.

`sudo` doesn't usually look in Homebrew's folder, so to run Task Monitor with sudo, use `sudo "$(command -v taskmon)"`. The notes on settings, the ICU library and sudo at the end of the next section apply here too.

### Linux (Build from Source)

Task Monitor can also be built from source on Linux.

It is developed and tested on Ubuntu 26.04. Install the build tools, then build and install the native executable:

```bash
sudo apt install git dotnet-sdk-10.0 clang zlib1g-dev
git clone https://github.com/jchas2/taskmon.git
cd taskmon
./publish.sh
sudo install -m 755 src/taskmon/bin/Release/net10.0/linux-x64/publish/taskmon /usr/local/bin/
```

On ARM64, use `linux-arm64` in place of `linux-x64`. On other distributions, install the [.NET 10.0 SDK](https://learn.microsoft.com/dotnet/core/install/linux), `clang` and the zlib headers with your package manager.

To update to the latest version, run `git pull` in the `taskmon` folder, then the last two commands again.

Settings are kept in `~/.config/taskmon`, and logs in `~/.local/state/taskmon`.

Task Monitor uses the ICU library, if it's installed, to show numbers and dates in your language's format. It is `libicu` on Fedora and RHEL, `icu` on Arch, and a versioned name such as `libicu76` on Debian and Ubuntu. Without it, Task Monitor runs in the same [languages](#languages), but numbers, day names and month names are in English, and accented letters sort after Z.

Task Monitor does not require sudo on Linux for system monitoring, however CPU package and memory power, and the disk use of other users' processes, won't be available unless run with sudo.

## Usage

Task Monitor supports the following commands on startup. Note these commands can also be configured using the F2 Setup function, and saved to configuration for next run.

| Command | What it does |
|---------|--------------|
| `taskmon` | Start Task Monitor with configuration defaults. |
| `taskmon --gpu-only` | Automatically monitor GPU resources on startup. |
| `taskmon --cpu-only` | Automatically monitor CPU resources on startup. |
| `taskmon --pid <pid>` | Automatically monitor the pid nnn on startup. |
| `taskmon --username <username>` | Automatically monitor all processes running under user username on startup. |
| `taskmon --process <processname>` | Automatically monitor all processes with matching processname on startup. |
| `taskmon --delay <delay>` | Use <delay> in milliseconds between chart and process updates. |
| `taskmon --theme <theme>` | Load a theme <theme> from the available themes. Eg: `taskmon --theme "Dracula Official"` |
| `taskmon --theme-help` | Show the list of theme names available for the `--theme` option. |
| `taskmon --lang <code>` | Show the screens in the language <code> for this session. Eg: `taskmon --lang de`. See [Language](https://taskmon.io/docs/setup/#language). |
| `taskmon --lang-help` | Show the list of language codes available for the `--lang` option. |
| `taskmon --debug` | Signal a debug break on startup and wait for a debugger to attach. |
| `taskmon -v`, `taskmon --version` | Print version information and exit. |
| `taskmon --help` | Show help and usage information. |

## Configuration

Task Monitor stores settings in `taskmon.ini`, with separate folders for custom themes and SUMMARY layouts. Manage settings using the (`F2`) Setup function, or edit `taskmon.ini` by hand. Full configuration details are in the [Task Monitor Docs](https://taskmon.io/docs/).

| Topic | Docs |
| :--- | :--- |
| Config, log and event file locations | [Where Task Monitor keeps its files](https://taskmon.io/docs/getting-started/#files) |
| Upgrading from version 1 | [Upgrading from version 1](https://taskmon.io/docs/getting-started/#upgrading) |
| Environment variables | [Environment variables](https://taskmon.io/docs/getting-started/#environment) |
| Setup and `taskmon.ini` | [Setup](https://taskmon.io/docs/setup/) and [Editing taskmon.ini](https://taskmon.io/docs/setup/#editing-ini) |
| Language | [Language](https://taskmon.io/docs/setup/#language) |
| Theme files | [Themes](https://taskmon.io/docs/setup/#themes) |
| Layout files | [Layout Designer](https://taskmon.io/docs/layout-designer/) and [Layout files](https://taskmon.io/docs/layout-designer/#layout-files) |
| Health thresholds | [Changing the thresholds](https://taskmon.io/docs/health/#thresholds) |

## Development Guide

This section covers everything you need to know to build, test, debug, and contribute to `taskmon`.

### Prerequisites

*   [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or newer.
*   A compatible OS and Architecture:
    *   **macOS**: Apple Silicon (`osx-arm64`). *Intel Macs (`osx-x64`) are not supported.*
    *   **Windows**: x64 (`win-x64`) or ARM64 (`win-arm64`).
    *   **Linux**: x64 (`linux-x64`) or ARM64 (`linux-arm64`). Publishing a native executable also needs `clang` and the zlib headers (`sudo apt install clang zlib1g-dev` on Debian and Ubuntu).

### Building the Project

The repository includes cross-platform build scripts in the root directory that wrap the underlying .NET CLI commands and engineering scripts (`eng/`).

**macOS and Linux (Bash):**
```bash
./build.sh
```

**Windows (PowerShell):**
```powershell
.\build.ps1
```

By default, these scripts perform a clean build using the `Debug` configuration. Under the hood, they invoke `eng/build.sh` or `eng/build.ps1`. 
You can pass custom arguments to the underlying scripts:
*   `--clean`: Clean the solution.
*   `--restore`: Restore NuGet packages.
*   `--build`: Build the solution.
*   `-c <config>`: Specify configuration (e.g., `Release`).

### Running Tests

The project uses **xUnit** and **Moq** for testing. Test projects are located in the `tests/` directory.

To run the full test suite:

**macOS and Linux:**
```bash
./test.sh
```

**Windows:**
```powershell
.\test.ps1
```
*(This is equivalent to running `./eng/build.sh --test`)*

### Checking Code Style

To check the whole solution against [docs/CODING_STYLE.md](docs/CODING_STYLE.md):

**macOS and Linux:**
```bash
./style.sh
```

**Windows:**
```powershell
.\style.ps1
```
*(This is equivalent to running `./eng/build.sh --style`)*

It runs five checks and reports every problem before failing:
*   `dotnet format style`: naming, `using` order and other `.editorconfig` rules.
*   `eng/tools/reorder-members.cs --check`: member ordering in `src/`, `tests/` and `eng/tools/`.
*   `eng/tools/wrap-parameters.cs --check`: declarations with four or more parameters, one to a line.
*   `eng/tools/wrap-calls.cs --check`: calls with four or more arguments, one to a line.
*   `eng/tools/align-columns.cs --check`: column alignment of related lines.

To fix what one of the tools reports, run it without `--check`, such as `dotnet run eng/tools/reorder-members.cs -- <file-or-directory>`.

### Checking Other Platforms

A normal build only compiles the code for the OS it runs on. To compile the Windows, macOS and Linux code paths together, whatever your OS:

**macOS and Linux:**
```bash
./check-platforms.sh
```
*(This is equivalent to running `./eng/build.sh --check-platforms`)*

Each platform builds into its own folder under `artifacts/platform-check`, so your normal build is left alone. From PowerShell, `./build-win32.ps1` and `./build-linux.ps1` check one platform each. These are compile checks: the output isn't meant to run. See [Platform-specific code](docs/CODING_STYLE.md#platform-specific-code).

### Stress Testing

The scripts in `eng/tools` put the machine under real load, for trying the `HEALTH` view. Each one stops by itself after 120 seconds, which is long enough to see a Warning, then a Critical, then the status clear. `--seconds` or `-Seconds` changes that, and Ctrl+C stops one early.

**Windows:**
| Command | What it tries |
| :--- | :--- |
| `.\eng\tools\stress-cpu.ps1` | CPU reaches Critical, and the run queue rises. Runs below normal priority. |
| `.\eng\tools\stress-cpu.ps1 -Percent 93` | CPU reaches Warning but not Critical. |
| `.\eng\tools\stress-memory.ps1 -AvailablePercent 8` | Memory reaches Warning. Use `4` for Critical. |
| `.\eng\tools\stress-memory.ps1 -CommitPercent 92` | Commit reaches Warning without using physical memory. Other programs can fail to start close to the limit. |
| `.\eng\tools\stress-memory.ps1 -Gb 40 -Churn` | Hard faults, with a `-Gb` above the size of physical memory. The machine will be slow. |
| `.\eng\tools\stress-disk.ps1` | Disk latency reaches Warning on a fast SSD. `-Threads 256` goes further, and a slower disk reaches it sooner. |
| `.\eng\tools\stress-gpu.ps1` | GPU busy reaches about 100%. GPU busy has no threshold, so the status stays OK. `-Percent 50` holds it at about half. |
| `.\eng\tools\stress-gpu.ps1 -MemoryFreePercent 8` | GPU reaches Warning for VRAM free, with the script named as the cause. GPU memory has no Critical. Windows charges the memory against the commit limit too, so Commit can reach Warning as well. On an integrated GPU it fills system memory. With more than one GPU, `-Adapter` picks which, from the list it prints. |
| `.\eng\tools\stress-hang.ps1` | Apps reaches Warning, then Critical, with the window's process named as the cause. |
| `.\eng\tools\stress-crash.ps1` | A real crash report appears under Recent events within a minute, and stays for the lookback period. |
| `.\eng\tools\stress-readonly-volume.ps1` | Mounts a nearly full read-only VHD, which HEALTH should ignore. Add `-Writable` to mount it writable, which HEALTH should flag as Critical. Needs an elevated PowerShell. |

**macOS:**
| Command | What it tries |
| :--- | :--- |
| `./eng/tools/stress-cpu.sh` | CPU reaches Critical, and the load average rises. Runs at a lower priority. |
| `./eng/tools/stress-cpu.sh --percent 93` | CPU reaches Warning but not Critical. |
| `./eng/tools/stress-memory.sh --level warn` | Memory reaches Warning, using the `memory_pressure` tool. |
| `sudo ./eng/tools/stress-memory.sh --level critical --simulate` | Memory reaches Critical without using any memory. `--simulate` needs `sudo`. |
| `./eng/tools/stress-memory.sh --level critical` | Real pressure up to the critical level. macOS can stop the tool and other apps to free memory, so Memory may only reach Warning. |
| `./eng/tools/stress-disk.sh` | Disk writes only, as shell tools can't bypass the file cache for reads. A fast SSD can stay under the latency Warning. |
| `./eng/tools/stress-disk.sh --threads 64` | Disk latency reaches Warning on a fast SSD. |
| `./eng/tools/stress-gpu.sh` | GPU busy reaches about 100%, and the status stays OK. It builds a small Metal program first, which needs the Xcode Command Line Tools. On a Mac without fans, a longer run such as `--seconds 600` can reach the GPU heat limit Warning. |
| `./eng/tools/stress-gpu.sh --memory-free-percent 8` | GPU reaches Warning for GPU memory free. The GPU shares system memory, so memory pressure rises too. |
| `./eng/tools/stress-crash.sh` | A real crash report appears under Recent events within a minute, and stays for the lookback period. |

**Linux:**
| Command | What it tries |
| :--- | :--- |
| `./eng/tools/stress-cpu.sh` | CPU reaches Critical, and the load average rises. A laptop can reach its heat limit too. |
| `./eng/tools/stress-disk.sh --path ~ --threads 64 --file-mb 32` | Disk latency reaches Warning on a fast SSD. `--path` matters, as the default temp folder is often kept in memory. |

The memory, GPU and crash scripts are for macOS and Windows only.

In `HEALTH`, the likely cause shows as `powershell` on Windows, or `pwsh` in PowerShell 7. On macOS it shows as `yes` for the CPU script, `dd` for the disk script, `memory_pressure` for the memory script and `taskmon-stress-gpu` for the GPU script. On Linux it shows as `yes` for the CPU script and `stress-disk.sh` for the disk script. A tool started with `sudo` only shows if Task Monitor is too.

### Publishing

To build self-contained, Native AOT-compiled binaries for release:

**macOS and Linux:**
```bash
./publish.sh
```

**Windows:**
```powershell
.\publish.ps1
```
*(This cleans, builds, and publishes using the `Release` configuration).*

`publish.ps1` builds for x64. For Windows ARM64, run `.\eng\build.ps1 -restore -publish -config Release -runtime win-arm64`.

The output will be located in `src/taskmon/bin/Release/net10.0/<runtime>/publish/`.

### Debugging

To debug the CLI application, you can instruct it to pause on startup and wait for a debugger to attach. This is useful when issues
or behaviors can't be reproduced in IDE consoles, or are specific to the terminal host (i.e. Powershell, conhost, Terminal, Ghostty, etc).

1.  Run the application with the `--debug` flag:
    ```bash
    taskmon --debug
    ```
2.  The application will print its Process ID (PID) and wait:
    `Waiting for debugger attach to Pid 12345`
3.  Attach your IDE's debugger to the specified PID.
4.  Once attached, the application will trigger a `Debugger.Break()` and you can step through the code.

### Writing Code / Project Structure

*   **Interop Layer**: All native OS calls are declared in `Task.Monitor.Interop.Mach` (macOS), `Task.Monitor.Interop.Win32` (Windows), `Task.Monitor.Interop.Linux` (Linux) and `Task.Monitor.Interop.Unix` (calls that work the same on macOS and Linux): P/Invoke signatures, native structs and constants only. If you need to add a new OS metric, define the signatures here and put any managed wrapper over them in `Task.Monitor.System/Native`.
*   **System Abstraction**: The `Task.Monitor.System` project consumes the Interop layer to provide cross-platform models (e.g., `SystemStatistics`, `ProcessInfo`). The TUI rendering framework also lives in this library.
*   **System Services**: The `Task.Monitor.System.Services` components run in the background, monitoring system resources and sensors and publishing updated snapshots to the UI layer.
*   **UI/CLI**: The `taskmon` project contains the main application logic, rendering, and terminal UI layouts.
*   **Themes/Layouts**: Custom terminal themes and layouts are stored as embedded resources in `src/taskmon/Assets/`.
*   **Test Projects**: There is a matching test project for every application project.

### Dependencies
This project contains no dependencies on third party .net libraries. The early iterations of the system layer functionality used
a number of libraries and the memory footprint for the tool quickly climbed to several hundred MB. Keeping the CPU and memory footprint as low as possible for a .net native application is a key design goal.

## Acknowledgments

- The original `htop` https://github.com/htop-dev/htop
- MacOS `top` https://github.com/apple-open-source/macos/tree/master/top
- `macmon` https://github.com/vladkens/macmon - used as a reference for power metrics across Apple Silicon implementations.
- The .net framework authors https://github.com/dotnet
- The WinForms authors: the TUI framework design in this project was modeled on the WinForms object and eventing models, to provide a clean, simple API for working with the underlying terminal. 
