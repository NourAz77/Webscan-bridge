using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebScanBridge.Common;
using WebScanBridge.Scanning;
using WebScanBridge.Scanning.Drivers;

namespace WebScanBridge.Server;

internal static class BridgeServer
{
    public static string Version { get; } =
        typeof(BridgeServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion.Split('+')[0] ?? "0.0.0";

    private static readonly (string Path, string File, string ContentType)[] StaticFiles =
    [
        ("/", "index.html", "text/html; charset=utf-8"),
        ("/demo.css", "demo.css", "text/css; charset=utf-8"),
        ("/demo.js", "demo.js", "text/javascript; charset=utf-8"),
        ("/webscan.js", "webscan.js", "text/javascript; charset=utf-8"),
    ];

    public static WebApplication Create(string[] args, bool consoleMode)
    {
        TryCreateFolder(AppPaths.UserData);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Configuration
            .AddJsonFile(AppPaths.MachineSettingsFile, optional: true, reloadOnChange: true)
            .AddJsonFile(AppPaths.UserSettingsFile, optional: true, reloadOnChange: true)
            .AddEnvironmentVariables("WEBSCAN_")
            .AddCommandLine(args);

        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(new FileLoggerProvider(AppPaths.Logs));
        if (consoleMode)
        {
            builder.Logging.AddSimpleConsole(o =>
            {
                o.SingleLine = true;
                o.TimestampFormat = "HH:mm:ss ";
            });
        }

        var settings = builder.Configuration.GetSection(BridgeOptions.Section).Get<BridgeOptions>() ?? new BridgeOptions();

        builder.Services.Configure<BridgeOptions>(builder.Configuration.GetSection(BridgeOptions.Section));
        builder.Services.ConfigureHttpJsonOptions(o => Json.Configure(o.SerializerOptions));
        if (settings.VirtualScanner)
            builder.Services.AddSingleton<IScannerDriver, VirtualScannerDriver>();
        builder.Services.AddSingleton<IScannerDriver, WiaScannerDriver>();
        builder.Services.AddSingleton<IScannerDriver, TwainScannerDriver>();
        builder.Services.AddSingleton<ScannerService>();

        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, settings.Port));

        var app = builder.Build();
        var origins = new OriginPolicy(settings.AllowedOrigins);

        app.Use(async (context, next) =>
        {
            if (!OriginPolicy.IsLoopbackHost(context.Request.Host.Host))
            {
                context.Response.StatusCode = StatusCodes.Status421MisdirectedRequest;
                return;
            }

            var origin = context.Request.Headers.Origin.ToString();
            if (origin.Length > 0)
            {
                if (!origins.IsAllowed(origin))
                {
                    app.Logger.LogWarning("Blocked a request from {Origin}. Add it to Bridge:AllowedOrigins to allow it.", origin);
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }

                var headers = context.Response.Headers;
                headers.AccessControlAllowOrigin = origin;
                headers.Vary = "Origin";

                if (context.Request.Headers.ContainsKey("Access-Control-Request-Private-Network"))
                    headers["Access-Control-Allow-Private-Network"] = "true";

                if (HttpMethods.IsOptions(context.Request.Method))
                {
                    headers.AccessControlAllowMethods = "GET, OPTIONS";
                    headers.AccessControlAllowHeaders = "*";
                    headers.AccessControlMaxAge = "600";
                    context.Response.StatusCode = StatusCodes.Status204NoContent;
                    return;
                }
            }

            await next();
        });

        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });

        foreach (var (path, file, contentType) in StaticFiles)
            app.MapGet(path, () => Embedded(file, contentType));

        app.MapGet("/api/health", () => new { name = "WebScan Bridge", version = Version, port = settings.Port });
        app.MapGet("/api/scanners", (ScannerService scanners, CancellationToken ct) => scanners.ListAsync(ct));

        app.Map("/ws", async (HttpContext context, ScannerService scanners, ILogger<BridgeSocket> log) =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            await new BridgeSocket(socket, scanners, log).RunAsync(context.RequestAborted);
        });

        app.Lifetime.ApplicationStarted.Register(() =>
            app.Logger.LogInformation("WebScan Bridge {Version} is listening on http://127.0.0.1:{Port}", Version, settings.Port));

        return app;
    }

    private static IResult Embedded(string name, string contentType)
    {
        var stream = typeof(BridgeServer).Assembly.GetManifestResourceStream("wwwroot/" + name);
        return stream is null ? Results.NotFound() : Results.Stream(stream, contentType);
    }

    private static void TryCreateFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
