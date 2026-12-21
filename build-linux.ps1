#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Builds the taskmon solution with the Linux (__LINUX__) code paths compiled in,
    from a non-Linux host (e.g. macOS or Windows).

.DESCRIPTION
    eng/Preprocessor.props selects the platform preprocessor constant from the BUILD HOST
    OS: on macOS it defines __APPLE__, on Windows __WIN32__, on Linux __LINUX__. A normal
    `dotnet build` on a Mac or a Windows PC therefore never compiles the __LINUX__ partials
    and never catches regressions inside `#if __LINUX__` blocks (missing usings, renamed
    members, etc.).

    This script overrides DefineConstants with __LINUX__ and __UNIX__ (a global MSBuild
    property, which replaces the host-selected value) so the Linux surface of every project,
    and the .Unix.cs code it shares with macOS, is actually compiled. __APPLE__ and __WIN32__
    are left undefined, so their partials are excluded.

    This is a COMPILE CHECK only: the produced binaries are not meant to run on the host.
    On macOS or Linux, `./eng/build.sh --check-platforms` compiles all three platforms
    without overwriting the normal build output.

    Any additional arguments are forwarded verbatim to `dotnet build`
    (e.g. -c Release, -v q, --no-restore).

.EXAMPLE
    ./build-linux.ps1
    ./build-linux.ps1 -c Release
    ./build-linux.ps1 -v q
#>

$ErrorActionPreference = 'Stop'

$solution = Join-Path $PSScriptRoot 'src' 'taskmon.sln'

Write-Host "Building $solution with __LINUX__ and __UNIX__ preprocessor directives..." -ForegroundColor Cyan

# $args (not a declared parameter) forwards flags like -v/-c verbatim, without PowerShell
# mistaking them for advanced-function common parameters.
# %3B is an escaped ';': a bare ';' or ',' would split the value into separate properties.
dotnet build $solution -p:DefineConstants=__LINUX__%3B__UNIX__ @args

exit $LASTEXITCODE
