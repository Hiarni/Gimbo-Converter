<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="README.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="112" alt="Gimbo Converter">

# Gimbo Converter

**Shrinks TV and movie libraries considerably, without visible quality loss.**

HEVC or AV1 on the graphics card (NVIDIA, AMD, Intel) or the CPU · several PCs work together on one library

![Version](https://img.shields.io/github/v/release/Hiarni/Gimbo-Converter?label=Version&color=5b6cff)
![Windows](https://img.shields.io/badge/Windows-10%2F11-0078d4?logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0naHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmcnIHZpZXdCb3g9JzAgMCAyNCAyNCcgZmlsbD0nd2hpdGUnPjxwYXRoIGQ9J00zIDNoMThhMSAxIDAgMCAxIDEgMXYxMmExIDEgMCAwIDEtMSAxaC03djJoM3YySDd2LTJoM3YtMkgzYTEgMSAwIDAgMS0xLTFWNGExIDEgMCAwIDEgMS0xem0xIDJ2MTBoMTZWNXonLz48L3N2Zz4%3D&logoColor=white)
![.NET](https://img.shields.io/badge/.NET_10-WPF-512bd4?logo=dotnet&logoColor=white)
![License](https://img.shields.io/badge/License-MIT-f5a623)

[**Download**](../../releases/latest) · [**All versions**](../../releases) · [**Changelog**](CHANGELOG.en.md)

<sub>Windows 10/11 (64-bit) · Setup or portable ZIP · ffmpeg built in · German and English</sub>

</div>

![Home page](docs/screenshots/en/start.png)

## Quick start

1. Run the **setup** from [Releases](../../releases/latest) (no administrator rights, removable under “Apps”) or unzip the **portable ZIP**.
2. Choose a **profile** (*NVIDIA*, *AMD*, *Intel* or *CPU*) and enter the source and target folders.
3. Press **Start**. Everything else runs on its own, overnight and in the background too.

> **Several PCs:** enter the same source and target folder on each PC, they coordinate by themselves.
> SmartScreen warning: *More info* → *Run anyway*.

## Features

| Area | What it does |
|---|---|
| **Encoding** | HEVC or AV1 on NVIDIA, AMD, Intel or the CPU; with NVIDIA the whole pipeline runs on the graphics card; 10 bit and HDR are kept; upper limit for resolution and frame rate; optional target quality per file |
| **Profiles** | Templates for NVIDIA, AMD, Intel and CPU, separate folders and rules per profile, import and export |
| **Audio and subtitles** | Choose languages, remove commentary and audio description tracks, convert lossless audio and DTS to AC3 or E-AC3, detect forced subtitles |
| **File selection** | Filter by name, size, codec and bitrate; selectable order, e.g. largest saving potential first; freshly copied files wait |
| **Start** | Progress with time left, shared queue for all PCs, drag files and folders in to move them up. Pause or skip running files one by one. “Skip check” leaves out only the check, at your own risk; the file then counts as “not checked” and the check run can catch up on it |
| **Library** | Size, codec and savings per series and movie, missing episodes, problem files, encode open files selectively. Gimbo only deletes duplicates if the remaining version lacks no recognisable kind of audio or subtitles; separate subtitle files protect a version |
| **Statistics** | Space saved over time, PC comparison, largest savings, forecast until completion |
| **Convert** | Single files for TVs, phones, Apple or smallest AV1, container change, audio only; existing files are never overwritten |
| **Rename** | Consistent names for series and movies, e.g. `S01E02 - Title.mkv`, also from your own templates, with companion files, preview and undo |
| **Repair** | Correct a too high HEVC level losslessly, DTS, TrueHD and the like to AC3 or E-AC3 |
| **Tools** | Test mode with picture comparison, touch-up of audio and subtitles in finished files without re-encoding the video, check run for damaged and not yet checked files |
| **ffmpeg** | Use the built-in, an installed or your own version, test encoders, go back to the previous one after an update |
| **Explorer and notification area** | Context menu for files and folders, each function selectable; progress card, pause, “afterwards” (sleep, shut down), notifications |
| **Background** | Starts with Windows, continuous mode, time window, pauses for games or while someone uses the PC, phone messages (ntfy, Discord) |
| **Updates** | Checks Gimbo and ffmpeg daily, shows what is new beforehand; Gimbo installs on request or automatically during breaks, optionally from a network folder for all PCs; ffmpeg only after asking |
| **Settings** | Light, warm, dark or automatic like Windows, sidebar with labels or icons only, German or English, back up and restore everything in one file |

**What works and what doesn't:** Runs on Windows 10 (version 1809 or later) and 11 (64-bit), sources on local drives or NAS shares, output as MKV or MP4. No macOS or Linux, no copy-protected media.

## What you can rely on

Gimbo changes nothing it has not checked first.

- **Originals stay untouched:** encoding goes into a separate target folder; repair, touch-up, rename and deleting duplicates only on request, with preview.
- **Every new file is checked:** all tracks present, same duration, decodes without errors (can be switched off at your own risk).
- **No duplicate work:** each file is handled by one PC only; if one fails, the others take over. Short NAS dropouts upset nothing, and if the target fills up, the run pauses.
- **TV friendly, HDR stays HDR:** the media server does not have to transcode. Dolby Vision and HDR10+ usually become HDR10; Gimbo does not encode Dolby Vision without an HDR10 base.
- **Safe updates:** only with a matching Gimbo signature; if a new version does not start cleanly, the previous one comes back.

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
<td><img src="docs/screenshots/en/profil-erweitert.png" alt="Profile, advanced"><br><sub><b>Profile · Check and target quality per file</b></sub></td>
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
<td><img src="docs/screenshots/en/start-pruefung.png" alt="Skip check"><br><sub><b>Start · Skip the check of a running file</b></sub></td>
<td><img src="docs/screenshots/en/bildvergleich.png" alt="Picture comparison"><br><sub><b>Test mode · Picture comparison with the original</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/bibliothek-probleme.png" alt="Library, problems"><br><sub><b>Library · Problem files</b></sub></td>
<td><img src="docs/screenshots/en/profil-ton.png" alt="Profile, audio"><br><sub><b>Profile · Languages and audio formats</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/ffmpeg.png" alt="ffmpeg"><br><sub><b>ffmpeg · Version and encoders</b></sub></td>
<td><img src="docs/screenshots/en/rueckfrage.png" alt="Confirmation"><br><sub><b>Confirmation before renaming</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/einstellungen-start.png" alt="Settings, startup and window"><br><sub><b>Settings · Startup and context menu</b></sub></td>
<td><img src="docs/screenshots/en/einstellungen-daten.png" alt="Settings, data and info"><br><sub><b>Settings · Backup and updates</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/start-hell.png" alt="Light theme"><br><sub><b>Light theme</b></sub></td>
<td><img src="docs/screenshots/en/start-warm.png" alt="Warm theme"><br><sub><b>Warm theme</b></sub></td>
</tr>
</table>

<p align="center"><img src="docs/banner.en.png" width="760" alt="Gimbo Converter"></p>

## License and legal

- **License:** [MIT](LICENSE), without warranty.
- **Third-party tools:** The download contains unmodified FFmpeg (GPL-3.0); bundled components are under their own terms, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- **Servers:** No telemetry, no account. Gimbo only talks to GitHub (updates of Gimbo and ffmpeg) and, if set up, your address for phone messages (ntfy or Discord).
- **Use:** Does not circumvent copy protection. Only use it for media you own or are allowed to edit.

## Building

```powershell
dotnet publish app/src/FilmKonverter.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

Requires the .NET 10 SDK. ffmpeg is only embedded in the release; your own build uses an installed ffmpeg.

---

<div align="center"><sub>Made by <a href="https://github.com/Hiarni">Hiarni</a> · <a href="LICENSE">MIT License</a></sub></div>
