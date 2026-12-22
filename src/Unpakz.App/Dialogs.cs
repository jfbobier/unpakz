using System.Windows.Forms;
using Unpakz.Presentation;

namespace Unpakz.App;

/// <summary>The native folder picker (the Vista-style dialog), opened next to the archive.</summary>
internal sealed class FormsFolderPicker : IFolderPicker
{
    public string? Pick(string title, string? startFolder)
    {
        using (var dialog = new FolderBrowserDialog { Description = title, ShowNewFolderButton = true, SelectedPath = startFolder ?? string.Empty })
            return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK ? dialog.SelectedPath : null;
    }
}

internal sealed class FormsPrompt : IPrompt
{
    public ReplaceChoice AskReplace(string message)
    {
        using var dialog = new ReplaceDialog(message);
        dialog.ShowDialog(Form.ActiveForm);
        return dialog.Choice;
    }
}
