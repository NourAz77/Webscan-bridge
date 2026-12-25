using System.Runtime.InteropServices;

namespace WebScanBridge.Desktop;

internal static class NativeConsole
{
    private const int ParentProcess = -1;

    public static void Attach()
    {
        if (!AttachConsole(ParentProcess))
            AllocConsole();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();
}
