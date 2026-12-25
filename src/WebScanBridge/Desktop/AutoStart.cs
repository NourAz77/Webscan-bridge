using Microsoft.Win32;

namespace WebScanBridge.Desktop;

internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WebScanBridge";

    public static bool IsOnForCurrentUser => HasValue(Registry.CurrentUser);

    public static bool IsOnForAllUsers => HasValue(Registry.LocalMachine);

    public static void TurnOn()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
    }

    public static void TurnOff()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    private static bool HasValue(RegistryKey root)
    {
        using var key = root.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is not null;
    }
}
