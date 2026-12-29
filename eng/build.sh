#!/bin/bash

# Exit immediately if any command fails, and propagate failures through pipes.
# Without this, a failing `dotnet test` is masked by the final `echo` (exit 0),
# causing CI to report a false-positive green build.
set -e
set -o pipefail

configuration="Debug"
runtime=""

usage() {
    echo "Usage: $0 [OPTIONS]"
    echo ""
    echo "Options:"
    echo "  -c, --config <config>   Specify the build configuration (e.g., Release). Default: Debug"
    echo "  -r, --runtime <rid>     Specify the runtime identifier. Default: the host's, osx-arm64 on macOS (Intel macOS"
    echo "                          not supported), linux-x64 or linux-arm64 on Linux"
    echo "  --clean                 Clean the solution."
    echo "  --restore               Restore NuGet packages."
    echo "  --build                 Build the solution."
    echo "  --test                  Run tests."
    echo "  --style                 Check code style (dotnet format style, member ordering, parameter and call wrapping, column alignment)."
    echo "  --check-platforms       Compile the Windows, macOS and Linux code paths, whatever the host (a compile check only)."
    echo "  --publish               Publish the project."
    echo "  --deploy                Publish the project with 'Release' configuration (overrides --config)."
    echo "  -h, --help              Display this help message."
    echo ""
    echo "Example: $0 --clean --restore --build --test --publish --config Release --runtime osx-arm64"
    exit 1
}

while [[ "$#" -gt 0 ]]; do
    case "$1" in
        -c|--config)
            configuration="$2"
            shift # Skip argument name
            ;;
        -r|--runtime)
            runtime="$2"
            shift # Skip argument name
            ;;
        --clean)
            clean=true
            ;;
        --restore)
            restore=true
            ;;
        --build)
            build=true
            ;;
        --test)
            test=true
            ;;
        --style)
            style=true
            ;;
        --check-platforms)
            check_platforms=true
            ;;
        --publish)
            publish=true
            ;;
        --deploy)
            deploy=true
            ;;
        -h|--help)
            usage
            ;;
        *)
            echo "Error: Unknown parameter $1"
            usage
            ;;
    esac
    shift # Move to next argument/value
done

# --- Default Runtime ---
# Publish for the host when no runtime is given. Only publishing needs one, so an unknown host
# fails only then.
if [[ -z "$runtime" && ( "$publish" == true || "$deploy" == true ) ]]; then
    case "$(uname -s)-$(uname -m)" in
        Darwin-*)
            runtime="osx-arm64"
            ;;
        Linux-x86_64)
            runtime="linux-x64"
            ;;
        Linux-aarch64)
            runtime="linux-arm64"
            ;;
        *)
            echo "Error: no default runtime for $(uname -s) $(uname -m). Pass one with --runtime."
            exit 1
            ;;
    esac
fi

# --- Validate Runtime ---
if [[ "$runtime" == "osx-x64" ]]; then
    echo "Error: Intel macOS (osx-x64) is not supported. Use osx-arm64 for Apple Silicon."
    exit 1
fi

# --- Define Paths ---
# In bash, $0 is the script name. PWD is the current working directory.
# The `dirname` command is used to get the directory of the script.
ScriptDir="$( cd "$( dirname "${BASH_SOURCE[0]}" )" &> /dev/null && pwd )"

RepoRoot="$( cd "$ScriptDir/.." &> /dev/null && pwd )"
SolutionPath="$ScriptDir/../src/taskmon.sln"
ProjectPath="$ScriptDir/../src/taskmon/taskmon.csproj"

function publish_project() {
    local config=$1
    local rid=$2
    echo "🛠️ Publishing project with configuration: $config, runtime: $rid"
    dotnet publish "$ProjectPath" -c "$config" -r "$rid" --self-contained -p:PublishAot=true
}

# Runs every check before failing, so one run reports all style problems. See docs/CODING_STYLE.md.
function check_style() {
    local failed=false

    echo "Checking code style (dotnet format style)..."
    if ! dotnet format style "$SolutionPath" --verify-no-changes --severity warn; then
        failed=true
    fi

    echo "Checking member ordering (eng/tools/reorder-members.cs)..."
    if ! (cd "$RepoRoot" && dotnet run eng/tools/reorder-members.cs -- --check src tests eng/tools); then
        failed=true
    fi

    echo "Checking parameter wrapping (eng/tools/wrap-parameters.cs)..."
    if ! (cd "$RepoRoot" && dotnet run eng/tools/wrap-parameters.cs -- --check src tests eng/tools); then
        failed=true
    fi

    echo "Checking call wrapping (eng/tools/wrap-calls.cs)..."
    if ! (cd "$RepoRoot" && dotnet run eng/tools/wrap-calls.cs -- --check src tests eng/tools); then
        failed=true
    fi

    echo "Checking column alignment (eng/tools/align-columns.cs)..."
    if ! (cd "$RepoRoot" && dotnet run eng/tools/align-columns.cs -- --check src tests eng/tools); then
        failed=true
    fi

    if [[ "$failed" == true ]]; then
        echo "Style check failed. See docs/CODING_STYLE.md."
        exit 1
    fi

    echo "Style check passed."
}

# eng/Preprocessor.props defines the platform symbols from the build host, so a normal build never
# compiles the other platforms' #if blocks. This builds once per platform, each into its own folder
# under artifacts/ so the normal bin and obj folders keep the host's build. The other platforms'
# binaries are not meant to run here. Runs every build before failing, to report every platform.
function check_platforms() {
    local failed=false

    # The same symbols eng/Preprocessor.props defines: macOS and Linux add __UNIX__. %3B is an
    # escaped ';', since a bare ';' or ',' splits the -p value into separate properties.
    for defines in __WIN32__ __APPLE__%3B__UNIX__ __LINUX__%3B__UNIX__; do
        local platform=${defines%%\%3B*}
        echo "Compiling the $platform code paths..."
        if ! dotnet build "$SolutionPath" --configuration "$configuration" /p:buildtests=true \
                "-p:DefineConstants=$defines" --artifacts-path "$RepoRoot/artifacts/platform-check/$platform"; then
            echo "The $platform build failed."
            failed=true
        fi
    done

    if [[ "$failed" == true ]]; then
        echo "Platform check failed."
        exit 1
    fi

    echo "Platform check passed."
}

if [[ "$clean" == true ]]; then
    echo "Cleaning solution..."
    dotnet clean "$SolutionPath"
fi

if [[ "$restore" == true ]]; then
    echo "Restoring NuGet packages..."
    dotnet restore "$SolutionPath"
fi

if [[ "$build" == true ]]; then
    echo "Building solution with configuration: $configuration"
    # Configuration is passed via -c/--configuration flag, not /p:configuration=
    dotnet build "$SolutionPath" --configuration "$configuration" /p:buildtests=true
fi

if [[ "$test" == true ]]; then
    echo "Running tests..."
    dotnet test "$SolutionPath"
fi

if [[ "$style" == true ]]; then
    check_style
fi

if [[ "$check_platforms" == true ]]; then
    check_platforms
fi

if [[ "$publish" == true ]]; then
    publish_project "$configuration" "$runtime"
fi

if [[ "$deploy" == true ]]; then
    # Overrides any passed configuration to force 'Release'
    publish_project "Release" "$runtime"
fi

echo "Script finished."
