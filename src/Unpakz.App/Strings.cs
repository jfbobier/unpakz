using Unpakz.Interop;

namespace Unpakz.App;

/// <summary>Text of the windows (Resources/Strings*.resx), read in the current UI language. Member name = resource name.</summary>
internal static class Strings
{
    /// <summary>The product name. It is never translated.</summary>
    internal const string AppName = "ZipCurrent";

    internal static readonly TextResources Resources = new("Unpakz.App.Resources.Strings", typeof(Strings).Assembly);

    internal static string MainExtractTo => Resources.Get(nameof(MainExtractTo));
    internal static string MainOpenArchive => Resources.Get(nameof(MainOpenArchive));
    internal static string MainExtractHere => Resources.Get(nameof(MainExtractHere));
    internal static string MainExtractNamed(string folder) => Resources.Format(nameof(MainExtractNamed), folder);
    internal static string MainShowFiles => Resources.Get(nameof(MainShowFiles));
    internal static string MainCancel => Resources.Get(nameof(MainCancel));
    internal static string ReplaceButton => Resources.Get(nameof(ReplaceButton));
    internal static string SkipButton => Resources.Get(nameof(SkipButton));
    internal static string MainOpenAnother => Resources.Get(nameof(MainOpenAnother));
    internal static string MainIntegration => Resources.Get(nameof(MainIntegration));
    internal static string MainTitleEmpty => Resources.Get(nameof(MainTitleEmpty));
    internal static string MainSubtitleEmpty => Resources.Get(nameof(MainSubtitleEmpty));
    internal static string MainDragAll => Resources.Get(nameof(MainDragAll));
    internal static string MainDropHere => Resources.Get(nameof(MainDropHere));
    internal static string OpenDialogTitle => Resources.Get(nameof(OpenDialogTitle));
    internal static string OpenDialogArchives => Resources.Get(nameof(OpenDialogArchives));
    internal static string OpenDialogAllFiles => Resources.Get(nameof(OpenDialogAllFiles));
    internal static string ListTitle(string archive) => Resources.Format(nameof(ListTitle), archive);
    internal static string ListFind => Resources.Get(nameof(ListFind));
    internal static string ListFindAccessible => Resources.Get(nameof(ListFindAccessible));
    internal static string ListSelectAll => Resources.Get(nameof(ListSelectAll));
    internal static string ListExtractSelected => Resources.Get(nameof(ListExtractSelected));
    internal static string ListExtractCount(int count) => Resources.Format(nameof(ListExtractCount), count);
    internal static string ListColumnName => Resources.Get(nameof(ListColumnName));
    internal static string ListColumnSize => Resources.Get(nameof(ListColumnSize));
    internal static string ListColumnModified => Resources.Get(nameof(ListColumnModified));
    internal static string ListColumnType => Resources.Get(nameof(ListColumnType));
    internal static string RegisterDone => Resources.Get(nameof(RegisterDone));
    internal static string UnregisterDone => Resources.Get(nameof(UnregisterDone));
    internal static string LanguageLink(string language) => Resources.Format(nameof(LanguageLink), language);
    internal static string LanguageSystem(string language) => Resources.Format(nameof(LanguageSystem), language);

    internal static string ListSelected(long count, long total) => Resources.Count(nameof(ListSelected), count, total);
    internal static string ListItems(long count) => Resources.Count(nameof(ListItems), count);
}
