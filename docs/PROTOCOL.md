# Protocol

WebScan Bridge listens on `127.0.0.1:17890` by default. Everything goes over one WebSocket at
`ws://127.0.0.1:17890/ws`, with JSON text messages. There are also a few plain HTTP endpoints.

`webscan.js` wraps all of this, so you only need this page if you're writing your own client.

## HTTP

| Method | Path | Returns |
|---|---|---|
| `GET` | `/` | The built-in test page (plus `/demo.css` and `/demo.js`) |
| `GET` | `/webscan.js` | The browser client |
| `GET` | `/api/health` | `{ "name": "WebScan Bridge", "version": "0.1.0", "port": 17890 }` |
| `GET` | `/api/scanners` | The same list as the `listScanners` message |

## Who can connect

- The `Host` header has to be a loopback name (`127.0.0.1`, `localhost`, `[::1]`). Anything else gets
  `421`, which blocks DNS rebinding.
- If the request has an `Origin` header, the origin has to be either a loopback origin (any port) or
  listed in `Bridge:AllowedOrigins`. Anything else gets `403`.
- `Access-Control-Allow-Private-Network: true` is sent back when the browser asks for it, so pages served
  from the internet or a LAN address can still reach the bridge in Chrome and Edge.

## Messages

Every message is a JSON object with a `type`. Requests can carry an `id` (a string). The reply and every
page message for that request echo the same `id`.

### Bridge → client on connect

```json
{ "type": "hello", "name": "WebScan Bridge", "version": "0.1.0" }
```

### `listScanners`

```json
{ "id": "1", "type": "listScanners" }
```

```json
{
  "id": "1",
  "type": "scanners",
  "scanners": [
    {
      "id": "wia:\\\\?\\usb#vid_04f9...",
      "name": "Brother ADS-2200",
      "driver": "wia",
      "features": { "flatbed": false, "feeder": true, "duplex": true }
    },
    { "id": "twain:EPSON Perfection V39", "name": "EPSON Perfection V39", "driver": "twain" },
    {
      "id": "virtual:test-pages",
      "name": "Virtual Scanner (test pages)",
      "driver": "virtual",
      "features": { "flatbed": true, "feeder": true, "duplex": true }
    }
  ]
}
```

`features` is left out when the driver can't tell without opening the device, which is always the case
for TWAIN.

### `scan`

```json
{
  "id": "2",
  "type": "scan",
  "scannerId": "virtual:test-pages",
  "options": {
    "dpi": 200,
    "colorMode": "color",
    "source": "auto",
    "format": "jpeg",
    "quality": 85,
    "maxPages": 0,
    "pdf": false,
    "showDriverUi": false
  }
}
```

| Option | Values | Default |
|---|---|---|
| `dpi` | 50 to 1200 | `200` |
| `colorMode` | `color`, `gray`, `blackWhite` | `color` |
| `source` | `auto`, `flatbed`, `feeder`, `duplex` | `auto` |
| `format` | `jpeg`, `png` | `jpeg` |
| `quality` | JPEG quality, 10 to 100 | `85` |
| `maxPages` | `0` means everything in the feeder | `0` |
| `pdf` | Also return every page combined into one PDF | `false` |
| `showDriverUi` | Show the scanner's own dialog (TWAIN only) | `false` |

All options are optional. Drivers apply what the device supports and ignore the rest.

While the scan runs, one message arrives per page:

```json
{
  "id": "2",
  "type": "page",
  "page": { "index": 1, "width": 1654, "height": 2338, "dpi": 200, "mimeType": "image/jpeg", "data": "<base64>" }
}
```

When it's finished:

```json
{ "id": "2", "type": "scanDone", "pageCount": 3, "pdf": "<base64, only when requested>", "saved": false }
```

`saved` is `true` when the bridge also wrote a copy to the scans folder (see `Bridge:SaveScans`).

Only one scan runs at a time across all connections.

### `cancel`

```json
{ "type": "cancel" }
```

Cancels the scan running on this connection. The scan's own request then gets an `error` with code
`cancelled`.

### `ping`

```json
{ "id": "3", "type": "ping" }
```

```json
{ "id": "3", "type": "pong" }
```

## Errors

```json
{ "id": "2", "type": "error", "code": "busy", "message": "Another scan is already running." }
```

| Code | Meaning |
|---|---|
| `invalidRequest` | Bad JSON, an unknown message type, or an option out of range |
| `scannerNotFound` | The `scannerId` doesn't match any scanner |
| `busy` | Another scan is already running |
| `noPages` | The scanner returned nothing, usually an empty feeder |
| `cancelled` | The scan was cancelled |
| `driverError` | The scanner or its driver failed. The message has the details |
