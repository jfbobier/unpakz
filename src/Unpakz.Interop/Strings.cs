namespace Unpakz.Interop;

/// <summary>Error and result text of the managed layer (Resources/Strings*.resx), read in the current UI language. Member name = resource name.</summary>
internal static class Strings
{
    internal static readonly TextResources Resources = new("Unpakz.Interop.Resources.Strings", typeof(Strings).Assembly);

    internal static string ErrorMissingVolume(string part) => Resources.Format(nameof(ErrorMissingVolume), part);
    internal static string ErrorCancelled => Resources.Get(nameof(ErrorCancelled));
    internal static string ErrorFileNotFound(string path) => Resources.Format(nameof(ErrorFileNotFound), path);
    internal static string ErrorFolderNotFound(string detail) => Resources.Format(nameof(ErrorFolderNotFound), detail);
    internal static string ErrorAccessDenied => Resources.Get(nameof(ErrorAccessDenied));
    internal static string ErrorDiskFull => Resources.Get(nameof(ErrorDiskFull));
    internal static string ErrorFileOperation(string detail) => Resources.Format(nameof(ErrorFileOperation), detail);
    internal static string ErrorUnexpected(string type, string detail) => Resources.Format(nameof(ErrorUnexpected), type, detail);
    internal static string ErrorCorrupt(string detail) => Resources.Format(nameof(ErrorCorrupt), detail);
    internal static string ErrorUnsupported(string detail) => Resources.Format(nameof(ErrorUnsupported), detail);
    internal static string ErrorLimitExceeded(string detail) => Resources.Format(nameof(ErrorLimitExceeded), detail);
    internal static string ErrorUnsafePath(string detail) => Resources.Format(nameof(ErrorUnsafePath), detail);
    internal static string ErrorDestinationExists => Resources.Get(nameof(ErrorDestinationExists));
    internal static string ErrorConflict(string detail) => Resources.Format(nameof(ErrorConflict), detail);
    internal static string NotAnArchive => Resources.Get(nameof(NotAnArchive));
    internal static string DragNoSize => Resources.Get(nameof(DragNoSize));
    internal static string DragRefusedName => Resources.Get(nameof(DragRefusedName));
    internal static string DragUnsafeName => Resources.Get(nameof(DragUnsafeName));
    internal static string DragPathTooLong => Resources.Get(nameof(DragPathTooLong));
    internal static string DragDuplicateName => Resources.Get(nameof(DragDuplicateName));
    internal static string DescriptorPathTooLong => Resources.Get(nameof(DescriptorPathTooLong));

    internal static string ExtractedFiles(long count, string destination) => Resources.Count(nameof(ExtractedFiles), count, destination);
    internal static string SkippedEntries(long count) => Resources.Count(nameof(SkippedEntries), count);
}
