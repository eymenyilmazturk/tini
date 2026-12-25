<div align="center">

<img src="docs/logo.png" width="112" alt="Tini logo">

# Tini

**A small audio visualizer that lives on your Windows desktop.**

[![Download](https://img.shields.io/badge/download-latest_release-ff7a3d)](https://github.com/eymenyilmazturk/tini/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

<img src="docs/demo.gif" width="820" alt="Three of Tini's visualizer styles moving on a desktop">

</div>

Tini draws the sound your computer is playing right on the wallpaper, behind your windows and icons. It was made for a second monitor, but works just as well with one.

## Features

- **Six styles:** bars, mirrored bars, wave, ring, dot matrix and oscilloscope.
- **Colors that fit:** ready-made palettes, your own colors, or colors taken from your wallpaper, your Windows accent color or the album cover of the current song.
- **Follows any sound:** everything you hear, a single app such as Spotify, another output device, or a microphone.
- **Placed with the mouse:** turn on drag mode to move and resize it. Clicks pass straight through the rest of the time.
- **Light on resources:** it stops drawing when there is no sound and can pause when it is covered, when a full-screen app is open, or on battery.
- **English and Turkish** interface.

<img src="docs/styles.png" alt="The six styles: bars, mirrored bars, wave, ring, dot matrix and oscilloscope">

## Install

1. Download **Tini-x.y.z-Setup.exe** from the [latest release](https://github.com/eymenyilmazturk/tini/releases/latest).
2. Run it. It installs for your user only, so it doesn't need administrator rights.
3. The settings open on first launch. After that, Tini lives in the system tray: double-click its icon for the settings, right-click for the menu.

Prefer not to install? Unzip **Tini-x.y.z-portable.zip** anywhere and run `Tini.exe`. It keeps its settings in the same folder.

> **Windows may show a SmartScreen warning** because the app isn't signed with a paid certificate. Choose *More info*, then *Run anyway*. You can also read the source and [build it yourself](#build-from-source).

**Requirements:** 64-bit Windows 10 version 1903 or later, or Windows 11. Listening to a single app needs Windows 10 version 2004 or later.

To remove Tini, uninstall it from *Settings > Apps* like any other app.

## Settings

<img src="docs/settings.png" width="760" alt="Tini's settings window with a live preview">

Every change shows up at once, both in the preview and on the desktop. Installed copies store their settings in `%APPDATA%\Tini\settings.ini`.

## Privacy

Tini never connects to the internet. Sound is analyzed in memory to draw the picture and is never recorded.

## Build from source

You need nothing but Windows itself, since the script uses the C# compiler that ships with .NET Framework 4.8:

```powershell
git clone https://github.com/eymenyilmazturk/tini.git
cd tini
powershell -ExecutionPolicy Bypass -File build.ps1
```

This creates `build\Tini.exe`. To also build the installer and the portable zip, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and add `-Package`.

The compiler supports C# 5, so newer language features such as `$"..."` and `?.` won't build.

| File | What it does |
| --- | --- |
| `Audio.cs`, `Wasapi.cs` | Captures sound and turns it into frequency bands |
| `Renderer.cs` | Draws the styles |
| `Engine.cs`, `Presenter.cs` | Desktop window, pause rules and frame loop |
| `Wallpaper.cs`, `Cover.cs` | Picks colors from the wallpaper and album covers |
| `Ui.cs`, `Theme.xaml` | Settings window and tray menu |

## Contributing

Bug reports and ideas are welcome in the [issues](https://github.com/eymenyilmazturk/tini/issues). If something goes wrong, `error.log` next to `settings.ini` usually says why. Please check it for personal details, such as folder names, before posting it.

## See also

[Rima](https://github.com/eymenyilmazturk/rima), a mini player with synced lyrics that pairs nicely with Tini.

## License

[MIT](LICENSE)
