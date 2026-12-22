using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Unpakz.App;

/// <summary>
/// The sort arrow in a list view's column header. The native header control draws it; WinForms on .NET Framework has no property for it.
/// </summary>
internal static class HeaderSortArrow
{
    private const int LvmGetHeader = 0x1000 + 31;
    private const int HdmGetItem = 0x1200 + 11, HdmSetItem = 0x1200 + 12;   // HDM_GETITEMW, HDM_SETITEMW
    private const int HdiFormat = 0x0004;
    private const int HdfSortDown = 0x0200, HdfSortUp = 0x0400;

    /// <summary>Shows the arrow on <paramref name="column"/> (up for ascending) and removes it from every other column.</summary>
    public static void Show(ListView list, int column, bool ascending)
    {
        if (list is null || !list.IsHandleCreated) return;
        var header = NativeMethods.SendMessage(list.Handle, LvmGetHeader, IntPtr.Zero, IntPtr.Zero);
        if (header == IntPtr.Zero) return;
        for (var i = 0; i < list.Columns.Count; i++)
        {
            var item = new HeaderItem { Mask = HdiFormat };
            if (NativeMethods.SendMessage(header, HdmGetItem, (IntPtr)i, ref item) == IntPtr.Zero) continue;
            item.Format &= ~(HdfSortUp | HdfSortDown);
            if (i == column) item.Format |= ascending ? HdfSortUp : HdfSortDown;
            NativeMethods.SendMessage(header, HdmSetItem, (IntPtr)i, ref item);
        }
    }

    /// <summary>The arrow the header shows on a column: what the user actually sees.</summary>
    public static SortOrder Read(ListView list, int column)
    {
        if (list is null || !list.IsHandleCreated) return SortOrder.None;
        var header = NativeMethods.SendMessage(list.Handle, LvmGetHeader, IntPtr.Zero, IntPtr.Zero);
        var item = new HeaderItem { Mask = HdiFormat };
        if (header == IntPtr.Zero || NativeMethods.SendMessage(header, HdmGetItem, (IntPtr)column, ref item) == IntPtr.Zero) return SortOrder.None;
        return (item.Format & HdfSortUp) != 0 ? SortOrder.Ascending : (item.Format & HdfSortDown) != 0 ? SortOrder.Descending : SortOrder.None;
    }
}

/// <summary>HDITEMW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct HeaderItem
{
    public int Mask;
    public int Width;
    public IntPtr Text;
    public IntPtr Bitmap;
    public int TextMax;
    public int Format;
    public IntPtr Param;
    public int Image;
    public int Order;
    public uint FilterType;
    public IntPtr Filter;
    public uint State;
}

internal static class NativeMethods
{
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    internal static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    internal static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, ref HeaderItem lParam);
}
