using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using WebScanBridge.Scanning;

namespace WebScanBridge.Server;

internal sealed class BridgeSocket(WebSocket socket, ScannerService scanners, ILogger<BridgeSocket> log)
{
    private const int MaxMessageSize = 64 * 1024;

    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private CancellationTokenSource? _scan;
    private Task _scanTask = Task.CompletedTask;

    public async Task RunAsync(CancellationToken aborted)
    {
        try
        {
            await SendAsync(new { type = "hello", name = "WebScan Bridge", version = BridgeServer.Version });

            while (socket.State == WebSocketState.Open)
            {
                var text = await ReceiveAsync(aborted);
                if (text is null)
                    break;

                await HandleAsync(text);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
        }
        finally
        {
            _scan?.Cancel();
            await _scanTask;
            await CloseAsync();
        }
    }

    private async Task HandleAsync(string text)
    {
        string? id = null;
        ClientMessage? message;

        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("id", out var idProperty))
            {
                id = idProperty.ToString();
            }

            message = document.RootElement.Deserialize<ClientMessage>(Json.Options);
        }
        catch (JsonException ex)
        {
            await SendErrorAsync(id, ErrorCodes.InvalidRequest, $"Could not read the message: {ex.Message}");
            return;
        }

        switch (message?.Type)
        {
            case "ping":
                await SendAsync(new { id, type = "pong" });
                break;

            case "listScanners":
                var list = await scanners.ListAsync(CancellationToken.None);
                await SendAsync(new { id, type = "scanners", scanners = list });
                break;

            case "scan":
                await StartScanAsync(id, message);
                break;

            case "cancel":
                _scan?.Cancel();
                break;

            default:
                await SendErrorAsync(id, ErrorCodes.InvalidRequest, $"Unknown message type '{message?.Type}'.");
                break;
        }
    }

    private async Task StartScanAsync(string? id, ClientMessage message)
    {
        if (!_scanTask.IsCompleted)
        {
            await SendErrorAsync(id, ErrorCodes.Busy, "A scan is already running on this connection.");
            return;
        }

        if (string.IsNullOrWhiteSpace(message.ScannerId))
        {
            await SendErrorAsync(id, ErrorCodes.InvalidRequest, "scannerId is required.");
            return;
        }

        _scan?.Dispose();
        _scan = new CancellationTokenSource();

        var scannerId = message.ScannerId;
        var options = message.Options ?? new ScanOptions();
        var token = _scan.Token;
        _scanTask = Task.Run(() => ScanAsync(id, scannerId, options, token));
    }

    private async Task ScanAsync(string? id, string scannerId, ScanOptions options, CancellationToken ct)
    {
        try
        {
            var summary = await scanners.ScanAsync(scannerId, options, page => SendAsync(new
            {
                id,
                type = "page",
                page = new
                {
                    page.Index,
                    page.Width,
                    page.Height,
                    page.Dpi,
                    page.MimeType,
                    data = Convert.ToBase64String(page.Data),
                },
            }), ct);

            await SendAsync(new
            {
                id,
                type = "scanDone",
                pageCount = summary.PageCount,
                pdf = summary.Pdf is null ? null : Convert.ToBase64String(summary.Pdf),
                saved = summary.SavedTo is not null,
            });
        }
        catch (ScanException ex)
        {
            log.LogWarning("Scan failed: {Message}", ex.Message);
            await TrySendErrorAsync(id, ex.Code, ex.Message);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Scan failed");
            await TrySendErrorAsync(id, ErrorCodes.DriverError, ex.Message);
        }
    }

    private async Task<string?> ReceiveAsync(CancellationToken ct)
    {
        var buffer = new byte[8192];
        using var message = new MemoryStream();

        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
                return null;

            message.Write(buffer, 0, result.Count);
            if (message.Length > MaxMessageSize)
            {
                await socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Message too large", ct);
                return null;
            }

            if (result.EndOfMessage)
            {
                return result.MessageType == WebSocketMessageType.Text
                    ? Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length)
                    : "";
            }
        }
    }

    private async Task SendAsync(object message)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, Json.Options);

        await _sendLock.WaitAsync();
        try
        {
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private Task SendErrorAsync(string? id, string code, string message) =>
        SendAsync(new { id, type = "error", code, message });

    private async Task TrySendErrorAsync(string? id, string code, string message)
    {
        try
        {
            await SendErrorAsync(id, code, message);
        }
        catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException)
        {
        }
    }

    private async Task CloseAsync()
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
            return;

        try
        {
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        }
        catch (WebSocketException)
        {
        }
    }
}
