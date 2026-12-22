using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Unpakz.App;
using Unpakz.Interop;
using Unpakz.Presentation;
using Unpakz.Tests.Support;
using Unpakz.Windows;

namespace Unpakz.Windows.Tests;

public sealed class WorkflowTests : IDisposable
{
    private readonly string _root = Samples.Dir();
    private string Destination => Path.Combine(_root, "out");

    private string Zip(string name, ZipBuilder builder)
    {
        var path = Path.Combine(_root, name + ".zip");
        File.WriteAllBytes(path, builder.Build());
        return path;
    }

    private static void Finish(Task task)
    {
        Sta.Pump(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
        Sta.Settle();
    }

    [Fact]
    public void The_primary_action_tracks_the_archive_and_search_is_labelled()
    {
        Sta.Run(() =>
        {
            using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
            using var window = new MainForm(model);
            Ui.Place(window, 1, new Size(640, 480));
            var primary = Ui.Find<Button>(window, "ExtractTo");
            Assert.True(primary.Enabled);
            Assert.StartsWith("Open", primary.Text, StringComparison.Ordinal);
            window.OpenArchive(Samples.Zip(_root));
            Assert.Equal("Choose where to extract…", primary.Text);          // never mistaken for "Extract to “sample\”" beside it
            Assert.StartsWith("Extract to “", Ui.Find<Button>(window, "ExtractNamed").Text, StringComparison.Ordinal);
            window.ShowFiles();
            var search = Ui.Find<TextBox>(window.FileList!, "Filter");
            Assert.Equal("Find files", search.AccessibleName);
            window.OpenArchive(Samples.Broken(_root));
            Assert.StartsWith("Open", primary.Text, StringComparison.Ordinal);
            Assert.True(primary.Enabled);
        });
    }

    [Fact]
    public void A_second_open_cannot_change_the_archive_used_by_replace()
    {
        Sta.Run(() =>
        {
            Directory.CreateDirectory(Destination);
            var target = Path.Combine(Destination, "notes.txt");
            File.WriteAllText(target, "old");
            var a = new ZipBuilder().Add("notes.txt", [65]);
            // Keep the native preflight busy while the UI receives the second open.
            for (var i = 0; i < 1200; i++) a.AddDirectory("dir" + i);
            var first = Zip("A", a);
            var second = Zip("B", new ZipBuilder().Add("notes.txt", [66]));
            var prompt = new FakePrompt(ReplaceChoice.Replace);
            using var model = new MainViewModel(new FakePicker(Destination), prompt);
            using var window = new MainForm(model);
            Ui.Place(window, 1, new Size(640, 480));
            window.OpenArchive(first);
            var run = model.ExtractAllAsync();
            Assert.True(model.IsBusy);
            window.OpenArchive(second);
            Finish(run);
            Assert.Equal(1, prompt.Asked);
            Assert.Equal("A", File.ReadAllText(target));
        });
    }

    [Fact]
    public void A_failed_open_cannot_leave_actionable_rows_for_a_closed_archive()
    {
        Sta.Run(() =>
        {
            using var model = new MainViewModel(new FakePicker(Destination), new FakePrompt(ReplaceChoice.Cancel));
            using var window = new MainForm(model);
            Ui.Place(window, 1, new Size(640, 480));
            window.OpenArchive(Zip("A", new ZipBuilder().Add("notes.txt", [65])));
            window.ShowFiles();
            var list = window.FileList!;
            Ui.Find<ListView>(list, "List").SelectedIndices.Add(0);
            window.OpenArchive(Samples.Broken(_root));
            Sta.Settle();
            if (model.IsOpen || list.IsDisposed || !list.Visible) return;
            var button = Ui.Find<Button>(list, "ExtractSelected");
            if (button.Enabled) Finish(list.ExtractSelectedAsync());
            Assert.False(button.Enabled);
        });
    }

    [Fact]
    public void Opening_the_next_archive_clears_previous_progress()
    {
        Sta.Run(() =>
        {
            using var model = new MainViewModel(new FakePicker(Destination), new FakePrompt(ReplaceChoice.Cancel));
            using var window = new MainForm(model);
            Ui.Place(window, 1, new Size(640, 480));
            window.OpenArchive(Samples.Zip(_root));
            Finish(model.ExtractAllAsync());
            Assert.Equal(RunStatus.Success, model.LastStatus);
            window.OpenArchive(Samples.Rar(_root));
            Sta.Settle();
            Assert.Equal(0d, model.Progress);
            Assert.False(Ui.Find<ProgressBar>(window, "Progress").Visible);
        });
    }

    [Fact]
    public void Sorting_preserves_the_picked_file_by_identity()
    {
        Sta.Run(() =>
        {
            using var model = new MainViewModel(new FakePicker(Destination), new FakePrompt(ReplaceChoice.Cancel));
            Assert.True(model.TryOpen(Samples.Zip(_root)));
            using var list = new FileListForm(model);
            Ui.Place(list, 1, new Size(760, 520));
            var view = Ui.Find<ListView>(list, "List");
            var rows = new FileListViewModel(model);
            view.SelectedIndices.Add(rows.IndexOfPath("readme.txt"));
            list.SortByColumn(1);
            Sta.Settle();
            var picked = view.SelectedIndices.Cast<int>().Select(i => view.Items[i].Text).ToArray();
            Assert.Equal("readme.txt", Assert.Single(picked));
        });
    }

    [Fact]
    public void Drag_descriptors_offer_parent_folders_before_their_files_and_keep_entry_indexes()
    {
        using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
        Assert.True(model.TryOpen(Path.Combine(AppContext.BaseDirectory, "fixtures", "rar5-m5-solid.rar")));
        var items = model.PrepareDrag(null)!.Items.ToList();
        var parent = items.FindIndex(x => x.IsDirectory && x.RelativePath == "sub");
        var child = items.FindIndex(x => x.RelativePath == @"sub\z.txt");
        Assert.True(parent >= 0 && parent < child, $"Folder index {parent}, child index {child}.");
        using var stream = model.OpenDragStream(items[child]);
        using var output = new MemoryStream();
        stream.CopyTo(output);
        Assert.Equal(3000L, output.Length);
    }

    [Fact]
    public void A_drag_consumer_that_reads_exactly_the_advertised_size_must_see_a_late_crc_failure()
    {
        var path = Path.Combine(_root, "bad-crc.rar");
        File.WriteAllBytes(path, new Rar5Builder().AddFile("notes.txt", [1, 2, 3], new FileOpts { CrcOverride = 0 }).Build());
        using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
        Assert.True(model.TryOpen(path));
        var item = Assert.Single(model.PrepareDrag(null)!.Items);
        Assert.Equal(3L, item.Size);
        using var stream = new StreamAdapter(model.OpenDragStream(item), item.Size);
        var buffer = new byte[3];
        var count = Marshal.AllocCoTaskMem(4);
        try
        {
            var fault = Record.Exception(() => stream.Read(buffer, 3, count));
            if (fault is null)
            {
                Assert.Equal(3, Marshal.ReadInt32(count));
                // Verify that the fixture actually fails, then flag the too-late error.
                var late = Assert.Throws<COMException>(() => stream.Read(buffer, 1, count));
                Assert.Equal(unchecked((int)0x8003001E), late.HResult);
                Assert.Fail("Read returned all 3 bytes. The CRC error surfaced only on a fourth-byte request.");
            }
            Assert.Equal(unchecked((int)0x8003001E), Assert.IsType<COMException>(fault).HResult);
        }
        finally { Marshal.FreeCoTaskMem(count); }
    }

    [Fact]
    public void Decoder_block_boundaries_do_not_look_like_end_of_file_to_a_drag_consumer()
    {
        var bytes = TestData.Random(2 * 1024 * 1024, 23);
        using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
        Assert.True(model.TryOpen(Zip("large", new ZipBuilder().Add("payload.bin", bytes))));
        var item = Assert.Single(model.PrepareDrag(null)!.Items);
        using var stream = new StreamAdapter(model.OpenDragStream(item), item.Size);
        var buffer = new byte[1280 * 1024];
        var count = Marshal.AllocCoTaskMem(4);
        try
        {
            stream.Read(buffer, buffer.Length, count);
            Assert.Equal(buffer.Length, Marshal.ReadInt32(count));
            Assert.Equal(bytes.Take(buffer.Length), buffer);
        }
        finally { Marshal.FreeCoTaskMem(count); }
    }

    public void Dispose() => Directory.Delete(_root, true);
}
