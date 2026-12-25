using Microsoft.Extensions.Hosting;
using WebScanBridge.Desktop;
using WebScanBridge.Server;

namespace WebScanBridge;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var consoleMode = args.Any(a => a.Equals("--console", StringComparison.OrdinalIgnoreCase));
        if (consoleMode)
            NativeConsole.Attach();

        using var mutex = new Mutex(true, @"Local\WebScanBridge", out var isFirstInstance);
        if (!isFirstInstance)
        {
            Report(consoleMode, "WebScan Bridge is already running. Look for its icon in the system tray.");
            return 1;
        }

        var app = BridgeServer.Create(args, consoleMode);

        try
        {
            app.Start();
        }
        catch (IOException ex)
        {
            Report(consoleMode, $"WebScan Bridge could not start: {ex.Message}");
            return 2;
        }

        if (consoleMode)
        {
            app.WaitForShutdown();
            return 0;
        }

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new TrayApp(app));

        app.StopAsync().GetAwaiter().GetResult();
        return 0;
    }

    private static void Report(bool consoleMode, string message)
    {
        if (consoleMode)
            Console.Error.WriteLine(message);
        else
            MessageBox.Show(message, "WebScan Bridge", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
