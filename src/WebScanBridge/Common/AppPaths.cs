namespace WebScanBridge.Common;

internal static class AppPaths
{
    public static string UserData { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WebScanBridge");

    public static string MachineData { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WebScanBridge");

    public static string DefaultScansFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WebScan");

    public static string Logs => Path.Combine(UserData, "logs");

    public static string UserSettingsFile => Path.Combine(UserData, "appsettings.json");

    public static string MachineSettingsFile => Path.Combine(MachineData, "appsettings.json");
}
