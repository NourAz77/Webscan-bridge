using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using WebScanBridge.Common;
using WebScanBridge.Server;

namespace WebScanBridge.Desktop;

internal sealed class TrayApp : ApplicationContext
{
    private readonly NotifyIcon _icon;
    private readonly IOptionsMonitor<BridgeOptions> _options;
    private readonly ToolStripMenuItem _saveScans;
    private readonly ToolStripMenuItem _startWithWindows;
    private readonly string _testPage;
    private bool _closed;

    public TrayApp(WebApplication app)
    {
        _options = app.Services.GetRequiredService<IOptionsMonitor<BridgeOptions>>();
        var port = app.Services.GetRequiredService<IOptions<BridgeOptions>>().Value.Port;
        _testPage = $"http://127.0.0.1:{port}/";

        _saveScans = new ToolStripMenuItem("Save a copy of every scan", null, (_, _) => ToggleSaveScans());
        _startWithWindows = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleAutoStart());

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem($"WebScan Bridge {BridgeServer.Version}") { Enabled = false });
        menu.Items.Add(new ToolStripMenuItem($"Listening on 127.0.0.1:{port}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open test page", null, (_, _) => Open(_testPage));
        menu.Items.Add(_saveScans);
        menu.Items.Add("Open scans folder", null, (_, _) => OpenFolder(_options.CurrentValue.ResolvedScansFolder));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_startWithWindows);
        menu.Items.Add("Open log folder", null, (_, _) => OpenFolder(AppPaths.Logs));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => ExitThread());
        menu.Opening += (_, _) => RefreshMenu();

        _icon = new NotifyIcon
        {
            Icon = TrayIcon.Create(),
            Text = "WebScan Bridge",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => Open(_testPage);

        var ui = SynchronizationContext.Current;
        app.Services.GetRequiredService<IHostApplicationLifetime>()
            .ApplicationStopping.Register(() => ui?.Post(_ => ExitThread(), null));
    }

    protected override void ExitThreadCore()
    {
        if (!_closed)
        {
            _closed = true;
            _icon.Visible = false;
            _icon.Dispose();
        }

        base.ExitThreadCore();
    }

    private void RefreshMenu()
    {
        _saveScans.Checked = _options.CurrentValue.SaveScans;

        var forEveryone = AutoStart.IsOnForAllUsers;
        _startWithWindows.Checked = forEveryone || AutoStart.IsOnForCurrentUser;
        _startWithWindows.Enabled = !forEveryone;
        _startWithWindows.ToolTipText = forEveryone ? "Turned on for all users by the installer." : null;
    }

    private void ToggleSaveScans() => UserSettings.Set("SaveScans", !_options.CurrentValue.SaveScans);

    private static void ToggleAutoStart()
    {
        if (AutoStart.IsOnForCurrentUser)
            AutoStart.TurnOff();
        else
            AutoStart.TurnOn();
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Open(path);
    }

    private static void Open(string target) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
}
