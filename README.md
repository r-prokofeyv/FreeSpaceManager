<p align="center">
  <img src="src/FreeSpaceManager.App/Assets/AppIcon.svg" width="96" height="96" alt="Free Space Manager icon">
</p>

<h1 align="center">Free Space Manager</h1>

<p align="center">
  See at a glance where your disk space went.<br>
  An interactive sunburst chart of folder and file sizes for Windows 11.
</p>

<p align="center">
  <a href="https://apps.microsoft.com/detail/9N3T90KL2C26"><img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Get it from Microsoft"></a>
</p>

![Free Space Manager showing C:\Program Files as a sunburst chart](.github/assets/screenshot.png)

## Features

- **Sunburst chart.** The inner ring is the folder you look at, each outer ring goes one level deeper, and every segment is as large as the space the item takes on disk. Click a segment to go inside, click the center to go back up.
- **Fast scan** of a whole drive or a single folder, in parallel.
- **Details next to the chart:** the folder tree, the contents of the current folder, the largest files of the whole scan, and the space taken by file types and extensions.
- **Act right away:** open an item, show it in File Explorer, copy its path, open its Properties, or delete it to the Recycle Bin with the usual Windows confirmation. Nothing is ever deleted permanently.
- **"Analyze disk usage"** in the File Explorer menu of a folder (Microsoft Store version).
- **Cloud files** in OneDrive and other cloud folders are counted without downloading them.
- **Light, dark and high contrast themes**, full keyboard control.
- **English, Russian, Ukrainian, French and German.**

![Space by file type](.github/assets/screenshot-types.png)

## Privacy

Free Space Manager works fully offline: no internet connection, no telemetry, no ads. It reads file and folder names, sizes and dates, never their contents. See the [privacy policy](PRIVACY.md).

## Install

- **Microsoft Store** — [Free Space Manager](https://apps.microsoft.com/detail/9N3T90KL2C26), with automatic updates and the File Explorer menu item.
- **From source** — see below.

Requires Windows 11 version 22H2 or later, x64.

## Build from source

You need the .NET SDK pinned in [`global.json`](global.json) and Windows 11.

```powershell
dotnet build FreeSpaceManager.slnx -c Release
dotnet test FreeSpaceManager.slnx
```

The UI tests drive the real app with the mouse and run only when `FSM_UI_TESTS=1` is set.

How the app is built and why — in [`docs/`](docs): requirements, architecture, UX and design decisions.

## License

[MIT](LICENSE) © 2026 Roman Prokofeyv
