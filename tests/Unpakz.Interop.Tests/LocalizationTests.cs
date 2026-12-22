using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Unpakz.Cli;
using Unpakz.Presentation;
using Unpakz.Tests.Support;

namespace Unpakz.Interop.Tests;

/// <summary>
/// English is the neutral language; French, Spanish, German, Portuguese and Simplified Chinese ship as satellite assemblies. These tests read
/// every project's .resx files (the WinForms app included, which cannot load here) and check the languages at run time through the real
/// view-models, errors and CLI.
/// </summary>
public class LocalizationTests
{
    private static readonly string[] Translations = { "fr", "es", "de", "pt", "zh-Hans" };
    private static readonly string[] Projects = { "Unpakz.Interop", "Unpakz.Presentation", "Unpakz.App", "Unpakz.Cli" };
    private static readonly Regex Placeholder = new(@"(?<!\{)\{(\d+)(?:[,:][^}]*)?\}", RegexOptions.CultureInvariant);

    /// <summary>Keys whose translation may legitimately read exactly like the English text.</summary>
    private static readonly HashSet<string> SameAsEnglish = new(StringComparer.Ordinal)
    {
        "Unpakz.App fr ListColumnType", "Unpakz.App fr OpenDialogArchives", "Unpakz.App de ListColumnName", "Unpakz.App pt ListItems_One",
    };

    private static string RepoRoot()
    {
        for (var dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
            if (File.Exists(Path.Combine(dir, "Unpakz.slnx"))) return dir;
        throw new DirectoryNotFoundException("Repository root (Unpakz.slnx) not found above " + AppContext.BaseDirectory);
    }

    private static Dictionary<string, string> Read(string project, string? culture)
    {
        var file = Path.Combine(RepoRoot(), "src", project, "Resources", culture is null ? "Strings.resx" : $"Strings.{culture}.resx");
        Assert.True(File.Exists(file), "Missing " + file);
        return XDocument.Load(file).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? string.Empty, StringComparer.Ordinal);
    }

    private static int Mnemonics(string text) => Regex.Count(text.Replace("&&", string.Empty, StringComparison.Ordinal), "&");

