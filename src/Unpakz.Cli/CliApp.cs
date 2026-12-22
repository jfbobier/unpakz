using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Unpakz.Interop;

namespace Unpakz.Cli;

/// <summary>Command line: zipcurrent-cli l|x|t archive [options]. Returns 0 on success, 1 on an archive/IO error, 2 on bad usage, 130 if cancelled.</summary>
public static class CliApp
{
    public const int Ok = 0, Failed = 1, Usage = 2, Cancelled = 130;

    /// <summary>Major.minor.patch from Directory.Build.props.</summary>
    private static string Version => typeof(CliApp).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static int Run(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        if (args is null) throw new ArgumentNullException(nameof(args));
        if (output is null) throw new ArgumentNullException(nameof(output));
        if (error is null) throw new ArgumentNullException(nameof(error));

        if (args.Length == 0 || args[0] == "-h" || args[0] == "--help" || args[0] == "help") { output.WriteLine(Strings.Help(Version)); return args.Length == 0 ? Usage : Ok; }
        if (args[0] == "--version") { output.WriteLine("ZipCurrent " + Version); return Ok; }
        if (args.Length < 2) { error.WriteLine(Strings.MissingArchive); return Usage; }

        var command = args[0];
        if (command != "l" && command != "x" && command != "t") { error.WriteLine(Strings.UnknownCommand(Sanitize(command))); return Usage; }

        string? destination = null;
        var policy = OverwritePolicy.Fail;
        var here = false;
        var paths = new List<string>();
        for (var i = 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-o" when i + 1 < args.Length: destination = args[++i]; break;
                case "-o": error.WriteLine(Strings.NeedsFolder); return Usage;
                case "--overwrite": policy = OverwritePolicy.Replace; break;
                case "--skip": policy = OverwritePolicy.Skip; break;
                case "--here": here = true; break;
                default:
                    if (args[i].StartsWith("-", StringComparison.Ordinal)) { error.WriteLine(Strings.UnknownOption(Sanitize(args[i]))); return Usage; }
                    paths.Add(args[i]);
                    break;
            }
        }

        try
        {
            using var session = ArchiveSession.Open(args[1]);
            switch (command)
            {
                case "l": return List(session, output);
                case "t": return Test(session, output, error, cancellationToken);
                default: return Extract(session, output, error, destination, here, policy, paths, cancellationToken);
            }
        }
        catch (OperationCanceledException) { error.WriteLine(Strings.Cancelled); return Cancelled; }
        catch (Exception ex) when (ex is UnpakzException || ex is IOException || ex is UnauthorizedAccessException)
        {
            error.WriteLine(FriendlyErrors.Describe(ex));
            return Failed;
        }
    }

    private static int List(ArchiveSession session, TextWriter output)
    {
        var inv = CultureInfo.InvariantCulture;
        output.WriteLine(Strings.ListHeader(session.VolumePaths.Count, session.Format));
        foreach (var e in session.Entries)
        {
            string type;
            switch (e.Kind)
            {
                case EntryKind.Directory: type = "D"; break;
                case EntryKind.Symlink:
                case EntryKind.Hardlink: type = "L"; break;
                case EntryKind.Special: type = "S"; break;
                default: type = "-"; break;
            }

            var when = e.LastWriteUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", inv) ?? "                ";
            output.WriteLine(type + " " + e.Size.ToString(inv).PadLeft(14) + " " + when + "  " + Sanitize(e.Name));
        }

        return Ok;
    }

    private static int Test(ArchiveSession session, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var failures = 0;
        var tested = 0;
        foreach (var e in session.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (e.Kind != EntryKind.File) continue;
            try
            {
                session.ReadEntry(e.Index, (_, __) => !ct.IsCancellationRequested);     // decode and verify, discard the bytes
                tested++;
            }
            catch (UnpakzException ex)
            {
                ct.ThrowIfCancellationRequested();
                failures++;
                error.WriteLine(Sanitize(e.Name) + ": " + FriendlyErrors.Describe(ex));
            }
        }

        output.WriteLine(Strings.Tested(tested, failures));
        return failures == 0 ? Ok : Failed;
    }

    private static int Extract(ArchiveSession session, TextWriter output, TextWriter error, string? destination, bool here, OverwritePolicy policy, List<string> paths, CancellationToken ct)
    {
        var archivePath = session.VolumePaths[0];
        destination ??= here ? DestinationNaming.DirectoryOf(archivePath) : DestinationNaming.FolderNextTo(archivePath);

        var options = new ExtractOptions { Overwrite = policy, Cancellation = ct };
        if (paths.Count > 0)
        {
            var wanted = new List<int>();
            foreach (var p in paths)
            {
                var normalized = EntrySelection.Normalize(p);
                var hit = session.Entries.Where(e => EntrySelection.Normalize(e.Name) == normalized || EntrySelection.Normalize(e.Name).StartsWith(normalized + "/", StringComparison.Ordinal)).Select(e => (int)e.Index).ToList();
                if (hit.Count == 0) { error.WriteLine(Strings.NotInArchive(Sanitize(p))); return Failed; }
                wanted.AddRange(hit);
            }

            var keep = EntrySelection.Expand(session.Entries, wanted);
            options.Filter = e => keep.Contains((int)e.Index);
        }

        var result = session.Extract(destination, options);
        output.WriteLine(Strings.Extracted((long)Math.Min(result.Files, long.MaxValue), destination));
        if (result.Skipped > 0) output.WriteLine(Strings.Skipped((long)Math.Min(result.Skipped, long.MaxValue)));
        return Ok;
    }

    private static string Sanitize(string name) => new(name.Select(c => char.IsControl(c) ? '?' : c).ToArray());
}
