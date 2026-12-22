using Unpakz.Interop;
using Unpakz.Presentation;
using Unpakz.Tests.Support;

namespace Unpakz.Windows.Tests;

public sealed class ArchiveIdentityTests : IDisposable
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
    public void Duplicate_names_inside_an_archive_do_not_prompt_for_replacement()
    {
        Sta.Run(() =>
        {
            var prompt = new FakePrompt(ReplaceChoice.Cancel);
            using var model = new MainViewModel(new FakePicker(Destination), prompt);
            Assert.True(model.TryOpen(Zip("duplicates", new ZipBuilder().Add("A.txt", [1]).Add("a.txt", [2]))));
            Finish(model.ExtractAllAsync());
            Assert.Equal(RunStatus.Failed, model.LastStatus);
            Assert.Equal(0, prompt.Asked);
        });
    }

    [Fact]
    public void A_selected_row_does_not_silently_extract_a_different_file_after_a_disk_change()
    {
        Sta.Run(() =>
        {
            using var model = new MainViewModel(new FakePicker(Destination), new FakePrompt(ReplaceChoice.Cancel));
            Assert.True(model.TryOpen(Zip("current", new ZipBuilder().Add("one.txt", [1]))));
            var list = new FileListViewModel(model);
            var row = list.IndexOfPath("one.txt");
            File.Move(model.ArchivePath!, Path.Combine(_root, "old.zip"));
            Zip("current", new ZipBuilder().Add("two.txt", [2]));
            Finish(list.ExtractSelectedAsync(new[] { row }));
            Assert.Equal(RunStatus.Success, model.LastStatus);
            Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(Destination, "one.txt")));
            Assert.False(File.Exists(Path.Combine(Destination, "two.txt")), "Extracted two.txt after the user picked one.txt.");
        });
    }

    [Fact]
    public void A_drag_stream_does_not_deliver_replacement_bytes_under_the_old_name()
    {
        using var model = new MainViewModel(new FakePicker(Destination), new FakePrompt(ReplaceChoice.Cancel));
        Assert.True(model.TryOpen(Zip("current", new ZipBuilder().Add("one.txt", [1]))));
        var file = Assert.Single(model.PrepareDrag(null)!.Items);
        File.Move(model.ArchivePath!, Path.Combine(_root, "old.zip"));
        Zip("current", new ZipBuilder().Add("two.txt", [2]));
        using var stream = model.OpenDragStream(file);
        Assert.Equal(1, stream.ReadByte());
        Assert.Equal(-1, stream.ReadByte());
    }

    [Fact]
    public void Browsing_prevents_in_place_writes_and_closing_releases_the_source()
    {
        var path = Zip("read", new ZipBuilder().Add("one.txt", [1]));
        using (var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel)))
        {
            Assert.True(model.TryOpen(path));
            Assert.Throws<IOException>(() => File.WriteAllBytes(path, [3]));
        }
        File.WriteAllBytes(path, [4]);
        Assert.Equal(4, File.ReadAllBytes(path)[0]);
    }

    [Fact]
    public void Multi_volume_sources_pin_every_part_including_middle_volumes()
    {
        var path = Samples.MultiVolume(_root);
        using var model = new MainViewModel(new FakePicker(null), new FakePrompt(ReplaceChoice.Cancel));
        Assert.True(model.TryOpen(path));
        Assert.True(model.Source!.VolumePaths.Count >= 3);
        var middle = model.Source.VolumePaths[1];
        Assert.Throws<IOException>(() => File.WriteAllBytes(middle, [5]));
        File.Move(middle, middle + ".old");
        File.WriteAllBytes(middle, [5]);
        var file = model.PrepareDrag(null)!.Items.Single(f => f.RelativePath == @"docs\guide.txt");
        using var input = model.OpenDragStream(file);
        using var output = new MemoryStream();
        input.CopyTo(output);
        Assert.Equal(Samples.Tree["docs/guide.txt"], output.ToArray());
    }

    public void Dispose() => Directory.Delete(_root, true);
}
