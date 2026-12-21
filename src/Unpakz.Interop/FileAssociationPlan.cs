using System;
using System.Collections.Generic;

namespace Unpakz.Interop;

/// <summary>Abstraction over the Windows registry (HKEY_CURRENT_USER) so the registration logic is testable anywhere.</summary>
public interface IRegistryWriter
{
    void SetValue(string key, string? name, string value);

    void DeleteValue(string key, string name);

    void DeleteKeyTree(string key);
}

public sealed class RegistryWrite
{
    public RegistryWrite(string key, string? name, string value)
    {
        Key = key;
        Name = name;
        Value = value;
    }

    public string Key { get; }

    public string? Name { get; }

    public string Value { get; }
}

/// <summary>
/// The app applies this plan under HKCU and Setup uses HKLM. Windows controls the user's default.
/// </summary>
public sealed class FileAssociationPlan
{
    private const string ProgId = "ZipCurrent.Archive";
    private const string AppKey = @"Software\Classes\Applications\ZipCurrent.exe";
    private static readonly string[] Extensions = { ".zip", ".rar", ".tgz" };

    private FileAssociationPlan(IReadOnlyList<RegistryWrite> writes) => Writes = writes;

    public IReadOnlyList<RegistryWrite> Writes { get; }

    public static FileAssociationPlan Build(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) throw new ArgumentException("An executable path is required.", nameof(exePath));
        if (exePath.IndexOf('"') >= 0) throw new ArgumentException("The executable path must not contain quotes.", nameof(exePath));
        var drive = exePath.Length > 3 && ((exePath[0] >= 'a' && exePath[0] <= 'z') || (exePath[0] >= 'A' && exePath[0] <= 'Z')) && exePath[1] == ':' && exePath[2] == '\\';
        if (!drive && !exePath.StartsWith(@"\\", StringComparison.Ordinal)) throw new ArgumentException("An absolute Windows path is required.", nameof(exePath));

        var command = "\"" + exePath + "\" \"%1\"";
        var w = new List<RegistryWrite>
        {
            new(@"Software\Classes\" + ProgId, null, "ZipCurrent archive"),
            new(@"Software\Classes\" + ProgId + @"\DefaultIcon", null, "\"" + exePath + "\",0"),
            new(@"Software\Classes\" + ProgId + @"\shell\open\command", null, command),
            new(AppKey + @"\shell\open\command", null, command),
            new(AppKey, "FriendlyAppName", "ZipCurrent"),
            new(@"Software\ZipCurrent\Capabilities", "ApplicationName", "ZipCurrent"),
            new(@"Software\ZipCurrent\Capabilities", "ApplicationDescription", "Browse and extract ZIP, RAR and tar.gz archives."),
            new(@"Software\ZipCurrent\Capabilities", "ApplicationIcon", "\"" + exePath + "\",0"),
            new(@"Software\RegisteredApplications", "ZipCurrent", @"Software\ZipCurrent\Capabilities"),
        };

        foreach (var ext in Extensions)
        {
            w.Add(new(@"Software\ZipCurrent\Capabilities\FileAssociations", ext, ProgId));
            w.Add(new(@"Software\Classes\" + ext + @"\OpenWithProgids", ProgId, string.Empty));
            w.Add(new(AppKey + @"\SupportedTypes", ext, string.Empty));
        }

        return new FileAssociationPlan(w);
    }

    public void Apply(IRegistryWriter registry)
    {
        if (registry is null) throw new ArgumentNullException(nameof(registry));
        foreach (var write in Writes) registry.SetValue(write.Key, write.Name, write.Value);
    }

    public static void Remove(IRegistryWriter registry)
    {
        if (registry is null) throw new ArgumentNullException(nameof(registry));
        foreach (var ext in Extensions) registry.DeleteValue(@"Software\Classes\" + ext + @"\OpenWithProgids", ProgId);
        registry.DeleteValue(@"Software\RegisteredApplications", "ZipCurrent");
        registry.DeleteKeyTree(@"Software\Classes\" + ProgId);
        registry.DeleteKeyTree(AppKey);
        registry.DeleteKeyTree(@"Software\ZipCurrent\Capabilities");
    }
}
