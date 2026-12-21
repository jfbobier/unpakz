using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Unpakz.Interop;

namespace Unpakz.Presentation;

/// <summary>
/// Everything the main window does, with no UI in it: open an archive, extract all / here / to a named folder / a selection, report
/// progress, cancel, prepare a drag. The windows only bind to this and forward clicks.
/// </summary>
public sealed class MainViewModel : IDisposable
{
    private readonly IFolderPicker _picker;
    private readonly IPrompt _prompt;
    private readonly Func<string, ArchiveSession> _opener;
    private CancellationTokenSource? _cts;
    private string _status = "Ctrl+O to open an archive";
    private double _progress;
    private bool _busy;

    public MainViewModel(IFolderPicker picker, IPrompt prompt, Func<string, ArchiveSession>? opener = null)
    {
        _picker = picker ?? throw new ArgumentNullException(nameof(picker));
        _prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
        _opener = opener ?? ArchiveSession.Open;
    }

    /// <summary>Raised with the property name after a property changes. May be raised from a worker thread: views must marshal.</summary>
    public event Action<string>? Changed;

    public string? ArchivePath { get; private set; }

    public ArchiveSession? Source { get; private set; }

    public bool IsOpen => Source is not null;

    /// <summary>File name, then <see cref="Details"/>.</summary>
    public string Summary { get; private set; } = string.Empty;

    /// <summary>Format, number of files, size, parts: everything except the name (which the window shows on its own).</summary>
    public string Details { get; private set; } = string.Empty;

    public RunStatus? LastStatus { get; private set; }

    public string Status
    {
        get => _status;
        private set { _status = value; Changed?.Invoke(nameof(Status)); }
    }

    public double Progress
    {
        get => _progress;
        private set { _progress = value; Changed?.Invoke(nameof(Progress)); }
    }

    public bool IsBusy
    {
        get => _busy;
        private set { _busy = value; Changed?.Invoke(nameof(IsBusy)); }
    }

    public bool TryOpen(string path)
    {
        if (IsBusy) return false;
        Close();
        LastStatus = null;
        Progress = 0;
        try
        {
            var source = _opener(path);
            Source = source;
            var details = Describe(source);
            ArchivePath = Path.GetFullPath(path);
            Details = details;
            Summary = Path.GetFileName(ArchivePath) + " · " + Details;
            Status = "Ready.";
            Changed?.Invoke(nameof(Summary));
            Changed?.Invoke(nameof(IsOpen));
            return true;
        }
        catch (Exception ex) when (ex is UnpakzException or IOException or UnauthorizedAccessException)
        {
            Close();
            LastStatus = RunStatus.Failed;
            Status = FriendlyErrors.Describe(ex);
            Changed?.Invoke(nameof(IsOpen));
            return false;
        }
    }

    private static string Describe(ArchiveSession source)
    {
        var inv = CultureInfo.InvariantCulture;
        var files = source.Entries.Count(e => e.Kind == EntryKind.File);
        var text = source.Format + " · " + files.ToString(inv) + " files · " + FormatSize(source.TotalBytes);
        if (source.VolumePaths.Count > 1) text += " · " + source.VolumePaths.Count.ToString(inv) + " parts";
        return text;
    }

