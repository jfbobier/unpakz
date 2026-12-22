using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Resources;

namespace Unpakz.Interop;

/// <summary>A language the user interface is translated into.</summary>
public sealed class UiLanguage
{
    internal UiLanguage(string name, string nativeName)
    {
        Name = name;
        NativeName = nativeName;
    }

    /// <summary>Culture name of the resources: en (neutral, in the main assemblies), fr, es, de, pt or zh-Hans (satellite assemblies).</summary>
    public string Name { get; }

    /// <summary>The language's name written in that language, as a language menu shows it.</summary>
    public string NativeName { get; }

    /// <summary>The neutral culture to use as <see cref="CultureInfo.CurrentUICulture"/>.</summary>
    public CultureInfo Culture => CultureInfo.GetCultureInfo(Name);

    public override string ToString() => NativeName;
}

/// <summary>
/// The languages ZipCurrent speaks. English is the default and the fallback. The UI language follows the Windows display language unless the
/// user picks another one. Only text is translated: numbers and sizes read the same in every language ("1.5 KB", "1234 files").
/// </summary>
public static class Languages
{
    private static readonly UiLanguage[] All =
    {
        new("en", "English"),
        new("fr", "Français"),
        new("es", "Español"),
        new("de", "Deutsch"),
        new("pt", "Português"),
        new("zh-Hans", "中文(简体)"),
    };

    public static IReadOnlyList<UiLanguage> Supported => All;

    public static UiLanguage English => All[0];

    /// <summary>The supported language with exactly this culture name (case ignored), or null.</summary>
    public static UiLanguage? Find(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (var language in All)
            if (string.Equals(language.Name, name, StringComparison.OrdinalIgnoreCase)) return language;
        return null;
    }

    /// <summary>
    /// The supported language a culture falls back to (fr-CA to fr, pt-BR to pt, zh-CN to zh-Hans), or English. Traditional Chinese is not
    /// translated and gets English.
    /// </summary>
    public static UiLanguage Resolve(CultureInfo culture)
    {
        if (culture is null) throw new ArgumentNullException(nameof(culture));
        var c = culture;
        for (var depth = 0; depth < 8 && c.Name.Length > 0; depth++, c = c.Parent)
        {
            if (Find(c.Name) is { } hit) return hit;
            if (string.Equals(c.Name, "zh-CHS", StringComparison.OrdinalIgnoreCase)) return All[5];      // .NET Framework's legacy name
        }

        return culture.TwoLetterISOLanguageName == "zh" && !IsTraditionalChinese(culture.Name) ? All[5] : English;
    }

    /// <summary>Makes <paramref name="language"/> the UI language of this thread and of every thread that has not chosen one.</summary>
    public static void Apply(UiLanguage language)
    {
        if (language is null) throw new ArgumentNullException(nameof(language));
        CultureInfo.DefaultThreadCurrentUICulture = language.Culture;
        CultureInfo.CurrentUICulture = language.Culture;
    }

    private static bool IsTraditionalChinese(string name)
    {
        foreach (var marker in new[] { "Hant", "CHT", "-TW", "-HK", "-MO" })
            if (name.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }
}

/// <summary>Which plural form a count takes in a language (the CLDR "one" category for whole numbers).</summary>
public static class Plural
{
    public static bool IsOne(long count, CultureInfo language)
    {
        if (language is null) throw new ArgumentNullException(nameof(language));
        switch (language.TwoLetterISOLanguageName)
        {
            case "fr":
            case "pt":
                return count == 0 || count == 1;      // "0 fichier", "1 fichier", "2 fichiers"
            case "zh":
                return false;                         // no plural forms
            default:
                return count == 1;
        }
    }
}

/// <summary>
/// One assembly's translated text (Resources/Strings.resx and its satellites), read in the current UI language. Arguments are formatted with
/// the invariant culture: only the words change with the language, never the numbers.
/// </summary>
public sealed class TextResources
{
    private readonly ResourceManager _resources;

    public TextResources(string baseName, Assembly assembly)
    {
        if (baseName is null) throw new ArgumentNullException(nameof(baseName));
        if (assembly is null) throw new ArgumentNullException(nameof(assembly));
        _resources = new ResourceManager(baseName, assembly);
    }

    /// <summary>The text in the UI language, else English. A name no resource defines comes back unchanged, which the tests detect.</summary>
    public string Get(string name) => _resources.GetString(name, CultureInfo.CurrentUICulture) ?? name;

    public string Format(string name, params object[] args) => string.Format(CultureInfo.InvariantCulture, Get(name), args);

    /// <summary>The <c>name_One</c> or <c>name_Other</c> text for <paramref name="count"/>, which is {0}; <paramref name="args"/> follow as {1}, {2}…</summary>
    public string Count(string name, long count, params object[] args)
    {
        if (args is null) throw new ArgumentNullException(nameof(args));
        var all = new object[args.Length + 1];
        all[0] = count;
        Array.Copy(args, 0, all, 1, args.Length);
        return Format(name + (Plural.IsOne(count, CultureInfo.CurrentUICulture) ? "_One" : "_Other"), all);
    }
}
