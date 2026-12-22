using System.Drawing;
using System.Windows.Forms;
using Unpakz.App;
using Unpakz.Interop;
using Unpakz.Presentation;

namespace Unpakz.Windows.Tests;

/// <summary>The real forms, rendered on this machine: no clipped text, nothing sticking out, no overlaps, at several font scales and window sizes.</summary>
public class UiTests
{
    private static readonly double[] Scales = { 1.0, 1.25, 1.5, 2.0 };
    private static readonly Size[] Sizes = { new(520, 440), new(640, 480), new(900, 600) };

    private static string Make(string state, string dir)
    {
        switch (state)
        {
            case "zip": return Samples.Zip(dir);
            case "rar": return Samples.RealRar(dir);
            case "multivolume": return Samples.MultiVolume(dir);
            default: return string.Empty;
        }
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("zip")]
    [InlineData("rar")]
    [InlineData("multivolume")]
    [InlineData("broken")]
    public void The_main_window_lays_out_cleanly_in_every_state_scale_and_size(string state)
    {
        var dir = Samples.Dir();
        try
        {
            Sta.Run(() =>
            {
                foreach (var scale in Scales)
                    foreach (var size in Sizes)
                    {
                        using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
                        using var form = new MainForm(model);
                        Ui.Place(form, scale, size);                                  // show first: the window reacts to the model only once it exists
                        if (state == "broken") model.TryOpen(Samples.Broken(dir));
                        else if (state != "empty") model.TryOpen(Make(state, dir));
                        Sta.Settle(100);
                        var problems = Ui.LayoutProblems(form);
                        if (scale == 1.0 && size.Width == 640) Ui.Screenshot(form, $"main-{state}");
                        Assert.True(problems.Count == 0, $"{state} @ {scale:0.00}x {size}: " + string.Join("; ", problems));
                        form.Close();
                    }
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Theory]
    [InlineData("zip")]
    [InlineData("rar")]
    public void The_file_list_window_lays_out_cleanly(string kind)
    {
        var dir = Samples.Dir();
        try
        {
            Sta.Run(() =>
            {
                foreach (var scale in Scales)
                {
                    using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
                    model.TryOpen(kind == "zip" ? Samples.Zip(dir) : Samples.RealRar(dir));
                    using var list = new FileListForm(model);
                    Ui.Place(list, scale, new Size(760, 520));
                    var problems = Ui.LayoutProblems(list);
                    if (scale == 1.0) Ui.Screenshot(list, $"list-{kind}");
                    Assert.True(problems.Count == 0, $"list {kind} @ {scale:0.00}x: " + string.Join("; ", problems));
                    list.Close();
                }
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    private static void PumpDone(MainViewModel model)
    {
        try { Sta.Pump(() => !model.IsBusy && model.LastStatus is not null, 15_000); }
        catch (TimeoutException) { throw new TimeoutException("Busy=" + model.IsBusy + " Status='" + model.Status + "' Open=" + model.IsOpen); }
    }

    [Fact]
    public void Clicking_Extract_here_extracts_next_to_the_archive_and_reports_success()
    {
        var dir = Samples.Dir();
        try
        {
            Sta.Run(() =>
            {
                using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
                using var form = new MainForm(model);
                Ui.Place(form, 1.0, new Size(640, 480));
                model.TryOpen(Samples.Zip(dir));
                Sta.Settle(100);
                Ui.Find<Button>(form, "ExtractHere").PerformClick();
                PumpDone(model);
                Assert.Equal(RunStatus.Success, model.LastStatus);
                Assert.Equal(Samples.Tree["docs/guide.txt"], File.ReadAllBytes(Path.Combine(dir, "docs", "guide.txt")));
                form.Close();
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void A_hostile_archive_shows_a_refusal_and_writes_nothing()
    {
        var dir = Samples.Dir();
        try
        {
            Sta.Run(() =>
            {
                using var model = new MainViewModel(new FakePicker(Path.Combine(dir, "dest")), new FakePrompt(ReplaceChoice.Cancel));
                using var form = new MainForm(model);
                Ui.Place(form, 1.0, new Size(640, 480));
                model.TryOpen(Samples.Hostile(dir));
                Sta.Settle(100);
                Ui.Find<Button>(form, "ExtractTo").PerformClick();
                PumpDone(model);
                Assert.Equal(RunStatus.Failed, model.LastStatus);
                Assert.Contains("outside the chosen folder", Ui.Find<Label>(form, "Status").Text, StringComparison.Ordinal);
                Assert.False(File.Exists(Path.Combine(dir, "dest", "ok")));
                form.Close();
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void The_file_list_header_shows_the_sort_order()
    {
        var dir = Samples.Dir();
        try
        {
            Sta.Run(() =>
            {
                using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
                model.TryOpen(Samples.Zip(dir));
                using var list = new FileListForm(model);
                Ui.Place(list, 1.0, new Size(760, 520));
                var view = Ui.Find<ListView>(list, "List");
                Assert.Equal(SortOrder.Ascending, HeaderSortArrow.Read(view, 0));
                list.SortByColumn(1);
                Assert.Equal(SortOrder.Ascending, HeaderSortArrow.Read(view, 1));
                Assert.Equal(SortOrder.None, HeaderSortArrow.Read(view, 0));
                list.SortByColumn(1);
                Assert.Equal(SortOrder.Descending, HeaderSortArrow.Read(view, 1));
                list.ApplyLanguage();                                    // relabelling the columns keeps the arrow
                Assert.Equal(SortOrder.Descending, HeaderSortArrow.Read(view, 1));
                list.Close();
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void A_right_click_on_the_file_list_offers_its_actions()
    {
        var dir = Samples.Dir();
        try
        {
            Sta.Run(() =>
            {
                using var model = new MainViewModel(new FakePicker(Path.Combine(dir, "picked")), new FakePrompt(ReplaceChoice.Cancel));
                model.TryOpen(Samples.Zip(dir));
                using var list = new FileListForm(model);
                Ui.Place(list, 1.0, new Size(760, 520));
                var view = Ui.Find<ListView>(list, "List");
                Assert.Same(list.ListMenu, view.ContextMenuStrip);
                var extract = (ToolStripMenuItem)list.ListMenu.Items["MenuExtract"]!;
                var selectAll = (ToolStripMenuItem)list.ListMenu.Items["MenuSelectAll"]!;
                Assert.False(extract.Enabled);                           // nothing selected yet
                Assert.Equal("Select all", selectAll.Text.Replace("&", string.Empty));
                selectAll.PerformClick();
                Assert.Equal(view.VirtualListSize, view.SelectedIndices.Count);
                Assert.True(extract.Enabled);
                Assert.Equal($"Extract {view.VirtualListSize} selected to…", extract.Text);
                extract.PerformClick();
                Sta.Pump(() => !model.IsBusy && model.LastStatus is not null);
                Assert.Equal(RunStatus.Success, model.LastStatus);
                Assert.True(File.Exists(Path.Combine(dir, "picked", "docs", "guide.txt")));
                list.Close();
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void The_search_box_filters_once_typing_pauses_or_on_enter()
    {
        var dir = Samples.Dir();
        try
        {
            Sta.Run(() =>
            {
                using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
                model.TryOpen(Samples.Zip(dir));
                using var list = new FileListForm(model);
                Ui.Place(list, 1.0, new Size(760, 520));
                var view = Ui.Find<ListView>(list, "List");
                var search = Ui.Find<TextBox>(list, "Filter");
                var all = view.VirtualListSize;
                search.Text = "guide";
                Assert.True(list.FilterPending);
                Assert.Equal(all, view.VirtualListSize);                 // not on every keystroke
                Sta.Pump(() => !list.FilterPending, FileListForm.FilterDelayMs * 20);
                Assert.True(view.VirtualListSize < all);
                Assert.True(view.VirtualListSize > 0);
                search.Text = string.Empty;
                list.ApplyFilter();                                      // what Enter does
                Assert.False(list.FilterPending);
                Assert.Equal(all, view.VirtualListSize);
                list.Close();
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void The_replace_question_offers_replace_skip_and_cancel_with_skip_as_the_default()
    {
        Sta.Run(() =>
        {
            foreach (var (button, expected) in new[] { ("Replace", ReplaceChoice.Replace), ("Skip", ReplaceChoice.Skip), ("Cancel", ReplaceChoice.Cancel) })
            {
                using var dialog = new ReplaceDialog(@"Some files already exist in C:\Users\someone\Downloads\sample\. Replace them, or skip them and extract the rest?");
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-4000, -4000);
                dialog.Show();
                Sta.Settle();
                Assert.Equal("&Replace", Ui.Find<Button>(dialog, "Replace").Text);
                Assert.Equal("&Skip", Ui.Find<Button>(dialog, "Skip").Text);
                Assert.Same(Ui.Find<Button>(dialog, "Skip"), dialog.AcceptButton);
                Assert.Same(Ui.Find<Button>(dialog, "Cancel"), dialog.CancelButton);
                Assert.Equal(ReplaceChoice.Cancel, dialog.Choice);       // closing the window is a cancel
                Ui.Find<Button>(dialog, button).PerformClick();
                Assert.Equal(expected, dialog.Choice);
            }
        });
    }

    [Fact]
    public void The_file_list_extracts_the_selection_and_sorts_by_column()
    {
        var dir = Samples.Dir();
        try
        {
            Sta.Run(() =>
            {
                using var model = new MainViewModel(new FakePicker(Path.Combine(dir, "picked")), new FakePrompt(ReplaceChoice.Cancel));
                model.TryOpen(Samples.Zip(dir));
                using var list = new FileListForm(model);
                Ui.Place(list, 1.0, new Size(760, 520));
                list.SortByColumn(1);
                var view = Ui.Find<ListView>(list, "List");
                Assert.True(view.VirtualListSize > 0);
                view.SelectedIndices.Add(0);
                list.ExtractSelectedAsync().GetAwaiter().GetResult();
                Assert.True(Directory.Exists(Path.Combine(dir, "picked")));
                list.Close();
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
