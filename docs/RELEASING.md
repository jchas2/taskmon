# Release Process

This document describes how to create and publish a new release of Task Monitor.

## Overview

Releases are fully automated via GitHub Actions. When you push a git tag, the workflow:
1. Builds binaries for all platforms (macOS ARM64, Windows x64 and ARM64, Linux x64 and ARM64)
2. Creates a GitHub Release with all artifacts and SHA256 checksums
3. Automatically updates the Homebrew formula (macOS and Linux) with the new version
4. Pushes the new version to the Chocolatey Community Repository
5. Users can install/upgrade via Homebrew, Chocolatey, or direct download

The winget job (`publish-winget`) is disabled because the winget deploy does not work yet.
See [packaging/README.md](../packaging/README.md).

## Steps

### 1. Choose a Version Number

Use [Semantic Versioning](https://semver.org/):
- **MAJOR** version for incompatible API changes
- **MINOR** version for new functionality in a backward compatible manner
- **PATCH** version for backward compatible bug fixes

Examples: `1.3.0`, `2.0.0`, `1.3.1`

**Important**: Do not use a pre-release suffix such as `1.3.0-rc1`. `eng/Version.props` puts
the version into `AssemblyVersion`, which only accepts numbers, so the build fails with CS7034.

### 2. Test the Release Build Locally

The CI build (`build-dotnet.yml`) runs the AOT publish for Linux only, in its `build-linux-release`
job. For macOS and Windows, the release workflow is the first place it runs. Publish locally with
the release version before tagging:

macOS:
```bash
RELEASE_VERSION=1.3.0 ./eng/build.sh --restore --publish --config Release --runtime osx-arm64
```

Linux:
```bash
RELEASE_VERSION=1.3.0 ./eng/build.sh --restore --publish --config Release --runtime linux-x64
```

A local Linux build can need a newer glibc than the released one, which is built in an AlmaLinux 8
container. To see what it needs, run `./eng/tools/check-glibc.sh <binary> 2.28`.

Both workflows also run the Linux binary with the ICU library removed, using
`eng/tools/check-icu-fallback.sh`. The script stops if ICU is installed, so run it in a container or
virtual machine without it.

Windows:
```powershell
$env:RELEASE_VERSION = "1.3.0"
.\eng\build.ps1 -restore -publish -config Release -runtime win-x64
Remove-Item Env:RELEASE_VERSION
```

Then run the published binary in `src/taskmon/bin/Release/net10.0/<runtime>/publish/` with
`--version` and check that it shows `taskmon version 1.3.0`.

### 3. Create and Push the Tag

Create an annotated tag with a release message:

```bash
# Replace 1.3.0 with your version
git tag -a v1.3.0 -m "Release v1.3.0"

# Push the tag to GitHub
git push origin v1.3.0
```

**Important**: The tag must start with `v` followed by the version number (e.g., `v1.3.0`).

### 4. Monitor the Release Workflow

1. Go to the [Actions tab](https://github.com/jchas2/taskmon/actions)
2. Find the "Release" workflow run for your tag
3. Monitor the progress of all jobs:
   - `create-release` - Creates the GitHub Release
   - `build-macos` - Builds macOS ARM64 binary
   - `build-windows` - Builds Windows x64 and ARM64 binaries (one job per architecture)
   - `build-linux` - Builds Linux x64 and ARM64 binaries (one job per architecture), and checks the glibc they need and that they run without ICU
   - `update-homebrew` - Updates Homebrew formula
   - `publish-chocolatey` - Builds and pushes the Chocolatey package
   - `publish-winget` - Skipped (disabled)

### 5. Verify the Release

After the workflow completes successfully:

1. **Check the GitHub Release**:
   - Go to [Releases](https://github.com/jchas2/taskmon/releases)
   - Verify all artifacts are present:
     - `taskmon-{version}-macos-arm64.tar.gz`
     - `taskmon-{version}-macos-arm64.tar.gz.sha256`
     - `taskmon-{version}-windows-x64.zip`
     - `taskmon-{version}-windows-x64.zip.sha256`
     - `taskmon-{version}-windows-arm64.zip`
     - `taskmon-{version}-windows-arm64.zip.sha256`
     - `taskmon-{version}-linux-x64.tar.gz`
     - `taskmon-{version}-linux-x64.tar.gz.sha256`
     - `taskmon-{version}-linux-arm64.tar.gz`
     - `taskmon-{version}-linux-arm64.tar.gz.sha256`

2. **Check Homebrew Formula**:
   - Go to [homebrew-taskmon](https://github.com/jchas2/homebrew-taskmon)
   - Verify the formula was updated with the new version
   - Check that all three SHA256 checksums were updated (macOS ARM64, Linux x64 and Linux ARM64)

3. **Check Chocolatey Package**:
   - Go to [taskmon on Chocolatey](https://community.chocolatey.org/packages/taskmon)
   - Verify the new version is listed. It goes through moderation before it is published:
     the first submission of a package can take days to weeks, and later versions are
     usually approved automatically.

4. **Test Installation**:

   macOS and Linux (Homebrew):
   ```bash
   brew update
   brew upgrade taskmon
   taskmon --version
   # Should show: taskmon version {version}
   ```

   Windows (Chocolatey, once the version is approved):
   ```powershell
   choco upgrade taskmon -y
   taskmon --version
   # Should show: taskmon version {version}
   ```

## Manual Release (Alternative)

If you need to trigger a release manually without creating a tag:

1. Go to [Actions](https://github.com/jchas2/taskmon/actions)
2. Select the "Release" workflow
3. Click "Run workflow"
4. Enter the version (without the `v` prefix, e.g., `1.3.0`)
5. Click "Run workflow"

Note: This will create both the tag and the release, but it does **not** update Homebrew or
push to Chocolatey. Those jobs only run when a tag is pushed, and a tag created by the
workflow does not start a new run. To publish to the package managers, push a tag instead.

## Troubleshooting

### Build Fails

**Symptom**: One of the build jobs fails

**Solutions**:
- Check the logs in GitHub Actions for specific error messages
- Verify the release build publishes locally (see step 2)
- If the error is CS7034, the version has a pre-release suffix (see step 1)

### Linux Build Fails the glibc Check

**Symptom**: `build-linux` stops at "Check binary", saying the binary needs a newer glibc

**Solutions**:
- Check that the job still runs in the `almalinux:8` container. A newer container, or none, links
  the binary to a newer glibc, and it then won't start on older distributions.

### Linux Build Fails the ICU Check

**Symptom**: `build-linux` stops at "Check without ICU", or the link step in "Build and Publish"
reports an undefined reference to `GlobalizationNative_LoadICU`

**Solutions**:
- If taskmon crashes with "Couldn't find a valid ICU package", something uses a culture before
  `IcuFallback.Apply()`, which has to come first in `Program.Main`.
- If a language is wrong, look at how `UiLanguage` picks the translation when `IcuFallback.IsActive`.
- If the link step fails, a .NET update has renamed or removed the runtime's ICU loader, which
  `Task.Monitor.Interop.Linux/Icu.cs` declares.

### Homebrew Update Fails

**Symptom**: The `update-homebrew` job fails

**Solutions**:
1. **Check token permissions**:
   - Go to GitHub Settings → Developer settings → Personal access tokens
   - Verify the token hasn't expired
   - Ensure it has "Contents: Read and write" permission

2. **Verify secret is configured**:
   - Go to repository Settings → Secrets and variables → Actions
   - Ensure `HOMEBREW_TAP_TOKEN` exists and is valid

3. **Check repository access**:
   - Ensure the token has access to `jchas2/homebrew-taskmon`

### Chocolatey Push Fails

**Symptom**: The `publish-chocolatey` job fails

**Solutions**:
- Go to repository Settings → Secrets and variables → Actions
- Ensure `CHOCO_API_KEY` exists and matches the API key on your Chocolatey account

### Chocolatey Package Rejected

**Symptom**: Chocolatey moderation rejects the new version

**Solutions**:
Fix the package in `packaging/choco`, then resubmit the same version (requires `choco` installed):

```powershell
./packaging/choco/resubmit-choco.ps1 -Version 1.3.0
```

The script downloads the published checksums from the GitHub Release, rebuilds the package,
and pushes it using `CHOCO_API_KEY` (or `-ApiKey`).

### Wrong Version Number

**Symptom**: You pushed a tag with the wrong version

**Solutions**:
```bash
# Delete the tag locally
git tag -d v1.3.0

# Delete the tag from GitHub
git push origin :refs/tags/v1.3.0

# Delete the release from GitHub (manually through UI)
# Then recreate with correct version
```

If `update-homebrew` or `publish-chocolatey` already ran, deleting the tag and release does not
undo them:
- Revert the formula commit in `jchas2/homebrew-taskmon`.
- The Chocolatey package downloads the archives from the GitHub Release, so deleting the
  release breaks that version. Chocolatey does not take a new push of a version it has
  already approved, so release the fix under a new version number.

### Release Artifacts Missing

**Symptom**: Some artifacts didn't upload

**Solutions**:
- Check that all build jobs completed successfully
- Verify the artifact paths in the workflow match the actual build output
- Re-run the workflow if needed

## Testing Packages Locally

### Test Archive Creation

After the local publish in step 2:

```bash
cd src/taskmon/bin/Release/net10.0/osx-arm64/publish
tar -czf taskmon-1.3.0-macos-arm64.tar.gz taskmon
shasum -a 256 taskmon-1.3.0-macos-arm64.tar.gz
```

### Test Homebrew Formula Locally

```bash
# Edit homebrew-tap/Formula/taskmon.rb with test values
# Then test installation:
brew install --build-from-source homebrew-tap/Formula/taskmon.rb
```

### Test Chocolatey Package Locally

See the Chocolatey local testing steps in [packaging/README.md](../packaging/README.md).

## Version History

Releases are tracked in:
- [GitHub Releases](https://github.com/jchas2/taskmon/releases)
- [Homebrew Formula](https://github.com/jchas2/homebrew-taskmon/commits/main/Formula/taskmon.rb)
- [Chocolatey Package](https://community.chocolatey.org/packages/taskmon)
