using System;
using System.Globalization;
using Unpakz.Interop;

namespace Unpakz.App;

/// <summary>
/// Which language the windows speak: the user's saved choice, else the Windows display language, else English. Choosing applies at once
/// and is saved for the next start.
/// </summary>
internal sealed class LanguageChoice
{
    private readonly Func<string?> _load;
    private readonly Action<string?> _save;

    public LanguageChoice(CultureInfo windowsLanguage, Func<string?> load, Action<string?> save)
    {
        Windows = Languages.Resolve(windowsLanguage ?? throw new ArgumentNullException(nameof(windowsLanguage)));
        _load = load ?? throw new ArgumentNullException(nameof(load));
        _save = save ?? throw new ArgumentNullException(nameof(save));
    }

    /// <summary>For tests and fallbacks: follows Windows and remembers nothing.</summary>
    public static LanguageChoice InMemory(CultureInfo windowsLanguage)
    {
        string? saved = null;
        return new LanguageChoice(windowsLanguage, () => saved, name => saved = name);
    }

    /// <summary>The supported language the Windows display language resolves to.</summary>
    public UiLanguage Windows { get; }

    /// <summary>The saved choice, or null when the app follows Windows.</summary>
    public UiLanguage? Saved => Languages.Find(_load());

    /// <summary>The language in effect.</summary>
    public UiLanguage Current => Saved ?? Windows;

    /// <summary>Makes the current language this thread's and the default for new threads.</summary>
    public void ApplyCurrent() => Languages.Apply(Current);

    /// <summary>Saves <paramref name="language"/> (null: follow Windows) and applies it.</summary>
    public void Choose(UiLanguage? language)
    {
        _save(language?.Name);
        ApplyCurrent();
    }
}
