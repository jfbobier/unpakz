using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Unpakz.Presentation;
using Unpakz.Windows;

namespace Unpakz.App;

/// <summary>
/// The file list: every file and folder in the archive. Pick any of them (picking a folder takes everything inside) and extract them to a
/// folder, or drag them onto an Explorer folder. The header shows the sort order, a right click offers the actions, and typing in the
/// search box filters once typing pauses (a filter over a large archive is not free).
/// </summary>
internal sealed class FileListForm : Form
{
    /// <summary>Usual widths of Size, Modified and Type at 9 pt and 96 dpi: room for a size, a date and time, a type.</summary>
    private static readonly int[] UsualWidths = { 320, 90, 130, 90 };

    private readonly MainViewModel _main;
    private readonly FileListViewModel _model;
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, VirtualMode = true, FullRowSelect = true, MultiSelect = true, HideSelection = false, AllowColumnReorder = false };
    private readonly TextBox _filter = new() { Dock = DockStyle.Fill };
    private readonly Button _extract = new() { AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
    private readonly Label _find = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _count = new() { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText };
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _menuExtract = new() { Name = "MenuExtract" };
    private readonly ToolStripMenuItem _menuSelectAll = new() { Name = "MenuSelectAll" };
    private readonly Timer _filterTimer = new() { Interval = FilterDelayMs };
    private ListColumn _sortColumn = ListColumn.Name;
    private bool _ascending = true;

    /// <summary>How long typing must pause before the list is filtered.</summary>
    internal const int FilterDelayMs = 200;

    public FileListForm(MainViewModel main)
    {
        _main = main ?? throw new ArgumentNullException(nameof(main));
        _model = new FileListViewModel(main);
        Name = "FileListForm"; _list.Name = "List"; _filter.Name = "Filter"; _extract.Name = "ExtractSelected"; _count.Name = "Count"; _find.Name = "FindLabel";
        MinimumSize = new Size(560, 360);
        ClientSize = new Size(760, 520);
        StartPosition = FormStartPosition.CenterParent;
        Font = SystemFonts.MessageBoxFont ?? Font;      // Segoe UI 9 on Windows 11 (net48 would otherwise default to MS Sans Serif)
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;

        WindowStyle.Apply(this, _extract);
        _filter.Dock = DockStyle.None;
        _filter.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _list.Columns.Add(string.Empty, 320);
        _list.Columns.Add(string.Empty, UsualWidths[1], HorizontalAlignment.Right);
        _list.Columns.Add(string.Empty, UsualWidths[2]);
        _list.Columns.Add(string.Empty, UsualWidths[3]);
        _list.RetrieveVirtualItem += OnRetrieve;
        _list.ColumnClick += OnColumnClick;
        _list.ItemDrag += OnItemDrag;
        _list.SelectedIndexChanged += OnSelectionChanged;
        _list.VirtualListSize = _model.RowCount;
        _list.Resize += (_, _) => FitNameColumn();
        _list.HandleCreated += (_, _) => ShowSortArrow();
        Shown += (_, _) => { FitNameColumn(); ShowSortArrow(); };

        _menu.Name = "ListMenu";
        _menu.Items.AddRange([_menuExtract, _menuSelectAll]);
        _menu.Opening += (_, _) => UpdateMenu();
        _menuExtract.Click += async (_, _) => await ExtractSelectedAsync();
        _menuSelectAll.Click += (_, _) => SelectAll();
        _list.ContextMenuStrip = _menu;

        var top = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, AutoSize = true, Padding = new Padding(10, 10, 10, 6) };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.Controls.Add(_find, 0, 0);
        top.Controls.Add(_filter, 1, 0);
        top.Controls.Add(_extract, 2, 0);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(10, 6, 10, 8) };
        bottom.Controls.Add(_count);

        Controls.Add(_list);
        Controls.Add(bottom);
        Controls.Add(top);

        _filter.TextChanged += (_, _) => { _filterTimer.Stop(); _filterTimer.Start(); };
        _filterTimer.Tick += (_, _) => ApplyFilter();
        _filter.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            ApplyFilter();
            e.SuppressKeyPress = true;
        };
        _extract.Click += async (_, _) => await ExtractSelectedAsync();
        KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.F) { _filter.Focus(); _filter.SelectAll(); e.SuppressKeyPress = true; }
            else if (_list.Focused && e.Control && e.KeyCode == Keys.A) { SelectAll(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter && _list.Focused) { e.Handled = true; await ExtractSelectedAsync(); }
            else if (e.KeyCode == Keys.Escape) Close();
        };
        _main.Changed += OnMainChanged;

        ApplyLanguage();
    }

    /// <summary>Writes the window's text in the current UI language; the rows (Type column) follow when they are drawn again.</summary>
    internal void ApplyLanguage()
    {
        Text = Strings.ListTitle(System.IO.Path.GetFileName(_main.ArchivePath ?? string.Empty));
        _find.Text = Strings.ListFind;
        _filter.AccessibleName = Strings.ListFindAccessible;
        _list.Columns[0].Text = Strings.ListColumnName;
        _list.Columns[1].Text = Strings.ListColumnSize;
        _list.Columns[2].Text = Strings.ListColumnModified;
        _list.Columns[3].Text = Strings.ListColumnType;
        FitColumns();
        ShowSortArrow();
        _list.Invalidate();
        UpdateButtons();
    }

    /// <summary>Filters the list by what is in the search box now, without waiting for typing to pause.</summary>
    internal void ApplyFilter()
    {
        _filterTimer.Stop();
        if (_model.Filter == _filter.Text) return;
        _model.Filter = _filter.Text;
        Refill();
    }

    /// <summary>True while a filter is waiting for typing to pause.</summary>
    internal bool FilterPending => _filterTimer.Enabled;

    internal ContextMenuStrip ListMenu => _menu;

    private void ShowSortArrow() => HeaderSortArrow.Show(_list, (int)_sortColumn, _ascending);

    private void OnMainChanged(string name)
    {
        if (name != nameof(MainViewModel.IsBusy) || !IsHandleCreated || IsDisposed) return;
        try { BeginInvoke(UpdateButtons); }
        catch (InvalidOperationException) when (IsDisposed || !IsHandleCreated) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _main.Changed -= OnMainChanged;
            _filterTimer.Dispose();
            _menu.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        FitColumns();
    }

    /// <summary>
    /// Size, Modified and Type keep their usual width, grown with the font (larger text in Windows settings), and are never narrower than
    /// their header needs in the current language. Name takes the rest.
    /// </summary>
    private void FitColumns()
    {
        if (_list.Columns.Count < UsualWidths.Length) return;     // the window font is set before the columns exist
        var grow = Font.Size / 9F;
        for (var i = 1; i < _list.Columns.Count; i++)
        {
            var usual = (int)Math.Ceiling(LogicalToDeviceUnits(UsualWidths[i]) * grow);
            var header = TextRenderer.MeasureText(_list.Columns[i].Text, _list.Font).Width + LogicalToDeviceUnits(16);
            _list.Columns[i].Width = Math.Max(usual, header);
        }

        FitNameColumn();
    }

    /// <summary>The Name column takes whatever width the other columns leave, so nothing needs a horizontal scrollbar.</summary>
    private void FitNameColumn()
    {
        var others = 0;
        for (var i = 1; i < _list.Columns.Count; i++) others += _list.Columns[i].Width;
        var available = _list.ClientSize.Width - others - SystemInformation.VerticalScrollBarWidth;
        _list.Columns[0].Width = Math.Max(LogicalToDeviceUnits(160), available);
    }

    private void OnRetrieve(object? sender, RetrieveVirtualItemEventArgs e)
    {
        var inv = CultureInfo.CurrentCulture;
        var row = _model.GetRow(e.ItemIndex);
        var item = new ListViewItem(row.Path);
        item.SubItems.Add(row.IsFolder ? string.Empty : MainViewModel.FormatSize(row.Size));
        item.SubItems.Add(row.Modified?.ToString("g", inv) ?? string.Empty);
        item.SubItems.Add(row.Type);
        e.Item = item;
    }

    private void OnColumnClick(object? sender, ColumnClickEventArgs e) => SortByColumn(e.Column);

    internal void SortByColumn(int index)
    {
        var column = (ListColumn)index;
        _ascending = column == _sortColumn ? !_ascending : true;
        _sortColumn = column;
        // Sorting reorders the existing ListRow objects, including implied folders.
        var picked = new HashSet<ListRow>(Selected().Select(_model.GetRow));
        _model.SortBy(column, _ascending);
        _list.BeginUpdate();
        _list.SelectedIndexChanged -= OnSelectionChanged;
        try
        {
            Refill();
            if (picked.Count > 0)
                for (var i = 0; i < _model.RowCount; i++)
                    if (picked.Contains(_model.GetRow(i))) _list.SelectedIndices.Add(i);
        }
        finally
        {
            _list.EndUpdate();
            _list.SelectedIndexChanged += OnSelectionChanged;
            UpdateButtons();
        }

        ShowSortArrow();
    }

    private void OnSelectionChanged(object? sender, EventArgs e) => UpdateButtons();

    private void Refill()
    {
        _list.VirtualListSize = _model.RowCount;
        _list.SelectedIndices.Clear();
        _list.Invalidate();
        UpdateButtons();
    }

    internal void SelectAll()
    {
        _list.BeginUpdate();
        _list.SelectedIndexChanged -= OnSelectionChanged;
        try
        {
            for (var i = 0; i < _list.VirtualListSize; i++) _list.SelectedIndices.Add(i);
        }
        finally
        {
            _list.EndUpdate();
            _list.SelectedIndexChanged += OnSelectionChanged;
            UpdateButtons();
        }
    }

    private int[] Selected() => [.. _list.SelectedIndices.Cast<int>()];

    internal async System.Threading.Tasks.Task ExtractSelectedAsync() => await _model.ExtractSelectedAsync(Selected());

    private void OnItemDrag(object? sender, ItemDragEventArgs e)
    {
        var rows = Selected();
        if (rows.Length == 0 || _main.IsBusy) return;
        var drag = _model.PrepareDrag(rows);
        if (drag is null) { MessageBox.Show(this, _main.Status, Strings.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        using var data = new VirtualFileDataObject(drag.Items, _main.OpenDragStream);
        DoDragDrop(data, DragDropEffects.Copy);
    }

    private void UpdateButtons()
    {
        var n = _list.SelectedIndices.Count;
        _extract.Enabled = n > 0 && !_main.IsBusy;
        _extract.Text = n > 1 ? Strings.ListExtractCount(n) : Strings.ListExtractSelected;
        _count.Text = n > 0 ? Strings.ListSelected(n, _model.RowCount) : Strings.ListItems(_model.RowCount);
        UpdateMenu();
    }

    private void UpdateMenu()
    {
        var n = _list.SelectedIndices.Count;
        _menuExtract.Text = _extract.Text;
        _menuExtract.Enabled = n > 0 && !_main.IsBusy;
        _menuSelectAll.Text = Strings.ListSelectAll;
        _menuSelectAll.Enabled = _list.VirtualListSize > 0;
    }
}
