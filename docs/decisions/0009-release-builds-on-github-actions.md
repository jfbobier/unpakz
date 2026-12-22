# Release builds on GitHub Actions

Releases are built by `.github/workflows/release.yml` on GitHub-hosted runners, not on a developer's PC. Pushing a tag `vX.Y.Z` that
matches `<Version>` in `Directory.Build.props` runs three jobs:

- **Linux** (`ubuntu-24.04`): `./harness.sh fast`, then the native tests under AddressSanitizer and UBSan (`./harness.sh native`).
- **Windows** (`windows-2025`, Visual Studio 2026 Enterprise): NSIS 3.13 from Chocolatey, then the same scripts as a local release:
  `package.ps1` (which runs `harness.ps1 fast`, including the WinForms tests in every language), `test-installer.ps1`, and the packaged CLI
  testing both portable zips. The window screenshots are kept as a workflow artifact.
- **Draft release**: after both pass, the files and `SHA256SUMS.txt` are attached to a draft release. Only this job may write to the
  repository. A person reads the draft, writes the notes and publishes it; nothing is published automatically.

Run by hand, the workflow builds and tests without a release, or with "draft" ticked creates a throwaway `dryrun-<run id>` draft to delete.

The external corpus, the RAR tools and the mutation campaign are not in the repository, so `./harness.sh full` stays a local step before
tagging. Line endings are checked out as committed (no CRLF conversion), like the local builds. The third-party actions are the official
`actions/checkout`, `upload-artifact` and `download-artifact`, pinned to commit hashes. The downloads remain unsigned.
