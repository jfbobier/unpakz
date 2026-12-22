using System;
using System.Drawing;
using System.Windows.Forms;
using Unpakz.Presentation;

namespace Unpakz.App;

/// <summary>
/// Some files already exist: replace them, skip them (keep them and extract the rest), or stop. Skip is the default (Enter): it never
/// destroys anything and still gets the work done. Escape or closing the window stops.
/// </summary>
internal sealed class ReplaceDialog : Form
{
    private readonly Label _message = new() { AutoSize = true, Margin = new Padding(0, 0, 0, 16) };
    private readonly Button _replace = new() { AutoSize = true, Padding = new Padding(10, 3, 10, 3) };
    private readonly Button _skip = new() { AutoSize = true, Padding = new Padding(10, 3, 10, 3) };
    private readonly Button _cancel = new() { AutoSize = true, Padding = new Padding(10, 3, 10, 3) };

    public ReplaceDialog(string message)
    {
        Name = "ReplaceDialog"; _message.Name = "Message"; _replace.Name = "Replace"; _skip.Name = "Skip"; _cancel.Name = "Cancel";
        Text = Strings.AppName;
        Font = SystemFonts.MessageBoxFont ?? Font;
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _message.UseMnemonic = false;
        _message.Text = message ?? throw new ArgumentNullException(nameof(message));
        _replace.Text = Strings.ReplaceButton;
        _skip.Text = Strings.SkipButton;
        _cancel.Text = Strings.MainCancel;
        _replace.Click += (_, _) => Answer(ReplaceChoice.Replace);
        _skip.Click += (_, _) => Answer(ReplaceChoice.Skip);
        _cancel.Click += (_, _) => Answer(ReplaceChoice.Cancel);
        AcceptButton = _skip;
        CancelButton = _cancel;

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
        buttons.Controls.AddRange([_cancel, _skip, _replace]);
        foreach (Control b in buttons.Controls) b.Margin = new Padding(8, 0, 0, 0);

        var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(18, 16, 14, 14) };
        root.Controls.Add(_message, 0, 0);
        root.Controls.Add(buttons, 0, 1);
        Controls.Add(root);
        FontChanged += (_, _) => FitMessage();
        FitMessage();
    }

    /// <summary>The answer; Cancel unless a button said otherwise.</summary>
    public ReplaceChoice Choice { get; private set; } = ReplaceChoice.Cancel;

    /// <summary>Messages wrap at about the width of a message box, and never make the window narrower than its buttons.</summary>
    private void FitMessage()
    {
        var buttons = _replace.PreferredSize.Width + _skip.PreferredSize.Width + _cancel.PreferredSize.Width + LogicalToDeviceUnits(24);
        _message.MaximumSize = new Size(Math.Max(LogicalToDeviceUnits(380), buttons), 0);
        _message.MinimumSize = new Size(buttons, 0);
    }

    private void Answer(ReplaceChoice choice)
    {
        Choice = choice;
        DialogResult = choice == ReplaceChoice.Cancel ? DialogResult.Cancel : DialogResult.OK;
        Close();
    }
}
