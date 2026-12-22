using Unpakz.Interop;

namespace Unpakz.Cli;

/// <summary>Text of the command line (Resources/Strings*.resx), read in the current UI language. Member name = resource name.</summary>
internal static class Strings
{
    internal static readonly TextResources Resources = new("Unpakz.Cli.Resources.Strings", typeof(Strings).Assembly);

    internal static string Help(string version) => Resources.Format(nameof(Help), version);
    internal static string MissingArchive => Resources.Get(nameof(MissingArchive));
    internal static string UnknownCommand(string command) => Resources.Format(nameof(UnknownCommand), command);
    internal static string NeedsFolder => Resources.Get(nameof(NeedsFolder));
    internal static string UnknownOption(string option) => Resources.Format(nameof(UnknownOption), option);
    internal static string Cancelled => Resources.Get(nameof(Cancelled));
    internal static string NotInArchive(string path) => Resources.Format(nameof(NotInArchive), path);

    internal static string ListHeader(long volumes, string format) => Resources.Count(nameof(ListHeader), volumes, format);
    internal static string Tested(long passed, long failed) => Resources.Count(nameof(Tested), passed, failed);
    internal static string Extracted(long count, string destination) => Resources.Count(nameof(Extracted), count, destination);
    internal static string Skipped(long count) => Resources.Count(nameof(Skipped), count);
}