    public static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return v.ToString(u == 0 ? "0" : "0.#", CultureInfo.InvariantCulture) + " " + units[u];
    }

    // ---- operations ----
    public Task ExtractAllAsync() => PickAndRunAsync("Extract all files to", null);

    public Task ExtractSelectedAsync(IReadOnlyCollection<int> entryIndexes)
    {
        if (entryIndexes is null) throw new ArgumentNullException(nameof(entryIndexes));
        if (entryIndexes.Count == 0)
        {
            Status = "Select one or more files first.";
            return Task.CompletedTask;
        }

        return PickAndRunAsync("Extract the selected files to", entryIndexes);
    }

    public Task ExtractHereAsync() => RunAsync(DestinationNaming.DirectoryOf(RequirePath()), null);

    public Task ExtractToNamedFolderAsync() => RunAsync(DestinationNaming.FolderNextTo(RequirePath()), null);

    private async Task PickAndRunAsync(string title, IReadOnlyCollection<int>? selection)
    {
        if (!IsOpen || IsBusy) return;
        var destination = _picker.Pick(title, DestinationNaming.DirectoryOf(RequirePath()));
        if (destination is null || string.IsNullOrWhiteSpace(destination)) return;
        await RunAsync(destination, selection).ConfigureAwait(false);
    }

    private string RequirePath() => ArchivePath ?? throw new InvalidOperationException("No archive is open.");

    private async Task RunAsync(string destination, IReadOnlyCollection<int>? selection)
    {
        var session = Source;
        if (session is null || IsBusy) return;
        var context = SynchronizationContext.Current;      // dialogs must be shown on the thread that started the operation
        LastStatus = null;
        IsBusy = true;
        Status = "Extracting…";                  // before the first progress event, so no listener sees "Ready." while busy
        Progress = 0;
        _cts = new CancellationTokenSource();
        try
        {
            var progress = new ImmediateProgress<ExtractionProgress>(p => Progress = p.TotalBytes > 0 ? Math.Min(1.0, (double)p.BytesWritten / p.TotalBytes) : 0);
            var outcome = await ExtractionRunner.RunAsync(session, destination, selection, OverwritePolicy.Fail, progress, _cts.Token).ConfigureAwait(false);

            if (outcome.Status == RunStatus.Failed && outcome.Error == UnpakzStatus.DestinationExists
                && !_cts.IsCancellationRequested
                && Ask(context, "Some files already exist in " + destination + ". Replace them?"))
            {
                Progress = 0;
                outcome = await ExtractionRunner.RunAsync(session, destination, selection, OverwritePolicy.Replace, progress, _cts.Token).ConfigureAwait(false);
            }

            if (outcome.Status == RunStatus.Success) Progress = 1;
            LastStatus = outcome.Status;
            Status = outcome.Message;
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            IsBusy = false;
        }
    }

    private bool Ask(SynchronizationContext? context, string message)
    {
        if (context is null) return _prompt.ConfirmReplace(message);
        var answer = false;
        context.Send(_ => answer = _prompt.ConfirmReplace(message), null);
        return answer;
    }

    public void Cancel() => _cts?.Cancel();

    // ---- drag out ----
    /// <summary>The files a drag would carry (null = everything), or null if the archive cannot be dragged (reason in <see cref="Status"/>).</summary>
    public VirtualFileList? PrepareDrag(IReadOnlyCollection<int>? entryIndexes)
    {
        if (!IsOpen) return null;
        try
        {
            return VirtualFileList.Build(Source!, entryIndexes);
        }
        catch (UnpakzException ex)
        {
            Status = FriendlyErrors.Describe(ex);
            return null;
        }
    }

    /// <summary>A forward-only stream with the decoded bytes of one dragged file. Nothing is written to disk.</summary>
    public Stream OpenDragStream(VirtualFile file)
    {
        if (file is null) throw new ArgumentNullException(nameof(file));
        var session = Source ?? throw new InvalidOperationException("No archive is open.");
        if (!file.BelongsTo(session)) throw new UnpakzException(UnpakzStatus.Io, "The archive changed. Start the drag again.");
        return EntryStream.Open(session, session.Entries[file.EntryIndex]);
    }

    private void Close()
    {
        Source?.Dispose();
        Source = null;
        ArchivePath = null;
        Summary = string.Empty;
        Details = string.Empty;
    }

    public void Dispose()
    {
        _cts?.Cancel();
        Close();
        Changed?.Invoke(nameof(IsOpen));
    }

    private sealed class ImmediateProgress<T> : IProgress<T>
    {
        private readonly Action<T> _report;

        public ImmediateProgress(Action<T> report) => _report = report;

        public void Report(T value) => _report(value);
    }
}
