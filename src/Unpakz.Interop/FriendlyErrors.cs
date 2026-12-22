using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Unpakz.Interop;

/// <summary>
/// Plain-language text for errors in the UI language, safe to put on screen (no stack traces, no control characters, bounded length). Details
/// from the native library stay in English.
/// </summary>
public static class FriendlyErrors
{
    private const int MaxDetail = 300;
    private const int ErrorHandleDiskFull = 39, ErrorDiskFull = 112;

    public static string Describe(Exception error)
    {
        if (error is null) throw new ArgumentNullException(nameof(error));
        switch (error)
        {
            case UnpakzException { Status: UnpakzStatus.MissingVolume } m:
                return Strings.ErrorMissingVolume(m.Volume > 0 ? m.Volume.ToString(CultureInfo.InvariantCulture) : "?");
            case UnpakzException a: return ForArchive(a);
            case OperationCanceledException: return Strings.ErrorCancelled;
            case FileNotFoundException f: return Strings.ErrorFileNotFound(Clean(f.FileName ?? f.Message));
            case DirectoryNotFoundException d: return Strings.ErrorFolderNotFound(Clean(d.Message));
            case UnauthorizedAccessException: return Strings.ErrorAccessDenied;
            case IOException io when IsDiskFull(io): return Strings.ErrorDiskFull;
            case IOException io: return Strings.ErrorFileOperation(Clean(io.Message));
            default: return Strings.ErrorUnexpected(error.GetType().Name, Clean(error.Message));
        }
    }

    /// <summary>By the Win32 code, since Windows words the message in its own display language; the English wording is a fallback.</summary>
    private static bool IsDiskFull(IOException io)
    {
        var code = io.HResult & 0xFFFF;
        var win32 = (io.HResult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000);
        return (win32 && (code == ErrorDiskFull || code == ErrorHandleDiskFull))
            || io.Message.IndexOf("not enough space", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string ForArchive(UnpakzException a)
    {
        var detail = Clean(a.Message);
        switch (a.Status)
        {
            case UnpakzStatus.Corrupt: return Strings.ErrorCorrupt(detail);
            case UnpakzStatus.Unsupported: return Strings.ErrorUnsupported(detail);
            case UnpakzStatus.LimitExceeded: return Strings.ErrorLimitExceeded(detail);
            case UnpakzStatus.UnsafePath: return Strings.ErrorUnsafePath(detail);
            case UnpakzStatus.DestinationExists: return Strings.ErrorDestinationExists;
            case UnpakzStatus.Conflict: return Strings.ErrorConflict(detail);
            case UnpakzStatus.Io: return Strings.ErrorFileOperation(detail);
            default: return detail;
        }
    }

    private static string Clean(string text)
    {
        var sb = new StringBuilder(Math.Min(text.Length, MaxDetail));
        foreach (var c in text)
        {
            if (sb.Length >= MaxDetail) { sb.Append('…'); break; }
            sb.Append(char.IsControl(c) ? ' ' : c);
        }

        return sb.ToString().Trim();
    }
}
