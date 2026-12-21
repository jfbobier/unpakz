# ZipCurrent 1.0.0 verification

| Check | Result |
|---|---|
| Windows x64, Visual Studio 2026 Build Tools, MSVC 14.52, Windows SDK 10.0.26100 | All 7 native programs passed |
| Windows managed suites | 68 tests on .NET 8 and 37 on .NET Framework 4.8 passed |
| Arch WSL | 7 native programs and 68 managed tests passed. All 7 native programs passed under AddressSanitizer and UBSan |
| Differential harness with the external corpus | 56 matching results, 43 cases refused by both implementations, 9 documented differences, 0 unexpected failures |
| Mutation catalogue | 210 entries matched a unique location. The full mutation campaign was not repeated for this release |
| Windows Shell folder target and portable CLI | ZIP, tar.gz and solid RAR5 transferred 9 files with matching bytes, including empty and nested files |
| Setup | Isolated install, reinstall, file hashes, Shell command resolution, association preservation and removal, GUI startup, CLI and uninstall |

The workflow tests cover archive changes during overwrite confirmation, selection and drag after a path is replaced, multi-volume reads, stale lists, progress reset, sorting, duplicate names, directory ordering, decoder block boundaries and final checksum failures. The WinForms layout suite exercises four font scales and three main window sizes.

## Test boundaries

- The Shell check invoked a Windows folder's OLE drop target directly. It did not simulate the mouse gesture. Other drop targets can handle streamed files differently.
- Setup was tested with a temporary directory and private registry prefix. The elevated Program Files install, Start menu integration and a user's live Default apps choices were not exercised.
- The installed RAR generator could not create seven requested RAR 4 cases. The external corpus covers RAR 4. The known differences in `harness/conformance.py` include link handling, checksum requirements and a RAR 4 filter case.
- The optional 5 GiB ZIP64 test and comparative speed benchmarks were not part of this run.

See [HARNESS.md](../HARNESS.md) for commands and [README.md](../README.md) for supported formats.
