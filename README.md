# WebScan Bridge

Scan documents from a web page using the scanner plugged into the user's PC.

Browsers can't talk to scanners. WebScan Bridge is a small Windows app that sits in the system tray and
connects the two: your page opens a WebSocket to `127.0.0.1`, asks for a scan, and gets the pages back as
images (and a PDF if you want one). It works with any scanner that has a **WIA** or **TWAIN** driver, which
is nearly all of them.

```
 your web app (any server)            the user's PC
┌─────────────────────────┐  page   ┌──────────────────────────────────────────┐
│  https://your-app.com   │ ──────► │  browser                                 │
└─────────────────────────┘         │    │  ws://127.0.0.1:17890/ws            │
                                    │    ▼                                     │
                                    │  WebScanBridge.exe ──► WIA / TWAIN ──► 🖨 │
                                    └──────────────────────────────────────────┘
```

Your server never talks to the scanner, and nothing on the network can reach the bridge. It only listens
on loopback.

## Features

- WIA scanners through the built-in Windows scanning API
- TWAIN scanners through [NTwain](https://github.com/soukoku/ntwain), with an option to show the vendor's
  own scan dialog
- Flatbed, document feeder and duplex, plus resolution and color, grayscale or black-and-white
- JPEG or PNG pages, streamed to the page one at a time as they're scanned
- Optional multi-page PDF
- Optionally saves a copy of every scan to a folder on the PC
- A **virtual scanner** that produces test pages, so you can build and demo without hardware
- Tray icon with a test page, settings, start with Windows and logs
- Single `.exe`, no .NET install needed, plus an installer that supports silent installs

## Quick start

1. Download `WebScanBridge-Setup-x.y.z.exe` (or the portable zip) from
   [Releases](../../releases) and run it.
2. Open **http://127.0.0.1:17890** and press **Scan**. The virtual scanner works even with no scanner
   plugged in.

## Use it from your page

```html
<script src="http://127.0.0.1:17890/webscan.js"></script>
<script>
  const bridge = new WebScan();

  async function scanSomething() {
    if (!(await bridge.isRunning())) {
      alert('Please install and start WebScan Bridge.');
      return;
    }

    const scanners = await bridge.listScanners();
    const scanner = scanners.find((s) => s.driver !== 'virtual') ?? scanners[0];

    const result = await bridge.scan(scanner.id, { dpi: 300, source: 'feeder', pdf: true }, {
      onPage: (page) => {
        const img = document.createElement('img');
        img.src = page.url;
        document.body.append(img);
      },
    });

    console.log(`Got ${result.pages.length} pages`, result.pdf);
  }
</script>
```

You can also copy [`client/webscan.js`](client/webscan.js) into your project instead of loading it from
the bridge. It's a single file with no dependencies.

| Method | What it does |
|---|---|
| `new WebScan({ host, port })` | Defaults to `127.0.0.1:17890` |
| `isRunning()` | `true` if the bridge answers |
| `connect()` | Opens the WebSocket. Other calls do this for you |
| `listScanners()` | `[{ id, name, driver, features }]` |
| `scan(id, options, { onPage })` | Resolves to `{ pages, pdf, saved }`. Each page has `blob`, `url`, `width`, `height`, `dpi` and `mimeType` |
| `cancel()` | Stops the current scan |
| `onclose` | Called when the connection drops |

Errors are `WebScan.Error` instances with a `code` such as `busy`, `noPages` or `cancelled`. The full
message format is in [docs/PROTOCOL.md](docs/PROTOCOL.md).

## Allowing your site

Pages on `localhost` and `127.0.0.1` (any port) always work. Any other site has to be added to
`AllowedOrigins`, exactly as it appears in the address bar:

```json
{
  "Bridge": {
    "AllowedOrigins": ["https://scan.example.com", "http://intranet.local:8080"]
  }
}
```

## Configuration

Settings are read from these files, with later ones winning:

1. `appsettings.json` next to the exe
2. `%ProgramData%\WebScanBridge\appsettings.json`, for all users on the machine (handy for admins)
3. `%LocalAppData%\WebScanBridge\appsettings.json`, for the current user (the tray menu writes here)
4. Environment variables such as `WEBSCAN_Bridge__Port=18000`
5. Command line arguments such as `--Bridge:Port=18000`

| Setting | Default | |
|---|---|---|
| `Bridge:Port` | `17890` | Needs a restart |
| `Bridge:AllowedOrigins` | `[]` | Extra sites allowed to connect. Needs a restart |
| `Bridge:SaveScans` | `false` | Also save every scan to `ScansFolder` |
| `Bridge:ScansFolder` | `Documents\WebScan` | Environment variables like `%USERPROFILE%` work |
| `Bridge:VirtualScanner` | `true` | Show the test-page scanner. Needs a restart |

Logs go to `%LocalAppData%\WebScanBridge\logs` and are kept for 14 days.

## Deploying to many PCs

The installer is built with Inno Setup and supports silent installs, so it can be pushed with Intune,
SCCM, PDQ, a GPO startup script and so on:

```
WebScanBridge-Setup-0.1.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
```

It installs to `Program Files` and starts the bridge at logon for every user. After a silent install the
bridge starts at the next logon. Put a shared `appsettings.json` with your `AllowedOrigins` in
`%ProgramData%\WebScanBridge\` to configure every machine at once.

Uninstall silently with `"C:\Program Files (x86)\WebScan Bridge\unins000.exe" /VERYSILENT`.

## Why a tray app and not a Windows service?

Windows services run in session 0, which has no desktop. Plenty of TWAIN drivers need a window and a
message loop, and some always show their own dialogs, so a service breaks them in odd ways. Running in
the user's session avoids all of that.

## Building from source

You need the .NET 8 SDK on Windows.

```powershell
dotnet run --project src/WebScanBridge -- --console   # run with logs in the terminal
./scripts/publish.ps1                                 # single-file exe in artifacts/publish
./scripts/publish.ps1 -Installer                      # also builds the installer (needs Inno Setup 6)
```

The app is built as 32-bit on purpose: most TWAIN drivers are 32-bit, and a 64-bit process can't load
them.

Pushing a `v*` tag makes GitHub Actions build the installer and a portable zip and attach them to a
release.

## Troubleshooting

- **My scanner isn't listed.** Check that it shows up in Windows' own *Scan* app (WIA) or in the vendor's
  software (TWAIN), then press Refresh. TWAIN sources whose names start with `WIA-` are hidden because the
  same device already shows up under WIA.
- **The page says the bridge isn't reachable.** Make sure the tray icon is there, and that your site is in
  `AllowedOrigins`. The log will say `Blocked a request from ...` if it isn't.
- **A TWAIN scan hangs or does nothing.** Try the same scanner through WIA, or turn on "show the scanner's
  own window". Some drivers only work with their own dialog.
- **Several people use the same PC at once** (fast user switching or Remote Desktop). Only the first
  person's bridge can use the port. Everyone else's shows an error at start.

## License

MIT
