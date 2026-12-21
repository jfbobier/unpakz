using System.Drawing;
using System.Windows.Forms;

namespace Unpakz.App;

internal static class WindowStyle
{
    private static readonly Color Accent = Color.FromArgb(15, 83, 173);
    private static readonly Icon? AppIcon = Icon.ExtractAssociatedIcon(typeof(WindowStyle).Assembly.Location);

    public static void Apply(Form form, Button primary)
    {
        form.Icon = AppIcon;
        if (SystemInformation.HighContrast) return;
        form.BackColor = Color.White;
        form.ForeColor = Color.FromArgb(27, 47, 73);
        primary.FlatStyle = FlatStyle.Flat;
        primary.FlatAppearance.BorderSize = 0;
        primary.FlatAppearance.MouseOverBackColor = Color.FromArgb(12, 68, 139);
        primary.ForeColor = Color.White;
        primary.EnabledChanged += (_, _) => primary.BackColor = primary.Enabled ? Accent : SystemColors.Control;
        primary.BackColor = Accent;
    }
}
