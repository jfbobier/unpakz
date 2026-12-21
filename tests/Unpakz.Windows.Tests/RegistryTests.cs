using Microsoft.Win32;
using Unpakz.Interop;
using Unpakz.Windows;

namespace Unpakz.Windows.Tests;

public sealed class RegistryTests : IDisposable
{
    private readonly string _prefix = @"Software\ZipCurrentTests\" + Guid.NewGuid().ToString("N");
    private readonly RegistryWriter _writer;

    public RegistryTests() => _writer = new RegistryWriter(_prefix);

    public void Dispose()
    {
        _writer.DeletePrefix();
        using var parent = Registry.CurrentUser.OpenSubKey(@"Software\ZipCurrentTests", writable: true);
        if (parent is { SubKeyCount: 0, ValueCount: 0 }) Registry.CurrentUser.DeleteSubKey(@"Software\ZipCurrentTests", false);
    }

    [Theory]
    [InlineData(".zip")]
    [InlineData(".rar")]
    [InlineData(".tgz")]
    public void Registration_and_removal_preserve_other_handlers_and_defaults(string extension)
    {
        const string exe = @"C:\Program Files\ZipCurrent\ZipCurrent.exe";
        var key = @"Software\Classes\" + extension;
        var choices = key + @"\OpenWithProgids";
        var choice = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + extension + @"\UserChoice";
        _writer.SetValue(key, null, "Existing.Default");
        _writer.SetValue(choices, "Other.Reader", "");
        _writer.SetValue(choice, "ProgId", "Users.Reader");
        ShellIntegration.Register(exe, _writer);
        Assert.Equal("", Read(choices, "ZipCurrent.Archive"));
        Assert.Equal("", Read(@"Software\Classes\Applications\ZipCurrent.exe\SupportedTypes", extension));
        Assert.Equal("ZipCurrent.Archive", Read(@"Software\ZipCurrent\Capabilities\FileAssociations", extension));
        Assert.Equal(@"Software\ZipCurrent\Capabilities", Read(@"Software\RegisteredApplications", "ZipCurrent"));
        Assert.Equal($"\"{exe}\" \"%1\"", Read(@"Software\Classes\Applications\ZipCurrent.exe\shell\open\command", null));
        Assert.Equal("Existing.Default", Read(key, null));
        Assert.Equal("Users.Reader", Read(choice, "ProgId"));
        ShellIntegration.Unregister(_writer);
        Assert.Null(Read(choices, "ZipCurrent.Archive"));
        Assert.Equal("", Read(choices, "Other.Reader"));
        Assert.Equal("Existing.Default", Read(key, null));
        Assert.Equal("Users.Reader", Read(choice, "ProgId"));
    }

    private string? Read(string key, string? name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(_prefix + "\\" + key);
        return k?.GetValue(name ?? string.Empty) as string;
    }

    [Fact]
    public void The_plan_really_lands_in_the_registry_and_really_goes_away()
    {
        const string exe = @"C:\Program Files\ZipCurrent\ZipCurrent.exe";
        var plan = FileAssociationPlan.Build(exe);
        plan.Apply(_writer);
        plan.Apply(_writer);

        Assert.Equal($"\"{exe}\" \"%1\"", Read(@"Software\Classes\ZipCurrent.Archive\shell\open\command", null));
        Assert.Equal("ZipCurrent.Archive", Read(@"Software\ZipCurrent\Capabilities\FileAssociations", ".rar"));
        Assert.Equal("", Read(@"Software\Classes\.zip\OpenWithProgids", "ZipCurrent.Archive"));

        FileAssociationPlan.Remove(_writer);
        Assert.Null(Read(@"Software\Classes\ZipCurrent.Archive\shell\open\command", null));
        Assert.Null(Read(@"Software\ZipCurrent\Capabilities\FileAssociations", ".rar"));
        Assert.Null(Read(@"Software\RegisteredApplications", "ZipCurrent"));
        Assert.Null(Read(@"Software\Classes\.zip\OpenWithProgids", "ZipCurrent.Archive"));
    }

    [Fact]
    public void Deleting_things_that_are_not_there_is_not_an_error_and_unrelated_values_survive()
    {
        _writer.SetValue(@"Software\Other", "keep", "me");
        _writer.SetValue(@"Software\ZipCurrent", "Preference", "keep");
        _writer.DeleteValue(@"Software\Nope", "x");
        _writer.DeleteKeyTree(@"Software\AlsoNope");
        FileAssociationPlan.Remove(_writer);
        Assert.Equal("me", Read(@"Software\Other", "keep"));
        Assert.Equal("keep", Read(@"Software\ZipCurrent", "Preference"));
    }
}
