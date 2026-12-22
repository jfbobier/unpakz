using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;
using Unpakz.App;
using Unpakz.Interop;
using Unpakz.Presentation;
using Unpakz.Tests.Support;

namespace Unpakz.Windows.Tests;

/// <summary>Choosing a language changes the process-wide default UI culture, so these tests never run beside the others.</summary>
[CollectionDefinition("Language", DisableParallelization = true)]
public sealed class LanguageTests
{
}

/// <summary>The real windows in every language: nothing clipped or overlapping, no English left over, live switching, the saved choice.</summary>
[Collection("Language")]
public sealed class LocalizationUiTests
{
    private static readonly double[] Scales = { 1.0, 1.25, 1.5, 2.0 };
    private static readonly Size Narrowest = new(520, 440);
    private static readonly string[] States = { "empty", "zip", "multivolume" };
    private static readonly string[] MenuInSpanish = { "Igual que Windows (Français)", "English", "Français", "Español", "Deutsch", "Português", "中文(简体)" };
    private static readonly string[] OnlySpanish = { "Español" };

    public static TheoryData<string> EveryLanguage()
    {
        var data = new TheoryData<string>();
        foreach (var language in Languages.Supported) data.Add(language.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryLanguage))]
    public void The_main_window_and_the_file_list_lay_out_cleanly_in_every_language(string language)
    {
        var dir = Samples.Dir();
        try
        {
            using var _ = new CultureScope(language);
            Sta.Run(() =>
            {
                foreach (var state in States)
                    foreach (var scale in Scales)
                    {
                        using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
                        using var form = new MainForm(model, LanguageChoice.InMemory(CultureInfo.CurrentUICulture));
                        Ui.Place(form, scale, Narrowest);
                        if (state == "zip") model.TryOpen(Samples.Zip(dir));
                        else if (state == "multivolume") model.TryOpen(Samples.MultiVolume(dir));
                        Sta.Settle(100);
                        var problems = Ui.LayoutProblems(form);
                        if (scale == 1.0) Ui.Screenshot(form, $"main-{state}-{language}");
                        Assert.True(problems.Count == 0, $"{language} {state} @ {scale:0.00}x: " + string.Join("; ", problems));
                        form.Close();
                    }

                foreach (var scale in Scales)
                {
                    using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
                    model.TryOpen(Samples.Zip(dir));
                    using var list = new FileListForm(model);
                    Ui.Place(list, scale, new Size(560, 360));
                    var view = Ui.Find<ListView>(list, "List");
                    view.SelectedIndices.Add(0);
                    view.SelectedIndices.Add(1);
                    Sta.Settle();
                    var problems = Ui.LayoutProblems(list);
                    for (var c = 1; c < view.Columns.Count; c++)
                    {
                        var need = TextRenderer.MeasureText(view.Columns[c].Text, view.Font).Width + list.LogicalToDeviceUnits(12);
                        if (need > view.Columns[c].Width) problems.Add($"column '{view.Columns[c].Text}' needs {need}px, has {view.Columns[c].Width}px");
                    }

                    if (scale == 1.0) Ui.Screenshot(list, $"list-{language}");
                    Assert.True(problems.Count == 0, $"{language} list @ {scale:0.00}x: " + string.Join("; ", problems));
                    list.Close();
                }

                var question = new TextResources("Unpakz.Presentation.Resources.Strings", typeof(MainViewModel).Assembly)
                    .Format("ConfirmReplace", @"C:\Users\someone\Downloads\a rather long folder name\sample\");
                foreach (var scale in Scales)
                {
                    using var dialog = new ReplaceDialog(question);
                    dialog.StartPosition = FormStartPosition.Manual;
                    dialog.Location = new Point(-4000, -4000);
                    dialog.Font = new Font(dialog.Font.FontFamily, (float)(dialog.Font.Size * scale));
                    dialog.Show();
                    dialog.PerformLayout();
                    Sta.Settle();
                    var problems = Ui.LayoutProblems(dialog);
                    if (dialog.Width > Screen.PrimaryScreen!.WorkingArea.Width) problems.Add($"wider than the screen: {dialog.Width}px");
                    if (scale == 1.0) Ui.Screenshot(dialog, $"replace-{language}");
                    Assert.True(problems.Count == 0, $"{language} replace question @ {scale:0.00}x: " + string.Join("; ", problems));
                    dialog.Close();
                }
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("de")]
    [InlineData("pt")]
    [InlineData("zh-Hans")]
    public void No_english_text_is_left_on_screen(string language)
    {
        var dir = Samples.Dir();
        try
        {
            var archive = Samples.Zip(dir);
            var english = Texts(archive, "en");
            var translated = Texts(archive, language);
            Assert.Equal(english.Keys.OrderBy(k => k, StringComparer.Ordinal), translated.Keys.OrderBy(k => k, StringComparer.Ordinal));
            var same = english.Where(e => e.Key != "MainForm/Title" && e.Key != "MainForm/Form" && translated[e.Key] == e.Value
                                          && !(language == "fr" && e.Value == "Type") && !(language == "de" && e.Value == "Name"))
                              .Select(e => $"{e.Key} = '{e.Value}'").ToList();
            Assert.True(same.Count == 0, $"Still English in {language}: " + string.Join("; ", same));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    /// <summary>Every visible text of both windows with an archive open and two rows selected, keyed by window and control name.</summary>
    private static Dictionary<string, string> Texts(string archive, string language)
    {
        using var _ = new CultureScope(language);
        return Sta.Run(() =>
        {
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
            using var form = new MainForm(model, LanguageChoice.InMemory(CultureInfo.CurrentUICulture));
            Ui.Place(form, 1.0, new Size(640, 480));
            model.TryOpen(archive);
            Sta.Settle(100);
            form.ShowFiles();
            var list = form.FileList!;
            var view = Ui.Find<ListView>(list, "List");
            view.SelectedIndices.Add(0);
            view.SelectedIndices.Add(1);
            Sta.Settle(100);

            foreach (var (window, root) in new (string, Form)[] { ("MainForm", form), ("FileListForm", list) })
            {
                texts[window + "/Form"] = root.Text;
                foreach (var c in Ui.All(root).Where(c => c.Visible && c.Text.Length > 0 && c is not TextBox))
                {
                    Assert.False(string.IsNullOrEmpty(c.Name), $"Unnamed {c.GetType().Name} '{c.Text}' in {window}: name it so this test can pair it.");
                    texts[window + "/" + c.Name] = c.Text;
                }
            }

            texts["FileListForm/Filter.AccessibleName"] = Ui.Find<TextBox>(list, "Filter").AccessibleName;
            for (var c = 0; c < view.Columns.Count; c++) texts["FileListForm/Column" + c] = view.Columns[c].Text;
            texts["FileListForm/Row0.Type"] = view.Items[0].SubItems[3].Text;
            form.Close();
            return texts;
        });
    }

    [Theory]
    [MemberData(nameof(EveryLanguage))]
    public void The_main_window_keeps_every_font_usable_when_built_and_relabelled(string language)
    {
        // The headings get fonts of their own; one equal to the font a heading already has must not dispose the one still in use.
        using var _ = new CultureScope(language);
        Sta.Run(() =>
        {
            using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
            using var form = new MainForm(model, LanguageChoice.InMemory(CultureInfo.CurrentUICulture));
            Ui.Place(form, 1.0, Narrowest);
            Assert.Empty(Ui.UnusableFonts(form));
            form.ApplyLanguage();
            Sta.Settle();
            Assert.Empty(Ui.UnusableFonts(form));
            Ui.Screenshot(form, $"relabelled-{language}");
            form.Close();
        });
    }

    [Fact]
    public void Picking_a_language_relabels_both_open_windows_at_once_and_following_windows_restores_it()
    {
        var dir = Samples.Dir();
        var before = CultureInfo.DefaultThreadCurrentUICulture;
        try
        {
            using var _ = new CultureScope("en");
            Sta.Run(() =>
            {
                string? saved = null;
                var choice = new LanguageChoice(new CultureInfo("en-US"), () => saved, name => saved = name);
                using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
                using var form = new MainForm(model, choice);
                Ui.Place(form, 1.0, new Size(640, 480));
                model.TryOpen(Samples.Zip(dir));
                Sta.Settle(100);
                form.ShowFiles();
                Sta.Settle();

                form.ChooseLanguage(Languages.Find("de"));
                Sta.Settle(100);
                Assert.Equal("de", saved);
                Assert.Equal("Bereit.", Ui.Find<Label>(form, "Status").Text);
                Assert.Equal("Hier entpacken", Ui.Find<Button>(form, "ExtractHere").Text);
                Assert.Equal("Sprache: Deutsch", Ui.Find<LinkLabel>(form, "Language").Text);
                Assert.Equal("Dateien – sample.zip", form.FileList!.Text);
                Assert.Equal("Größe", Ui.Find<ListView>(form.FileList, "List").Columns[1].Text);
                Assert.Equal("de", CultureInfo.DefaultThreadCurrentUICulture?.Name);

                form.ChooseLanguage(null);
                Sta.Settle(100);
                Assert.Null(saved);
                Assert.Equal("Ready.", Ui.Find<Label>(form, "Status").Text);
                Assert.Equal("Language: English", Ui.Find<LinkLabel>(form, "Language").Text);
                Assert.Equal("Files – sample.zip", form.FileList!.Text);
                form.Close();
            });
        }
        finally
        {
            CultureInfo.DefaultThreadCurrentUICulture = before;
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void The_language_menu_offers_windows_and_every_language_with_the_choice_checked()
    {
        using var _ = new CultureScope("es");             // Program applies the saved choice before the window exists
        Sta.Run(() =>
        {
            var choice = new LanguageChoice(new CultureInfo("fr-FR"), () => "es", _ => { });
            using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
            using var form = new MainForm(model, choice);
            Ui.Place(form, 1.0, new Size(640, 480));
            Assert.Equal("Idioma: Español", Ui.Find<LinkLabel>(form, "Language").Text);
            var items = form.LanguageMenu().Items.OfType<ToolStripMenuItem>().ToList();
            Assert.Equal(MenuInSpanish, items.Select(i => i.Text));
            Assert.Equal(OnlySpanish, items.Where(i => i.Checked).Select(i => i.Text));
            form.Close();
        });
    }

    [Theory]
    [MemberData(nameof(EveryLanguage))]
    public void Every_text_of_the_app_resolves_to_a_resource(string language)
    {
        using var _ = new CultureScope(language);
        var strings = typeof(MainForm).Assembly.GetType("Unpakz.App.Strings", throwOnError: true)!;
        foreach (var member in strings.GetMembers(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
        {
            string? text = member switch
            {
                PropertyInfo p when p.PropertyType == typeof(string) => (string?)p.GetValue(null),
                MethodInfo m when m.ReturnType == typeof(string) && !m.IsSpecialName =>
                    (string?)m.Invoke(null, m.GetParameters().Select(p => p.ParameterType == typeof(string) ? "x" : Convert.ChangeType(2, p.ParameterType, CultureInfo.InvariantCulture)).ToArray()),
                _ => null,
            };
            if (text is null) continue;
            Assert.False(string.IsNullOrWhiteSpace(text), $"{member.Name} is empty in {language}");
            Assert.False(text == member.Name || text == member.Name + "_One" || text == member.Name + "_Other", $"{member.Name} has no resource");
        }
    }

    [Fact]
    public void The_language_choice_is_saved_per_user_beside_other_settings()
    {
        var prefix = @"Software\ZipCurrentTests\" + Guid.NewGuid().ToString("N");
        try
        {
            var settings = new UserSettings(prefix);
            Assert.Null(settings.Language);
            using (var key = Registry.CurrentUser.CreateSubKey(prefix + @"\Software\ZipCurrent")) key.SetValue("Preference", "keep");
            settings.Language = "zh-Hans";
            Assert.Equal("zh-Hans", new UserSettings(prefix).Language);
            settings.Language = null;
            Assert.Null(new UserSettings(prefix).Language);
            using var check = Registry.CurrentUser.OpenSubKey(prefix + @"\Software\ZipCurrent");
            Assert.Equal("keep", check!.GetValue("Preference"));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(prefix, throwOnMissingSubKey: false);
            using var parent = Registry.CurrentUser.OpenSubKey(@"Software\ZipCurrentTests", writable: true);
            if (parent is { SubKeyCount: 0, ValueCount: 0 }) Registry.CurrentUser.DeleteSubKey(@"Software\ZipCurrentTests", false);
        }
    }
}
