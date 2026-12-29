# Contributing to taskmon

Thanks for your interest in improving taskmon. This page covers what you need to know before opening
a pull request.

## Before you start

- For anything bigger than a small fix, open an issue first so the approach can be agreed before you
  put time into it.
- Pull requests target the `main` branch.

## Building and testing

Setup, build, test, publish and debugging instructions are in the README's
[Development Guide](../README.md#development-guide). In short:

| | macOS and Linux | Windows |
|---|---|---|
| Build | `./build.sh` | `.\build.ps1` |
| Test | `./test.sh` | `.\test.ps1` |
| Check style | `./style.sh` | `.\style.ps1` |

taskmon runs on **macOS (Apple Silicon)**, **Windows** and **Linux**. A normal build only compiles
your own platform's `#if` code. On macOS and Linux, `./check-platforms.sh` compiles all three
platforms' code paths as a check. On Windows, `./build-linux.ps1` compiles the Linux ones. CI builds
and tests all three platforms, with Windows and Linux on both x64 and ARM64, so make sure every
`build-` job passes on your pull request.

## Code style

Follow [docs/CODING_STYLE.md](../docs/CODING_STYLE.md). The short version:

- Your IDE picks up [`.editorconfig`](../.editorconfig) for line endings, indentation, braces and
  naming.
- Class members go in a fixed order: fields, events, constructors, then properties and methods in
  one A–Z list.
- A declaration with four or more parameters, or a call with four or more arguments, puts each one
  on its own line, indented four spaces; a wrapped call's statement has a blank line either side.
  `dotnet run eng/tools/wrap-parameters.cs -- <path>` and `wrap-calls.cs` do it for you.
- Related declarations and assignments are aligned in columns; put a blank line between lines that
  shouldn't share a column. `dotnet run eng/tools/align-columns.cs -- <path>` fixes the alignment.
  Don't run a whole-file reformat (`dotnet format whitespace`, IDE "Reformat Code"), because it
  removes it.
- Native calls belong in the `Task.Monitor.Interop.Mach`, `Task.Monitor.Interop.Win32` and
  `Task.Monitor.Interop.Linux` projects, with calls that work the same on macOS and Linux in
  `Task.Monitor.Interop.Unix`. Platform code goes in `.MacOS.cs` / `.Windows.cs` / `.Linux.cs`
  partial files, with code that macOS and Linux share in `.Unix.cs`.

## Dependencies

taskmon takes **no third-party runtime dependencies**. A small CPU and memory footprint is a core
design goal, so please don't add NuGet packages to application projects. Test projects use xUnit
and Moq.

## Pull request checklist

- [ ] Builds and tests pass on macOS, Windows and Linux (CI).
- [ ] New behaviour has tests in the matching project under `tests/`.
- [ ] Code follows [docs/CODING_STYLE.md](../docs/CODING_STYLE.md), and `./style.sh` (or `.\style.ps1`) passes.
- [ ] No new third-party runtime dependencies.
- [ ] The README is updated if you changed command-line options, configuration, themes or layouts.

## Releases

Releases are cut by the maintainer from git tags. See [docs/RELEASING.md](../docs/RELEASING.md).
