<p>
  <img src="docs/brand/ZipCurrent.png" width="88" alt="" align="middle"> &nbsp;
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/wordmark-dark.svg">
    <img src="docs/brand/wordmark-light.svg" width="320" alt="ZipCurrent" align="middle">
  </picture>
</p>

**Stream files from an archive straight to their destination.** ZipCurrent is an extraction tool for Windows 11 x64. Browse ZIP, ZIP64, RAR 4, RAR 5, tar.gz and TGZ archives. Pick individual files, select a folder or extract everything.

[Download ZipCurrent 1.0.0 for Windows](https://github.com/jfbobier/unpakz/releases/download/v1.0.0/ZipCurrent-1.0.0-Setup-x64.exe) · [Portable downloads and SHA-256 checksums](https://github.com/jfbobier/unpakz/releases/tag/v1.0.0)

![ZipCurrent with an open ZIP archive](docs/img/main.png)

## Install

Run **ZipCurrent-1.0.0-Setup-x64.exe** and approve the administrator prompt. Setup installs the app and CLI in `C:\Program Files\ZipCurrent`, adds a Start menu shortcut and registers ZipCurrent for `.zip`, `.rar` and `.tgz` in **Open with** and **Default apps**. It leaves current defaults in place. To open these files with a double-click, choose ZipCurrent in **Settings → Apps → Default apps** for each extension you want. Remove it from **Installed apps**.

For a portable copy, unpack either the App or Cli ZIP into its own folder. Keep the DLLs beside the executable. In the app, **Open with / Default apps** registers this copy for your account and opens Settings. You can also run `ZipCurrent.exe --register` or `ZipCurrent.exe --unregister`. Unregister a portable copy before moving it or switching to Setup to avoid stale per-user paths.

The downloads are unsigned. Windows may display a SmartScreen warning. Compare `Get-FileHash` output with the release's `SHA256SUMS.txt`.

## Extract or drag

1. Drop an archive onto ZipCurrent or press **Ctrl+O**. Keep all parts of a multi-volume RAR set in one directory.
2. Use **Choose where to extract** to pick a destination. **Extract here** uses the archive's directory. **Extract to “name\”** creates a folder next to the archive. If files already exist, choose **Replace**, **Skip** (keep them and extract the rest) or **Cancel**.
3. Use **Show files** for a subset. **Ctrl+F** focuses search; the list filters when you pause typing or press Enter. Selecting a folder includes its contents. Click a column header to sort (the arrow shows the order); sorting keeps the selection and changing the filter clears it. Right-click the list to extract the selection or select all.
4. Drag the selected rows or the main window's drag area onto a folder in Explorer to stream the files there.

![Search and select entries](docs/img/list.png)

## Languages

ZipCurrent is available in English, French, Spanish, German, Portuguese and Simplified Chinese. It follows the Windows display language and falls back to English. To pick another language, click **Language** at the bottom of the main window; the choice applies at once and is kept for the next start. The command line follows the Windows display language.

## What streaming means

For ordinary extraction, ZipCurrent checks the planned paths, streams each file to a temporary name in the destination directory, verifies it and renames it in place. There is no second copy from a staging folder. Each completed file stays in place if a later one fails.

For drag-out, Explorer requests each file through a COM stream. A bounded queue connects the C++ decoder to the receiving application, which controls the final write. Sequential requests can reuse a reader, including for solid RAR archives. The session holds the original volume handles so a replacement at the same path cannot change which file a selection delivers. Close or switch archives before editing the original in place.

## Command line

Run these examples from the folder containing `zipcurrent-cli.exe`. Setup leaves PATH unchanged.

```powershell
.\zipcurrent-cli.exe l D:\backup.zip
.\zipcurrent-cli.exe t D:\set.part1.rar
.\zipcurrent-cli.exe x D:\backup.zip -o D:\restore
.\zipcurrent-cli.exe x D:\backup.zip docs readme.txt --skip
```

`l` lists, `t` decodes without writing, and `x` extracts. Existing files cause an error unless you pass `--skip` or `--overwrite`. Exit codes are 0 for success, 1 for failure, 2 for usage and 130 for cancellation.

## Limits

- Version 1.0 extracts archives only. It does not create archives or read encrypted archives, split ZIP, standalone gzip or every RAR variant. ZIP supports stored and Deflate entries. RAR 4 compatibility depends on libarchive.
- For `.tar.gz`, use the Open dialog or drop the archive onto the app. Windows associates the final `.gz` extension, which also covers standalone gzip.
- ZipCurrent checks paths and free space before writing, rejects conflicting names, never writes through a folder that is replaced by a link during extraction, and skips links and special files. It requires verifiable RAR entries. Some legacy encodings, unsupported methods and uncertain file sizes require a different workflow. Use ordinary extraction when drag-out cannot advertise a length.
- See [verification and limits](docs/STATUS.md) for tested scenarios. No speed comparison with other archivers has been established.

## Build on Windows

Use a local Windows checkout, Visual Studio 2026 Build Tools with the x64 C++ compiler, Windows SDK and C++ CMake tools, and the .NET SDK (8.0.428 tested). NuGet restores the .NET Framework reference assemblies. No WSL step is needed.

```powershell
.\harness.ps1 fast
.\scripts\package.ps1 -MakeNSIS 'C:\Program Files (x86)\NSIS\makensis.exe'
```

The second command builds, tests and packages the release in `artifacts\`. Omit `-MakeNSIS` for portable downloads only. See [HARNESS.md](HARNESS.md) for the installer test and additional Linux checks.

## Architecture and license

The WinForms app and CLI target .NET Framework 4.8. The `Unpakz.Interop` and `Unpakz.Presentation` libraries connect them to the MSVC-built `unpakz_native.dll`. The [native API](native/include/unpakz.h) exposes listing, extraction and entry streaming. The DLL contains the path guard, destination writer, RAR5 decoder, libarchive and zlib-ng. The repository and internal assembly names retain the earlier Unpakz name.

[BSD 2-Clause](LICENSE) · [Third-party notices](docs/THIRD-PARTY.md) · [Brand and Windows icon](docs/brand/README.md)
