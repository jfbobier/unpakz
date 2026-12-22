using Unpakz.Interop;

namespace Unpakz.Presentation;

/// <summary>Status and label text of the view-models (Resources/Strings*.resx), read in the current UI language. Member name = resource name.</summary>
internal static class Strings
{
    internal static readonly TextResources Resources = new("Unpakz.Presentation.Resources.Strings", typeof(Strings).Assembly);

    internal static string StatusOpenHint => Resources.Get(nameof(StatusOpenHint));
    internal static string StatusReady => Resources.Get(nameof(StatusReady));
    internal static string StatusSelectFirst => Resources.Get(nameof(StatusSelectFirst));
    internal static string StatusExtracting => Resources.Get(nameof(StatusExtracting));
    internal static string PickExtractAll => Resources.Get(nameof(PickExtractAll));
    internal static string PickExtractSelected => Resources.Get(nameof(PickExtractSelected));
    internal static string ConfirmReplace(string destination) => Resources.Format(nameof(ConfirmReplace), destination);
    internal static string DragArchiveChanged => Resources.Get(nameof(DragArchiveChanged));
    internal static string KindFolder => Resources.Get(nameof(KindFolder));
    internal static string KindFile => Resources.Get(nameof(KindFile));
    internal static string KindLink => Resources.Get(nameof(KindLink));
    internal static string KindSpecial => Resources.Get(nameof(KindSpecial));

    internal static string FileCount(long count) => Resources.Count(nameof(FileCount), count);
    internal static string PartCount(long count) => Resources.Count(nameof(PartCount), count);
}
