# Build and verify ZipCurrent

## Windows x64

Start in a Windows checkout. Install the VS 2026 C++ x64 build tools, a Windows SDK, C++ CMake tools for Windows and a .NET SDK (8.0.428 tested). The scripts find the VS 18.x installation via vswhere, initialize vcvars64 and use its CMake and Ninja. The .NET SDK restores test dependencies and .NET Framework reference assemblies from NuGet. Use a fresh PowerShell session for each release.

```powershell
.\harness.ps1 native
.\harness.ps1 fast
```

`native` builds the C++ DLL and tests and runs CTest. `fast` includes that step, then builds the x64 GUI, CLI and test projects and runs the managed and Windows tests. Build and test failures stop the script. The managed test host tracks the SDK major version. The shipping programs target net48. WinForms tests use temporary files and isolated user registry keys. Form snapshots appear under `bin-win\Unpakz.Windows.Tests\x64\Release\net48\ui-shots`.

## Release packages

Releases are built on GitHub Actions ([decision 0009](docs/decisions/0009-release-builds-on-github-actions.md)). Set `<Version>` in `Directory.Build.props`, run `./harness.sh full` locally, commit, then push a tag `vX.Y.Z` with that version. The Release workflow runs the Linux and Windows harnesses, packages and tests the setup, and attaches the files to a draft release. Write the notes in the draft and publish it. To build the same files on your own Windows PC:

```powershell
$nsis = 'C:\Program Files (x86)\NSIS\makensis.exe'
.\scripts\package.ps1 -MakeNSIS $nsis
.\scripts\test-installer.ps1 -MakeNSIS $nsis
Get-Content .\artifacts\SHA256SUMS.txt
```

NSIS 3.13 was used for 1.0.0. For a standalone NSIS distribution, point `$env:NSISDIR` at the folder containing `Include` and `Plugins`. Without `-MakeNSIS` packaging creates just the two portable ZIPs and the checksum file. Use `-SkipBuild` only immediately after a successful build of the same revision.

The setup test recompiles the same installer with a temporary destination and private HKCU registry prefix, without elevation, Start menu changes or Shell notifications. It tests installation twice, validates installed hashes, asks Windows to resolve both open commands, opens an archive with spaces in its name in the GUI, verifies the CLI against a solid RAR and checks uninstall. A machine-wide acceptance test should use a disposable Windows environment. Check the administrator prompt, Start menu shortcut, Default apps, double-click opening and removal from Installed apps.

## Additional checks on Linux or Arch WSL

These checks supplement the native Windows build. Use a Linux checkout with the .NET SDK, ICU (libicu, for the localization tests), CMake, Make, a C++ compiler with sanitizer support and Python 3.

```sh
./harness.sh fast
./harness.sh native
python3 harness/conformance.py --corpus
python3 harness/mutate.py --check
```

- `fast` builds the optimized library and runs the C++ and managed tests. `native` runs the debug C++ tests with AddressSanitizer and UBSan.
- The differential harness uses the native test driver and external zip, 7z, tar, gzip and RARLAB rar/unrar tools. Supply the latter in `tools/rar/`. See `harness/fetch_corpus.py` for the optional libarchive corpus. Inspect skipped generators and known differences separately from the failure count.
- `--check` verifies each mutation targets one location. To run the mutations, use `python3 harness/mutate.py` in a dedicated clean checkout. The runner temporarily changes source files and rebuilds for each mutation. `./harness.sh full` runs the fast, sanitizer, conformance and mutation stages.
- `UNPAKZ_BIG=1` enables the optional large ZIP64 case. Allow space and time for a 5 GiB entry.
