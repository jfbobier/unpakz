using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Unpakz.Tests.Support;

/// <summary>
/// Runs a block in a given UI language, then restores the previous one. The language flows into async work started inside the block.
/// Tests that assert English text rely on <see cref="PinInvariant"/>, so they pass on a French or Chinese Windows too.
/// </summary>
internal sealed class CultureScope : IDisposable
{
    private readonly CultureInfo _uiCulture;

    public CultureScope(string uiCulture)
    {
        _uiCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(uiCulture);
    }

    public void Dispose() => CultureInfo.CurrentUICulture = _uiCulture;

    /// <summary>Every test starts in English with invariant formats, whatever the machine's display language and regional format.</summary>
    [ModuleInitializer]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2255", Justification = "A test assembly sets its own baseline before any test runs.")]
    internal static void PinInvariant()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
    }
}
