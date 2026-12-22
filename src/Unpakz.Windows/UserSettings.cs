using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Unpakz.Windows;

/// <summary>
/// The user's ZipCurrent preferences, under HKEY_CURRENT_USER\Software\ZipCurrent beside the per-user registration. An optional prefix puts
/// them under a scratch key (tests). A registry that cannot be read reads as "no preference".
/// </summary>
public sealed class UserSettings
{
    private const string LanguageValue = "Language";
    private readonly string _key;

    public UserSettings(string prefix = "")
    {
        prefix ??= string.Empty;
        _key = prefix.Length == 0 ? @"Software\ZipCurrent" : prefix.TrimEnd('\\') + @"\Software\ZipCurrent";
    }

    /// <summary>The chosen UI language (en, fr, es, de, pt or zh-Hans), or null to follow the Windows display language.</summary>
    public string? Language
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(_key);
                return key?.GetValue(LanguageValue) is string { Length: > 0 } name ? name : null;
            }
            catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
            {
                return null;
            }
        }

        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(_key, writable: true);
            if (string.IsNullOrEmpty(value)) key.DeleteValue(LanguageValue, throwOnMissingValue: false);
            else key.SetValue(LanguageValue, value, RegistryValueKind.String);
        }
    }
}
