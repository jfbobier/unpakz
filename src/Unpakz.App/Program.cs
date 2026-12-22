using System;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Unpakz.Presentation;
using Unpakz.Windows;

namespace Unpakz.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        var settings = new UserSettings();
        var languages = new LanguageChoice(CultureInfo.CurrentUICulture, () => settings.Language, name => settings.Language = name);
        languages.ApplyCurrent();

        if (args.Contains("--register", StringComparer.OrdinalIgnoreCase))
        {
            ShellIntegration.Register(Application.ExecutablePath);
            MessageBox.Show(Strings.RegisterDone, Strings.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        if (args.Contains("--unregister", StringComparer.OrdinalIgnoreCase))
        {
            ShellIntegration.Unregister();
            MessageBox.Show(Strings.UnregisterDone, Strings.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        using (var model = new MainViewModel(new FormsFolderPicker(), new FormsPrompt()))
        using (var form = new MainForm(model, languages))
        {
            var path = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
            if (path is not null) form.OpenArchive(path);
            Application.Run(form);
            return 0;
        }
    }
}
