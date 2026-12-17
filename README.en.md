<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="README.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="112" alt="Gimbo Converter">

# Gimbo Converter

**Shrinks TV and movie libraries considerably, without visible quality loss.**

HEVC or AV1 on the graphics card (NVIDIA, AMD, Intel) or the CPU · several PCs work together on one library

[Download](../../releases/latest) · [Quick start](#quick-start) · [Features](#features) · [Changelog](CHANGELOG.en.md)

<sub>Windows 10/11 (64-bit) · Setup or portable ZIP · ffmpeg built in · German and English</sub>

</div>

![Home page](docs/screenshots/en/start.png)

## Quick start

1. **Setup** (recommended): run `Gimbo-Converter-Setup-….exe` from [Releases](../../releases/latest). It installs for the signed-in user without administrator rights, adds a Start menu entry and can be removed again under “Apps” (this also removes autostart and the Explorer menu; settings and statistics are kept).
   **Portable**: unzip the archive and run `Gimbo Converter.exe`, no installation needed.
2. Choose a **profile** (*NVIDIA*, *AMD*, *Intel* or *CPU*) and enter the source and target folders.
3. Optionally find the right quality value under **Tools → Test mode**.
4. Press **Start**. Everything else runs on its own, overnight and in the background too.

> **Several PCs:** enter the same source and target folder on each PC, they coordinate by themselves.
> If Windows shows a SmartScreen warning: *More info* → *Run anyway*.

## Features

| Area | What it does |
|---|---|
| **Encoding** | With NVIDIA the whole pipeline runs on the graphics card (4K → 1080p about four times as fast), HEVC or AV1, AMD encodes 10 bit and keeps HDR if the card can, optional target quality per file: the most economical value that keeps the desired picture quality |
| **Start** | Progress ring with time left and finish time, files in progress with progress, running time, speed and savings, pause or skip each one, coloured key figures, shared queue for all PCs, prioritise folders or single files |
| **Library** | Size, codec and savings per series and movie, duplicate files, missing episodes, problems, for the whole source folder or any chosen folder |
| **Statistics** | Charts for space saved per day, week or month and savings over time, results and codecs as rings, PC comparison, rankings and a forecast until completion |
| **Convert** | Single files for devices (*Maximum compatibility*, *Phone and tablet*, *Apple*, *AV1, smallest*), container change or audio only |
| **Rename** | Consistent scheme such as `S01E02 - Title.mkv`, companion files move along, with preview and undo |
| **Repair** | Makes finished files play directly again: correct a too high HEVC level losslessly, convert DTS, TrueHD, FLAC and the like to AC3 or E-AC3, in place and checked |
| **Tools** | Test mode with picture comparison, touch up finished files, check run for damaged files, each for a folder or chosen files |
| **Context menu** | “Gimbo Converter” submenu in Explorer on video files and folders: compress, convert, rename, repair, check, touch up, analyse, test encode, each function can be switched on separately, no admin rights |
| **Notification area** | Card with progress on click, double-click opens the window, menu with pause, stop, “afterwards” (sleep, hibernate, shut down), profile switch and folders, Windows notifications with result and buttons |
| **Background** | Starts with Windows, continuous mode, time window, pauses for games and videos in full screen or while someone is using the PC, waits when the network drive is briefly gone or the GPU encoder is busy (for example with a game) and tries again later, notifications to the phone (ntfy or Discord) |
| **Updates** | Checks daily for new versions of Gimbo and the built-in ffmpeg and shows beforehand what is new; every change is also listed in the program (Settings → Data and info). Installs on request or automatically as soon as nothing is being processed (in continuous mode in the break between two passes), then carries on by itself. Installed with the setup, its entry under “Apps” stays up to date too. For several PCs also an update folder on the network, ffmpeg can be switched back to the previous version |
| **Settings** | Light or dark theme or follow Windows, German or English, back up all settings and profiles to one file and restore them, for example for a reinstall or a second PC |

## What you can rely on

- **Compressing leaves the originals untouched.** Encoding goes into a separate target folder. Repair, touch-up, rename and deleting duplicates only change files when you tell them to, with preview and checks.
- **Every new file is checked:** all tracks present, same duration, decodes without errors (by default from start to end, can be changed in the profile).
- **No duplicate work:** each file is handled by one PC only. If one fails, the others take over.
- **TV friendly, and HDR stays HDR:** the media server does not have to transcode.
- **Safe updates:** every update is checked with its checksum and the Gimbo signature, an update without a matching signature is not installed. If a new version does not start cleanly, Gimbo brings back the previous one by itself.

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/screenshots/en/tray-karte.png" alt="Notification area, card"><br><sub><b>Notification area · Card on click</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/tray-menue.png" alt="Notification area, menu"><br><sub><b>Notification area · Right-click menu</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/en/bibliothek.png" alt="Library"><br><sub><b>Library</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/bibliothek-doppelte.png" alt="Duplicates"><br><sub><b>Duplicate files</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/statistik.png" alt="Statistics"><br><sub><b>Statistics</b></sub></td>
<td><img src="docs/screenshots/en/konvertieren.png" alt="Convert"><br><sub><b>Convert</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/reparieren.png" alt="Repair"><br><sub><b>Repair</b></sub></td>
<td><img src="docs/screenshots/en/umbenennen-serien.png" alt="Rename"><br><sub><b>Rename</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/profil-qualitaet.png" alt="Profile, quality"><br><sub><b>Profile · Quality and video codec</b></sub></td>
<td><img src="docs/screenshots/en/profil-video.png" alt="Profile, video"><br><sub><b>Profile · GPU pipeline and 10 bit</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/profil-erweitert.png" alt="Profile, advanced"><br><sub><b>Profile · Target quality per file</b></sub></td>
<td><img src="docs/screenshots/en/werkzeuge.png" alt="Tools"><br><sub><b>Tools</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/einstellungen-arbeitsweise.png" alt="Settings, operation"><br><sub><b>Settings · Full-screen pause, continuous mode, time window</b></sub></td>
<td><img src="docs/screenshots/en/einstellungen-hinweise.png" alt="Settings, notifications"><br><sub><b>Notifications to the phone</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/start-leer.png" alt="Start without a run"><br><sub><b>Start · ready, with total savings</b></sub></td>
<td><img src="docs/screenshots/en/hinweis-fertig.png" alt="Notice after the run"><br><sub><b>Notice after the run</b></sub></td>
</tr>
<tr>
<td colspan="2"><img src="docs/screenshots/en/start-hell.png" alt="Light theme"><br><sub><b>Light theme</b></sub></td>
</tr>
</table>

<p align="center"><img src="docs/banner.en.png" width="760" alt="Gimbo Converter"></p>

## License and legal

- **License:** Gimbo Converter is licensed under the [MIT License](LICENSE). You may use, modify and share it as long as the copyright notice is kept. The software is provided without warranty.
- **FFmpeg:** The download contains unmodified FFmpeg executables under the GPL-3.0. License texts, source code information and all other components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- **Privacy:** No telemetry, no account. The program only connects to GitHub (update check and downloads of Gimbo and ffmpeg) and, if you set it up, your address for phone notifications (ntfy or Discord).
- **Use:** Gimbo Converter does not circumvent copy protection. Only use it for media you legally own.
- **Trademarks:** NVIDIA, AMD, Intel, Apple and Windows are trademarks of their respective owners.

## Building

```powershell
dotnet publish app/src/FilmKonverter.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

Requires the .NET 10 SDK. Result: `publish\GimboKonverter.exe` (the release renames it to `Gimbo Converter.exe`). ffmpeg is only embedded in the release; your own build uses an installed ffmpeg or the “ffmpeg” page. Settings and logs are stored in `%APPDATA%\GimboKonverter`.

---

<div align="center"><sub>Made by <a href="https://github.com/Hiarni">Hiarni</a> · <a href="LICENSE">MIT License</a></sub></div>