    public static TheoryData<string, string> EveryTranslation()
    {
        var data = new TheoryData<string, string>();
        foreach (var p in Projects) foreach (var c in Translations) data.Add(p, c);
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryTranslation))]
    public void Each_translation_has_every_key_with_the_same_placeholders_and_mnemonics(string project, string culture)
    {
        var english = Read(project, null);
        var translated = Read(project, culture);
        Assert.NotEmpty(english);
        Assert.Equal(english.Keys.OrderBy(k => k, StringComparer.Ordinal), translated.Keys.OrderBy(k => k, StringComparer.Ordinal));

        foreach (var (key, source) in english)
        {
            var text = translated[key];
            var where = $"{project} {culture} {key}";
            Assert.False(string.IsNullOrWhiteSpace(text), where + " is empty");
            Assert.True(SameAsEnglish.Contains(where) || text != source || source.Length == 0, where + " is still the English text");

            var wanted = Placeholder.Matches(source).Select(m => m.Groups[1].Value).Distinct().OrderBy(v => v, StringComparer.Ordinal);
            var found = Placeholder.Matches(text).Select(m => m.Groups[1].Value).Distinct().OrderBy(v => v, StringComparer.Ordinal);
            Assert.True(wanted.SequenceEqual(found), $"{where}: placeholders {string.Join(",", found)} instead of {string.Join(",", wanted)}");

            var args = Enumerable.Range(0, 4).Select(i => (object)("arg" + i)).ToArray();
            var ex = Record.Exception(() => string.Format(CultureInfo.InvariantCulture, text, args));
            Assert.True(ex is null, $"{where} is not a valid format string: {ex?.Message}");

            Assert.True(Mnemonics(source) == Mnemonics(text), $"{where}: {Mnemonics(text)} access keys (&) instead of {Mnemonics(source)}");
            Assert.Equal(source.Split('|').Length, text.Split('|').Length);
        }
    }

    [Theory]
    [InlineData("Unpakz.Interop")]
    [InlineData("Unpakz.Presentation")]
    [InlineData("Unpakz.App")]
    [InlineData("Unpakz.Cli")]
    public void Plural_keys_come_in_one_and_other_pairs(string project)
    {
        var keys = Read(project, null).Keys.ToList();
        foreach (var one in keys.Where(k => k.EndsWith("_One", StringComparison.Ordinal)))
            Assert.Contains(one[..^4] + "_Other", keys);
        foreach (var other in keys.Where(k => k.EndsWith("_Other", StringComparison.Ordinal)))
            Assert.Contains(other[..^6] + "_One", keys);
    }

    public static TheoryData<string> EveryLanguage()
    {
        var data = new TheoryData<string>();
        foreach (var language in Languages.Supported) data.Add(language.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryLanguage))]
    public void Every_text_of_the_libraries_and_the_cli_resolves_to_a_resource(string language)
    {
        using var _ = new CultureScope(language);
        var accessors = new[]
        {
            typeof(FriendlyErrors).Assembly.GetType("Unpakz.Interop.Strings", throwOnError: true)!,
            typeof(MainViewModel).Assembly.GetType("Unpakz.Presentation.Strings", throwOnError: true)!,
            typeof(CliApp).Assembly.GetType("Unpakz.Cli.Strings", throwOnError: true)!,
        };
        var checkedTexts = 0;
        foreach (var type in accessors)
            foreach (var member in type.GetMembers(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
            {
                var text = member switch
                {
                    System.Reflection.PropertyInfo p when p.PropertyType == typeof(string) => (string?)p.GetValue(null),
                    System.Reflection.MethodInfo m when m.ReturnType == typeof(string) && !m.IsSpecialName =>
                        (string?)m.Invoke(null, m.GetParameters().Select(p => p.ParameterType == typeof(string) ? "x" : Convert.ChangeType(2, p.ParameterType, CultureInfo.InvariantCulture)).ToArray()),
                    _ => null,
                };
                if (text is null) continue;
                checkedTexts++;
                Assert.False(string.IsNullOrWhiteSpace(text), $"{type.FullName}.{member.Name} is empty in {language}");
                Assert.False(text == member.Name || text == member.Name + "_One" || text == member.Name + "_Other", $"{type.FullName}.{member.Name} has no resource");
            }

        Assert.True(checkedTexts >= 48, $"Only {checkedTexts} texts found");
    }

    [Theory]
    [InlineData("en-US", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("fr-FR", "fr")]
    [InlineData("fr-CA", "fr")]
    [InlineData("es-MX", "es")]
    [InlineData("de-CH", "de")]
    [InlineData("pt-BR", "pt")]
    [InlineData("pt-PT", "pt")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("zh-SG", "zh-Hans")]
    [InlineData("zh-Hans", "zh-Hans")]
    [InlineData("zh", "zh-Hans")]
    [InlineData("zh-TW", "en")]
    [InlineData("it-IT", "en")]
    [InlineData("", "en")]
    public void A_windows_display_language_resolves_to_a_supported_language(string windows, string expected)
    {
        Assert.Equal(expected, Languages.Resolve(new CultureInfo(windows)).Name);
    }

    [Fact]
    public void The_language_list_has_english_first_and_names_each_language_in_itself()
    {
        Assert.Equal(new[] { "en", "fr", "es", "de", "pt", "zh-Hans" }, Languages.Supported.Select(l => l.Name));
        Assert.Equal(new[] { "English", "Français", "Español", "Deutsch", "Português", "中文(简体)" }, Languages.Supported.Select(l => l.NativeName));
        Assert.Equal("de", Languages.Find("DE")!.Name);
        Assert.Null(Languages.Find("it"));
        Assert.Null(Languages.Find(""));
        Assert.Null(Languages.Find(null));
    }

    [Theory]
    [InlineData("en", 0, false)]
    [InlineData("en", 1, true)]
    [InlineData("en", 2, false)]
    [InlineData("de", 1, true)]
    [InlineData("es", 0, false)]
    [InlineData("fr", 0, true)]
    [InlineData("fr", 1, true)]
    [InlineData("fr", 2, false)]
    [InlineData("pt", 0, true)]
    [InlineData("zh-Hans", 1, false)]
    public void Plural_rules_follow_the_language(string culture, long n, bool one)
    {
        Assert.Equal(one, Plural.IsOne(n, new CultureInfo(culture)));
    }

    [Theory]
    [InlineData("en-US", "Ready.", "ZIP · 5 files · ")]
    [InlineData("fr-FR", "Prêt.", "ZIP · 5 fichiers · ")]
    [InlineData("es-ES", "Listo.", "ZIP · 5 archivos · ")]
    [InlineData("de-DE", "Bereit.", "ZIP · 5 Dateien · ")]
    [InlineData("pt-BR", "Pronto.", "ZIP · 5 arquivos · ")]
    [InlineData("pt-PT", "Pronto.", "ZIP · 5 arquivos · ")]
    [InlineData("zh-CN", "就绪。", "ZIP · 5 个文件 · ")]
    [InlineData("it-IT", "Ready.", "ZIP · 5 files · ")]
    public void The_main_view_model_speaks_the_ui_language(string culture, string ready, string details)
    {
        using var d = new TempDir();
        using var _ = new CultureScope(culture);
        using var m = new MainViewModel(new NoPicker(), new NoPrompt());
        Assert.True(m.TryOpen(Archives.Zip(d)));
        Assert.Equal(ready, m.Status);
        Assert.StartsWith(details, m.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void Switching_language_relabels_what_the_view_model_already_shows()
    {
        using var d = new TempDir();
        using var m = new MainViewModel(new NoPicker(), new NoPrompt());
        Assert.True(m.TryOpen(Archives.Zip(d)));
        Assert.Equal("Ready.", m.Status);
        using var _ = new CultureScope("de-DE");
        var changes = new List<string>();
        m.Changed += changes.Add;
        m.Relocalize();
        Assert.Equal("Bereit.", m.Status);
        Assert.StartsWith("ZIP · 5 Dateien · ", m.Details, StringComparison.Ordinal);
        Assert.Contains(nameof(MainViewModel.Status), changes);
    }

    [Fact]
    public async Task An_extraction_summary_is_written_in_the_ui_language()
    {
        using var d = new TempDir();
        using var _ = new CultureScope("fr-FR");
        using var m = new MainViewModel(new FixedPicker(d.File("dest")), new NoPrompt());
        Assert.True(m.TryOpen(Archives.Zip(d)));
        await m.ExtractAllAsync();
        Assert.Equal(RunStatus.Success, m.LastStatus);
        Assert.StartsWith("5 fichiers extraits dans ", m.Status, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de-DE")]
    [InlineData("zh-CN")]
    public void Numbers_and_sizes_read_the_same_in_every_language(string culture)
    {
        using var _ = new CultureScope(culture);
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);       // even with that country's regional format
        try
        {
            Assert.Equal("1.5 KB", MainViewModel.FormatSize(1536));
            Assert.Equal("4.7 GB", MainViewModel.FormatSize(5_000_000_000L));
            Assert.Contains("1234", FriendlyErrors.Describe(new UnpakzException(UnpakzStatus.MissingVolume, "x", 1234)), StringComparison.Ordinal);
            Assert.StartsWith("1234 ", Unpakz.Presentation.Strings.FileCount(1234), StringComparison.Ordinal);
            Assert.Contains("12345 ", Unpakz.Interop.Strings.ExtractedFiles(12345, "d"), StringComparison.Ordinal);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Theory]
    [InlineData("en-US", "Folder", "File")]
    [InlineData("fr-FR", "Dossier", "Fichier")]
    [InlineData("zh-CN", "文件夹", "文件")]
    public void The_file_list_names_entry_types_in_the_ui_language(string culture, string folder, string file)
    {
        using var d = new TempDir();
        using var m = new MainViewModel(new NoPicker(), new NoPrompt());
        Assert.True(m.TryOpen(Archives.Zip(d)));
        var list = new FileListViewModel(m);
        using var _ = new CultureScope(culture);
        var rows = Enumerable.Range(0, list.RowCount).Select(list.GetRow).ToList();
        Assert.Equal(folder, rows.First(r => r.IsFolder).Type);
        Assert.Equal(file, rows.First(r => !r.IsFolder).Type);
    }

    [Theory]
    [InlineData("en-US", "The archive is damaged or incomplete.")]
    [InlineData("fr-FR", "L’archive est endommagée ou incomplète.")]
    [InlineData("es-ES", "El archivo comprimido está dañado o incompleto.")]
    [InlineData("de-DE", "Das Archiv ist beschädigt oder unvollständig.")]
    [InlineData("pt-BR", "O arquivo compactado está danificado ou incompleto.")]
    [InlineData("zh-CN", "压缩包已损坏或不完整。")]
    public void Errors_are_explained_in_the_ui_language(string culture, string start)
    {
        using var _ = new CultureScope(culture);
        Assert.StartsWith(start, FriendlyErrors.Describe(new UnpakzException(UnpakzStatus.Corrupt, "crc")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070070))]       // ERROR_DISK_FULL
    [InlineData(unchecked((int)0x80070027))]       // ERROR_HANDLE_DISK_FULL
    public void A_full_disk_is_recognised_by_its_error_code_whatever_the_windows_language(int hresult)
    {
        var localizedByWindows = new IOException("Espace insuffisant sur le disque.") { HResult = hresult };
        Assert.Contains("disk is full", FriendlyErrors.Describe(localizedByWindows), StringComparison.Ordinal);
        using var _ = new CultureScope("de-DE");
        Assert.StartsWith("Der Datenträger ist voll.", FriendlyErrors.Describe(localizedByWindows), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en-US", "Usage:", "5 files OK, 0 failed.")]
    [InlineData("fr-FR", "Utilisation\u00A0:", "5 fichiers OK, 0 en échec.")]
    [InlineData("es-ES", "Uso:", "5 archivos correctos, 0 con errores.")]
    [InlineData("de-DE", "Verwendung:", "5 Dateien OK, 0 fehlerhaft.")]
    [InlineData("pt-BR", "Uso:", "5 arquivos OK, 0 com falha.")]
    [InlineData("zh-CN", "用法：", "5 个文件正常，0 个失败。")]
    public void The_cli_speaks_the_ui_language(string culture, string usage, string tested)
    {
        using var d = new TempDir();
        using var _ = new CultureScope(culture);
        var help = new StringWriter();
        Assert.Equal(CliApp.Ok, CliApp.Run(new[] { "--help" }, help, new StringWriter()));
        Assert.Contains(usage, help.ToString(), StringComparison.Ordinal);

        var output = new StringWriter();
        Assert.Equal(CliApp.Ok, CliApp.Run(new[] { "t", Archives.Zip(d) }, output, new StringWriter()));
        Assert.Contains(tested, output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("x")]                              // archive missing
    [InlineData("q", "a.zip")]                     // unknown command
    [InlineData("x", "a.zip", "-o")]               // -o without a folder
    [InlineData("x", "a.zip", "--bogus")]          // unknown option
    [InlineData("x", "missing.zip")]               // file not found
    [InlineData("x", "ARCHIVE", "nothere.txt")]    // path not in the archive
    public void Every_cli_error_is_written_in_the_ui_language(params string[] args)
    {
        using var d = new TempDir();
        var zip = Archives.Zip(d);
        args = args.Select(a => a == "ARCHIVE" ? zip : a == "missing.zip" ? d.File("missing.zip") : a).ToArray();
        string ErrorIn(string culture)
        {
            using var _ = new CultureScope(culture);
            var error = new StringWriter();
            Assert.NotEqual(CliApp.Ok, CliApp.Run(args, new StringWriter(), error));
            return error.ToString();
        }

        var english = ErrorIn("en");
        Assert.False(string.IsNullOrWhiteSpace(english));
        foreach (var culture in Translations)
            Assert.True(english != ErrorIn(culture), $"In {culture}, still English: {english}");
    }

    private sealed class NoPicker : IFolderPicker
    {
        public string? Pick(string title, string? startFolder) => null;
    }

    private sealed class FixedPicker(string folder) : IFolderPicker
    {
        public string? Pick(string title, string? startFolder) => folder;
    }

    private sealed class NoPrompt : IPrompt
    {
        public ReplaceChoice AskReplace(string message) => ReplaceChoice.Cancel;
    }
}
