using System;
using Microsoft.Win32;
using Unpakz.Interop;

namespace Unpakz.Windows;

/// <summary>Portable copies register per user. Setup owns the machine registration.</summary>
public static class ShellIntegration
{
    public static bool InstalledForAllUsers(string exePath)
    {
        using var command = Registry.LocalMachine.OpenSubKey(@"Software\Classes\ZipCurrent.Archive\shell\open\command");
        return string.Equals(command?.GetValue(null) as string, "\"" + exePath + "\" \"%1\"", StringComparison.OrdinalIgnoreCase);
    }

    public static void Register(string exePath, IRegistryWriter? registry = null)
    {
        if (registry is null && InstalledForAllUsers(exePath)) return;
        FileAssociationPlan.Build(exePath).Apply(registry ?? new RegistryWriter());
        if (registry is null) Notify();
    }

    public static void Unregister(IRegistryWriter? registry = null)
    {
        FileAssociationPlan.Remove(registry ?? new RegistryWriter());
        if (registry is null) Notify();
    }

    private static void Notify() => NativeMethods.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
}
