# ZipCurrent engineering rules

Windows x64 archive extractor with a C++ DLL and .NET Framework 4.8 front ends. Keep the verification harness current.

## Non-negotiables
1. **No code without a failing test or a stated acceptance check first** (spec clause, corpus file, or benchmark gate).
2. **Extraction is a security boundary.** Every output path passes the native path guard. No other code may open an output file.
3. **One write per byte.** Data goes decoder -> final destination file. No temp *folders*. A same-directory temp *file name* + atomic rename is allowed; a copy from temp to target is not. A test must prove this.
4. **Never trust archive metadata**: sizes, offsets, counts, names, and compression ratios are hostile until validated. Hard limits are configurable and default-safe.
5. **Every performance claim needs a BenchmarkDotNet result committed in `bench/results/`.** No benchmark, no optimization. GPU code ships only if it beats the CPU path on the gate benchmark.
6. **Warnings are errors**, nullable enabled, analyzers on, `Directory.Build.props` is the single source of settings.
7. Keep decoder logic separate from file access. Keep Shell and WinForms bindings in the Windows projects.
8. Invalid input must produce a typed status across the native boundary, never a crash, hang or unbounded allocation.

## Workflow
- Build and test on Windows with `.\harness.ps1 fast`. This uses Visual Studio 2026 Build Tools and the .NET SDK. See HARNESS.md for packaging and installer tests.
- Run `./harness.sh fast` before committing and `./harness.sh full` for milestone validation on Linux or WSL. These provide additional checks independent of the Windows build.
- New checks must be mutation-verified: break the guarded code on purpose and confirm a test fails.
- Commits are small and each one is green. Record decisions in `docs/decisions/NNNN-title.md`.
- Third-party archives are untrusted data: keep them in `corpus/external/`, never executed, opened only via the test harness.
- NuGet packages: only add after stating name, purpose and license; prefer zero runtime dependencies.
- Do not claim done without showing the harness output.
