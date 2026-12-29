# Coding Style

This guide describes how C# code in taskmon is written and laid out. Where a rule can be expressed
in [`.editorconfig`](../.editorconfig) it lives there and your IDE applies it; this document covers
the rest and explains the intent behind both.

The reference file is
[`src/taskmon/Gui/Controls/Processes/ProcessControl.cs`](../src/taskmon/Gui/Controls/Processes/ProcessControl.cs).
When in doubt, make new code look like it.

## Tooling

- **`./style.sh`** (macOS and Linux) or **`.\style.ps1`** (Windows) at the repo root checks the whole
  solution: `dotnet format style` plus the member-ordering, wrapping and column-alignment checks
  below. Run it before opening a pull request; CI runs it too.
- **`.editorconfig`** at the repo root covers line endings (LF), encoding (UTF-8), indentation
  (4 spaces), brace placement, naming and language preferences. Rider, Visual Studio and VS Code
  pick it up automatically.
- **Don't run `dotnet format whitespace` or an IDE "Reformat Code" on whole files.** The default
  formatter collapses the column alignment described below. `dotnet format style` is safe.
- **[`eng/tools/reorder-members.cs`](../eng/tools/reorder-members.cs)** applies
  [Member ordering](#member-ordering), skipping the exempt types listed there. It reports any file
  it can't safely reorder (split `#if` blocks) so you can order it by hand. From the repo root:

  ```bash
  dotnet run eng/tools/reorder-members.cs -- --dry-run src/taskmon   # report only
  dotnet run eng/tools/reorder-members.cs -- src/taskmon             # rewrite files
  ```

- **[`eng/tools/wrap-parameters.cs`](../eng/tools/wrap-parameters.cs)** puts the parameters of a
  declaration with four or more parameters on their own lines (see [Wrapping](#wrapping)). Run it
  before `align-columns.cs`, which then lines the parameter names up. From the repo root:

  ```bash
  dotnet run eng/tools/wrap-parameters.cs -- --dry-run src/taskmon   # report only
  dotnet run eng/tools/wrap-parameters.cs -- src/taskmon             # rewrite files
  ```

- **[`eng/tools/wrap-calls.cs`](../eng/tools/wrap-calls.cs)** puts the arguments of a call with
  four or more arguments on their own lines and adds the blank lines around its statement (see
  [Wrapping](#wrapping)). Run it before `align-columns.cs`. From the repo root:

  ```bash
  dotnet run eng/tools/wrap-calls.cs -- --dry-run src/taskmon        # report only
  dotnet run eng/tools/wrap-calls.cs -- src/taskmon                  # rewrite files
  ```

- **[`eng/tools/align-columns.cs`](../eng/tools/align-columns.cs)** applies
  [Column alignment](#column-alignment). It only ever changes spaces within a line. From the repo
  root:

  ```bash
  dotnet run eng/tools/align-columns.cs -- --dry-run src/taskmon     # report only
  dotnet run eng/tools/align-columns.cs -- src/taskmon               # rewrite files
  ```

## Files and namespaces

- One top-level type per file, named after the type.
- File-scoped namespaces (`namespace Task.Monitor.System.Services.Cpu;`) that match the folder path.
- Large types are split into **partial files** named `Type.Concern.cs`, e.g.
  `ProcessControl.Columns.cs`, `DiskService.DiskMetrics.Windows.cs`.
- Prefer putting nested types that are more than a few lines in their own partial file
  (`ProcessControl.ProcessListViewItem.cs`). Small private helper types can stay in the field region
  of the main file.

## Member ordering

Members are laid out top to bottom in four regions:

| # | Region | Order within the region |
|---|---|---|
| 1 | Fields (constants, `readonly`, mutable) and nested types | Grouped by meaning, not alphabetical. |
| 2 | Events | A–Z. |
| 3 | Constructors | Declaration order. |
| 4 | Properties and methods | **One A–Z list**, ignoring case. |

Region 4 is a single alphabetical list regardless of member kind, access level, `static` or
`override`: a public property, a private method and a protected override sit side by side purely
by name.

```csharp
public sealed class ExampleControl : Control
{
    private const int Gutter = 1;

    private readonly AppConfig appConfig;
    private readonly ListView  listView;

    private bool frozen;

    public event EventHandler<int>? SelectionChanged;

    public ExampleControl(ISystemTerminal terminal, AppConfig appConfig) : base(terminal)
    {
        this.appConfig = appConfig;
        listView       = new ListView(terminal);
    }

    public string FooterText { get; set; } = string.Empty;   // F

    private ListView? GetTargetControl() => ...                // G

    public override bool HasFocus => ...                       // H

    protected override void OnDraw() { ... }                   // O

    protected override void OnLoad() { ... }

    private void UpdateItems() { ... }                         // U
}
```

Details:

- Overloads keep their relative order.
- Comments, attributes and `#if` lines directly above a member move with it.
- Local functions stay inside the member that uses them.
- In partial types, each file is ordered on its own. Members never move between files.
- Platform variants of the same member (`#if __APPLE__` / `#if __WIN32__` / `#if __LINUX__` /
  `#if __UNIX__`) stay together as one unit at that member's position.
- In a test class, a [canary test](#canary-tests) (`<Type>_Canary_Test`) comes first in region 4,
  ahead of the A–Z list.

Exempt from alphabetical ordering:

- **Property-only data classes** (`*Metrics`, `*Specs`, `*Device`, `ProcessEntry`). Their
  properties stay in groups that mean something, such as current, average and maximum values.
  A class with any methods, such as `AppConfig` or `Theme`, is ordered like any other.
- **Enums.** Order can carry meaning (e.g. `ProcessControl.Columns` is used as an index).
- **Primary constructor parameters.**

## Formatting

### Braces

- Types, methods, properties, indexers, events and local functions: brace on a **new line**.
- Control blocks (`if`, `for`, `foreach`, `while`, `switch`, `try`, `lock`, `using`), lambdas,
  property accessors and object initializers: brace on the **same line**.
- `else`, `catch` and `finally` start a new line after the closing brace.
- Always use braces for control blocks, even single statements.

```csharp
private void Refresh()
{
    if (frozen) {
        return;
    }

    try {
        Draw();
    }
    catch (Exception ex) {
        ExceptionHelper.LogException(ex);
    }
}
```

### Column alignment

Consecutive related declarations, assignments, initializers and switch arms are aligned in columns.
Separate unrelated groups with a blank line.

```csharp
private readonly ServiceController serviceController;
private readonly AppConfig         appConfig;
private readonly ListView          sortView;

sortView = new ListView(terminal) {
    Visible  = mode == ControlMode.SortSelection,
    TabStop  = true,
    TabIndex = 1
};

sortColumn = appConfig.SortColumn switch {
    Statistics.Pid     => Columns.Pid,
    Statistics.Process => Columns.Process,
                     _ => Columns.Cpu
};
```

What lines up:

| Lines | Columns |
|---|---|
| Fields and events | The name, then the `=` |
| Properties | The name, then the `{` or `=>` |
| Parameters, one per line | The name (a modifier such as `out` counts as part of the type), then the `=` of a default value |
| Locals | The `=` only, since their types differ. A `using` or `const` local starts its own group. |
| Assignments and object initializer members | The operator, right-aligned so the values after `=` and `+=` line up |
| Enum members | The `=` |
| Switch expression arms | The `=>`, with a bare `_` arm right-aligned against it |

A group is a run of the same kind of line on consecutive lines at the same indent. A comment line
doesn't end it; a blank line, an attribute line, an `#if` or any other statement does. **If a line
shouldn't share its neighbours' column, put a blank line between them** rather than leaving it
unaligned, typically before an outlier that would push the whole group far to the right:

```csharp
sortView.X      = X;
sortView.Y      = Y;
sortView.Width  = SortControlWidth;
sortView.Height = Height;

sortView.ColumnHeaders[0].Width = SortControlWidth - 2;
```

A column sits one space past the longest entry, or further right if a line in the group is already
further right; the check never asks for a column to be pulled left. That lets the property groups of
a data class share one column across blank lines. A member that spans lines is aligned by its first
line. Lines holding two members, such as `X = 1, Y = 2,`, are left as they are.

### Wrapping

- Break long ternaries before `?` and `:`.
- Break fluent chains before `.`, one call per line.
- Expression-bodied members that don't fit on one line break after `=>`.
- A method, constructor, operator, indexer, local function, delegate or record with **four or more
  parameters** puts each parameter on its own line, indented four spaces in from the declaration.
  The `(` ends the first line and the `)` follows the last parameter. Shorter lists may be wrapped
  the same way. Lambdas aren't affected.
- A call with **four or more arguments**, including `new X(...)` and `: base(...)`, is wrapped the
  same way, one argument per line. An argument that spans lines, such as a lambda, moves as a whole.
- The statement holding such a call has a **blank line before and after it**, except next to a
  brace: none is needed when the line before ends with `{` or starts with `}`, when the line after
  starts with `}`, or after a `case` label. A comment directly above the statement stays with it.

```csharp
private static List<string> AddedKeyLines(
    Template? template,
    string    sectionName,
    string    key,
    string    value,
    string    newLine)
{
    ...
}

AppendBlankLines(text, newLine);

AppendTemplateSection(
    text,
    section,
    template,
    templateSection,
    newLine);

return text.ToString();
```

```csharp
int commandLineWidth = total + ColumnCommandlineWidth < processViewWidth
    ? processViewWidth - total
    : ColumnCommandlineWidth;

processView.ColumnHeaders
    .Add(new ListViewColumnHeader(Columns.Process.GetTitle()))
    .Add(new ListViewColumnHeader(Columns.Pid.GetTitle()));

public T GetService<T>() where T : ISystemService =>
    (T)allServices.Single(srv => srv.GetType() == typeof(T));
```

### Blank lines

- One blank line between members. No blank line straight after a type's opening brace.
- Blank lines inside methods separate logical steps.

## Naming

| Element | Style | Example |
|---|---|---|
| Types, methods, properties, events | PascalCase | `ProcessControl`, `OnDraw`, `HeaderText` |
| Interfaces | `I` + PascalCase | `ISystemService` |
| Constants | PascalCase | `SortControlWidth` |
| Private fields, `static readonly` included | camelCase, **no underscore** | `appConfig`, `numberOfProcesses`, `pulseInterval` |
| Parameters, locals | camelCase | `serviceController` |
| Test methods | `Member_Expected_Behaviour` with underscores | `ShouldRefresh_Restarts_The_Interval_After_Firing` |

Interop code is the exception: Win32 and Mach constants, structs and struct fields keep their
native SDK names (`PDH_CSTATUS_NEW_DATA`), so they can be checked against the platform headers.

## Language usage

- **Explicit types** over `var`. Use `var` only when the type is anonymous or long and obvious.
- Target-typed `new()` and collection expressions (`[]`) are preferred for fields and initializers.
- Use `this.` only to tell a field apart from a parameter with the same name, typically in
  constructors.
- Seal classes that aren't designed for inheritance.
- No `#region`s.
- No XML doc comments. Use `//` comments to explain *why* something is done when the code can't say
  it. Write them as full sentences.
- Mark known follow-up work with `// TODO: <what and why>`.

## Platform-specific code

taskmon builds on macOS (Apple Silicon), Windows and Linux. The symbols `__APPLE__`, `__WIN32__` and
`__LINUX__` are defined per OS in [`eng/Preprocessor.props`](../eng/Preprocessor.props), and macOS
and Linux also define `__UNIX__` for the code they share. A build with no platform symbol, or with
`__UNIX__` missing on macOS or Linux or present on Windows, stops at an `#error` in
[`PlatformGuard.cs`](../src/Task.Monitor.Cli.Utils/PlatformGuard.cs).

Linux implements every service, mostly by reading `/proc` and `/sys`, with systemd, udev and the
package managers for the rest. A `// TODO: Linux - ...` comment marks code that hasn't been tried on
the hardware it's for, and says which.

- Native calls are declared only in the Interop projects: `Task.Monitor.Interop.Mach` (macOS),
  `Task.Monitor.Interop.Win32` (Windows), `Task.Monitor.Interop.Linux` (Linux) and
  `Task.Monitor.Interop.Unix` (macOS and Linux). They hold `[DllImport]` signatures, structs and
  enums that match native layouts, and the constants passed to them. A COM or NVAPI method reached
  through a function pointer is declared there as a one-line stub that makes the call. Nothing else
  goes in Interop: no parsing, conversion, caching, retries, range checks, logging or diagnostic
  text.
- A call goes in `Interop.Unix` when it works the same on macOS and Linux. In practice that means
  the runtime's `libSystem.Native` exports (`SystemNative_*`), which take the shim's own structs and
  `PAL_` constants rather than libc's. Its files are wrapped in `#if __UNIX__`, so only macOS and
  Linux code can use it. A call only Linux makes goes in `Interop.Linux`. A call only macOS makes
  stays in `Interop.Mach`: macOS libraries, libc calls whose structs have macOS layouts, and shim
  exports that only work there, such as `SystemNative_Sysctl`, which fails with `ENOTSUP` on Linux.
- Managed wrappers over those calls, such as `CFConvert`, `PropertyList` or `WmiClient`, live in
  `Task.Monitor.System/Native`, namespace `Task.Monitor.System.Native`, with the platform suffixes.
  The ownership scopes (`CFScope`, `KernelHandleScope` and the rest) and the error helpers
  (`ErrorCodes`, `PInvokeErrorHelpers`) live there too. A wrapper with a single caller that encodes
  that caller's own rules goes with the caller instead. `Task.Monitor.Cli.Utils` has no native code.
- Platform implementations go in partial files suffixed `.MacOS.cs`, `.Windows.cs` or `.Linux.cs`,
  with the whole body wrapped in `#if __APPLE__`, `#if __WIN32__` or `#if __LINUX__`. Code that
  macOS and Linux share goes in a `.Unix.cs` partial wrapped in `#if __UNIX__`.
- Name every platform explicitly. Don't pick a platform with `#else` or a negated condition
  (`#if !__WIN32__`), and don't combine platform symbols (`#if __WIN32__ || __LINUX__`,
  `#if __APPLE__ || __LINUX__`), apart from the one case below. A platform with no code then fails
  to compile instead of quietly running another platform's.
- `#if __APPLE__ || __WIN32__` is allowed for a feature Linux deliberately doesn't have, such as
  copying from the About screen, when the code is the same on macOS and Windows. Don't write that
  code twice. Put it in the shared file, or wrap a whole shared file in the condition when Linux
  uses none of it. Code that differs still goes in `.MacOS.cs` and `.Windows.cs`. When Linux has the
  feature too, give each platform its own arm.
- macOS and Linux share code only through `__UNIX__`: a `.Unix.cs` file, or an `#elif __UNIX__`
  arm in a shared file (`#if __WIN32__ ... #elif __UNIX__ ... #endif`). Share only code that is
  POSIX and the same on both. When they differ, each gets its own `.MacOS.cs` and `.Linux.cs` file
  or arm. Windows never shares a condition with Linux: when both need the same code, write it in each
  branch.
- In any one build a member is defined in one file: the shared file, the `.Unix.cs` file or the
  platform's own file. To give macOS and Linux different code later, move the member out of
  `.Unix.cs` into both `.MacOS.cs` and `.Linux.cs`.
- Logic that two or more services share goes in `Task.Monitor.System.Services/Common`, namespace
  `Task.Monitor.System.Services.Common`, with the same platform suffixes. Examples are `PdhQuery`
  on Windows, `AppBundle` on macOS, `ProcFs` on Linux, and the platform-neutral `CounterRate`. Code
  that belongs to one feature stays in that feature's folder even when another service uses it: the
  Service Control Manager calls live in `WindowsServices`, and Drivers uses them from there. Logic one
  service shares between its own platforms goes in that service's shared file instead (e.g.
  `DiskService.cs`).
- Keep `#if` blocks around whole members. Inside a method body, keep them short.
- When only one platform implements a feature that shared code calls, declare a `partial` method in
  the shared file and put each other platform's fallback stub in its own platform file.
- A feature only one platform has, such as Windows services or launchd services, is compiled only
  on that platform. Its types, service, controls and tests go in files with that platform's suffix,
  each wrapped in its symbol, with no stubs on the other platforms. Shared code that names any of
  them does so inside the same `#if`, `using` lines included, because the namespace doesn't exist
  on the other platforms. Don't keep it compiling elsewhere with stubs or a `SupportsX` flag. Its
  strings stay in the shared resource files, which have no `#if`.
- Give every platform an implementation of a `partial void` hook, even an empty one with a TODO.
  C# silently drops calls to a `partial void` method that has no implementation, so a missing
  platform compiles and does nothing.
- When `.Unix.cs` code needs a step that differs between macOS and Linux, declare it as a
  `private partial` method in the `.Unix.cs` file and implement it in `.MacOS.cs` and `.Linux.cs`.
  With the access modifier written out, C# requires an implementation, so a missing one fails to
  compile.

A normal build only compiles the host platform's code. On macOS and Linux, `./check-platforms.sh`
compiles all three platforms' code paths, each into its own folder under `artifacts/platform-check`,
leaving the normal build alone. From PowerShell, `./build-win32.ps1` and `./build-linux.ps1` compile
one platform's code paths into the normal output folders. Either way it's a compile check: the output
isn't runnable on the host. CI builds and tests all three platforms, with Windows and Linux on both
x64 and ARM64, so check the `build-windows`, `build-windows-arm64`, `build-macos`, `build-linux` and
`build-linux-arm64` jobs before merging.

## Logging

The log is the first thing to read when taskmon misbehaves on someone else's machine, so each
service records what it found and whether the native calls it depends on worked when it starts.

- **Start-up lines** use `Trace.WriteLine` and start with the service's type name:
  `<ServiceName>: <what> <OK | FAILED | NOT FOUND | SKIPPED> [detail]`. NOT FOUND is something
  expected to be missing, such as a vendor's driver on another vendor's GPU; FAILED is something that
  should have worked.

  ```text
  GpuService: DXGI CreateDXGIFactory1 OK
  GpuService: adapter 0 NVIDIA GeForce RTX 4070 SUPER, 10DE:2783, Discrete, 11997 MB, driver 32.0.16.1088 (7-22-2026)
  ThermalService: ADL NOT FOUND, atiadlxx.dll is not installed
  ThermalService: ACPI Thermal Zones FAILED, IEnumWbemClassObject::Next 0x80041003 (Access denied)
  ```

- `WorkerService` writes `<ServiceName>: starting` before `OnStart` and `<ServiceName>: started in
  N ms` after the first sample. Checks that only happen on the first sample go inside
  `if (IsFirstCycle)`.
- **Describe error codes** with `ErrorCodes.Describe`, which gives `5 (Access is denied.)` for a
  Win32 error or errno and `0x800007D5 (No data to return.)` for an HRESULT, NTSTATUS, PDH or IOReturn
  code. On macOS, use `ErrorCodes.DescribeKernReturn` for a `kern_return_t`.
- **Code that runs every sample** reports failures with the `PInvokeErrorHelpers.TraceOnce…` and
  `TraceEx.WriteLineOnce` helpers, so a failure that repeats is written once. Don't key them on a
  value that changes every sample, such as a PID; summarise those on the first sample instead.
- **Rediscovery logs changes only.** Work repeated on a timer (re-probing providers, rescanning
  lists) writes nothing unless the result differs from what was last logged.
- **Never log** serial numbers, MAC addresses, IP addresses or user names: people attach the log
  to bug reports. Models, part numbers and driver versions are fine.

## Dependencies

taskmon takes **no third-party runtime dependencies**. Keeping the CPU and memory footprint of the
Native AOT binary low is a core design goal; see the README's
[Dependencies](../README.md#dependencies) section. Test projects may use xUnit and Moq.

## Tests

- xUnit (`[Fact]`, `[Theory]`) and Moq.
- Every application project has a matching test project in `tests/`, with folders mirroring the
  source project.
- Test classes are `sealed` and named `<TypeUnderTest>Tests`.
- Test classes follow the same [member ordering](#member-ordering). Test names start with the member
  under test, so A–Z keeps each member's tests together. Don't group tests with section-header
  comments (`// ---- Scrolling ----`); if a group needs its own setup, give it its own test class.
- Comments in tests explain the behaviour being guarded, not the mechanics of the assertion.
- A test of one platform's code goes in a `.Windows.cs`, `.MacOS.cs` or `.Linux.cs` partial, or is a
  `[SkippableFact]` with `[SupportedOSPlatform("...")]`, which skips it on the other platforms. A
  test of code that macOS and Linux share goes in a `.Unix.cs` partial. A test of code that only macOS
  and Windows have goes in the shared test file, inside `#if __APPLE__ || __WIN32__`.
- A test that needs hardware or software a machine may not have starts with `Skip.If` or
  `Skip.IfNot`, naming what's missing.

### Canary tests

A canary test pins the number of public instance properties on a type, so a property added later
fails a test until it is also added to the tests that are meant to cover every property.

```csharp
[Fact]
public void HealthEvent_Canary_Test() =>
    Assert.Equal(8, CanaryTestHelper.GetPropertyCount<HealthEvent>());
```

- **Add one beside any test that covers every property of a type**: a defaults or set/get test, a
  round trip through a file, a parser that fills every field, or settings read from and written to
  the config file. Put it in the same test class, named `<Type>_Canary_Test`, and keep it in a
  `.Windows.cs`, `.MacOS.cs`, `.Linux.cs` or `.Unix.cs` file when the test it guards is there. It is
  the first test in the class: the reorder tool puts it ahead of the A–Z list, after the fields and
  constructors.
- **Don't add one** where a test checks only the fields one source fills, such as a parser for a
  type whose other properties are set elsewhere; it would fail for properties the test was never
  meant to cover.
- **When a canary fails**, add the new property to the tests it guards first, then raise the count.
  Never raise the count on its own: the canary then passes while the new property goes untested.
- Inherited properties are counted, so a property added to a base class such as `Control` fails the
  canary of every control and screen as well as `Control_Canary_Test`. Check each derived type's
  defaults test for the new property.
- The same idea applies to anything else that must stay in step with its tests;
  `TaskMon_Actions_Canary_Test` counts the `IAction` classes.
