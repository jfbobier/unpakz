# 0007 – User interface languages

Date: 2026-12-21

* ZipCurrent speaks **English** (default and fallback), **French**, **Spanish**, **German**, **Portuguese** and **Simplified Chinese**. Only text is translated. Numbers, sizes and
  dates keep their current format in every language ("1.5 KB", "1234 files"), so `TextResources` formats arguments with the invariant culture.
* Translations use standard .NET resources: `Resources/Strings.resx` (English, built into the main assembly, `NeutralLanguage=en`) and `Strings.fr/es/de/pt/zh-Hans.resx`, built as
  satellite assemblies in `fr\`, `es\`, `de\`, `pt\` and `zh-Hans\` beside the executables. No NuGet package and no runtime dependency were added.
* Each translated assembly (`Unpakz.Interop`, `Unpakz.Presentation`, the app `ZipCurrent`, the CLI) owns its text and has a hand-written `Strings` class whose members are named after
  the resources. Plurals use `name_One` / `name_Other` pairs chosen by the CLDR rule of the UI language (French and Portuguese treat 0 as singular; Chinese has no plural).
* The UI language is the user's choice (HKCU\Software\ZipCurrent, value `Language`), else the Windows display language resolved to a supported language (fr-CA to fr, pt-BR to pt,
  zh-CN and the .NET Framework name zh-CHS to zh-Hans), else English. Traditional Chinese gets English. The app always runs under one of the six neutral cultures, so satellite
  lookup never depends on .NET Framework's parent chains. The main window's language link changes the language at once, including the file list and the status line.
* The CLI follows the Windows display language only. Exit codes stay the contract for scripts; the `l` listing columns are unchanged.
* Not translated: details reported by the native library (shown in parentheses after the translated sentence), developer exceptions, the registry's ProgId description, the
  NSIS installer and Windows' own dialog buttons (which follow the Windows display language).
* Portuguese uses Brazilian wording ("arquivo", "pasta"). Spanish uses "archivo comprimido" for an archive and "archivo" for a file.
* `InvariantGlobalization` is now false for .NET builds: the tests create fr-CA, pt-BR and zh-CN cultures and follow their parents. Linux and WSL test hosts need ICU (libicu).
* Tests pin English with invariant formats in a module initializer, so suites that assert English text also pass on a French or Chinese Windows. `LocalizationTests` (Linux) checks
  every .resx (all keys, placeholders, access keys, plural pairs, no leftover English), fallbacks, plurals and the translated output of the view-models, errors and CLI. The Windows
  suite lays out both windows in every language at four scales and checks that no English remains on screen.
