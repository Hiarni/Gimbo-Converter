<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="CHANGELOG.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="72" alt="Gimbo Converter">

# Changelog

**Everything new in Gimbo Converter, latest version first.**

[Download](../../releases/latest) · [README](README.en.md)

</div>

## 2.5.1

- The built-in ffmpeg is now the full build: AV1 on the CPU and HDR conversion on the graphics card now work everywhere, without your own ffmpeg. The ffmpeg update in the program now also downloads the full build
- Subtitles stay off if they were off in the source: with several tracks and none marked as default, ffmpeg used to switch the first one on by itself

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-20.svg" alt="20 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | After HDR → SDR the file no longer carries HDR brightness metadata, TVs no longer wrongly switch to HDR |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | AAC-LATM from DVB-T2 recordings is converted to AAC for MKV instead of being copied in a form many devices cannot play |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | A subtitle running past the end of the video no longer makes the duration check fail |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Progress with variable frame rate is even and ends at 100 % |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Explicit “Encode” during continuous mode is no longer silently dropped |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the old target file is open in a player, Gimbo retries and does not note a failed attempt |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | With a full target the run stops instead of filling the target again and again |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Pause also stops quality measurements, which run with the set priority; resuming by hand is no longer paused again right away |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Missing episodes and duplicates are determined per series, even if the source folder is one level higher |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Notes created during a network dropout are no longer lost |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Locks of older program versions on PCs with the same name are no longer taken over at once |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | “Part 5” and higher, “S01E01-E02a” and “S01E01 - E10 title” are read correctly, a single “Part 1” stays the title |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | Undo respects locks in the target folder, logs no longer overwrite each other |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | The preview no longer overwrites your input, exactly the confirmed selection is renamed |
| <picture><img src="https://img.shields.io/badge/Repair-14B8A6?style=flat-square" alt="Repair"></picture> | Repair keeps the subtitle flags, repaired rows no longer show up as ready again |
| <picture><img src="https://img.shields.io/badge/Tools-EF4444?style=flat-square" alt="Tools"></picture> | Test mode reports failed samples as an error; check run and touch-up can be paused at any time |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Exiting via the notification area icon while the confirmation is open no longer crashes |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Taskbar shows errors in red, notifications for each finished file also come without run notifications, warnings also without a visible icon |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | “Always start minimised” only hides the window in the notification area if minimising there is switched on |
| <picture><img src="https://img.shields.io/badge/Minor-64748B?style=flat-square" alt="Minor"></picture> | Large folders are added quickly, two missing icons in the profile and a cut-off text on the ffmpeg page fixed |

</details>

## 2.5.0

- Faster with NVIDIA: decoding, deinterlacing and downscaling run on the graphics card, 4K → 1080p about four times as fast. If it does not work for a file, it is encoded the normal way automatically
- AV1 as target (in the profile under “Quality”): files about 20–30 % smaller at similar quality. For NVIDIA from RTX 40, Intel Arc, AMD RX 7000 or the CPU; only newer TVs and players play AV1
- New: target quality per file (profile → Advanced). Gimbo uses short clips to find the most economical quality value that still keeps the desired picture quality (SSIM). Light content such as cartoons or sitcoms becomes much smaller
- AMD encodes 10 bit and keeps HDR if the graphics card can do it (checked when the run starts)
- Convert: HDR to SDR is converted on the graphics card, about three times as fast and with better colour conversion
- New: notifications to the phone via ntfy or Discord (Settings → Notifications and appearance)
- Network drive: if the NAS is briefly gone, the run waits and continues afterwards instead of counting files as errors. Notice when other PCs use a different ffmpeg version
- After encoding, Gimbo checks that the HDR brightness metadata arrived in the new file
- Faster program start, now based on .NET 10

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-29.svg" alt="29 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A truncated or unreadable target file no longer counts as “existing” forever, it is re-encoded and replaced |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If ffmpeg is missing, the network is briefly gone or ffprobe answers too late, this no longer counts as a failed attempt of the file; the run stops or waits instead |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | After waiting for the network drive, the time window and free space are checked again |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Explicitly chosen or queued files now also respect “only the largest source counts” |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Duration check for “audio only” more precise, without false errors for TS/M2TS |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Portrait videos are no longer shrunk unnecessarily and are put into the right resolution class |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Test mode renews its reference file and shows no values from old clips |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Locks are robust against daylight saving changes, differing clocks, identical or cloned computer names and network dropouts |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | After a legitimate lock takeover, the former PC no longer deletes the new PC's working file |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Notes saved locally during a network dropout are no longer lost; deleted notes do not come back |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Subtitles keep flags such as “hearing impaired”, unreadable audio tracks (AC-4, MPEG-H) no longer make the job fail |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Duration is detected even without a container value; ffmpeg versions with “n” in the name are detected correctly |
| <picture><img src="https://img.shields.io/badge/Duplicates-8B5CF6?style=flat-square" alt="Duplicates"></picture> | A shorter but complete version is no longer deleted as an “incomplete copy” |
| <picture><img src="https://img.shields.io/badge/Duplicates-8B5CF6?style=flat-square" alt="Duplicates"></picture> | The compressed file stays if it belongs to another source that is kept |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | Undo can be repeated after a partial failure, missing files do not block it |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | If the target folder is not reachable or the new name collides with another file, nothing is renamed |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | Episode patterns “1x01-02”, “S01E01-05” are recognised, “4x100m” or “S01E05-24 hours” no longer wrongly |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | A resolved name conflict also frees the partner row |
| <picture><img src="https://img.shields.io/badge/Convert-EC4899?style=flat-square" alt="Convert"></picture> | Fresh analysis before converting, no truncated results for files still being copied |
| <picture><img src="https://img.shields.io/badge/Convert-EC4899?style=flat-square" alt="Convert"></picture> | Large MP4 files are no longer cancelled as “hanging” during the final rewrite |
| <picture><img src="https://img.shields.io/badge/Repair-14B8A6?style=flat-square" alt="Repair"></picture> | Pause and automatic pause work at any time, not only while ffmpeg runs |
| <picture><img src="https://img.shields.io/badge/Repair-14B8A6?style=flat-square" alt="Repair"></picture> | Touch-up no longer replaces a file another program has changed meanwhile |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | Program update no longer hangs on a dropped connection and can be cancelled; a declined exit restores the old version |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | An error at startup no longer leaves an invisible process behind that prevents further starts |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Window position is correct with several screens, taskbar at the top and minimised start |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Saving a profile no longer cancels a running library analysis; folders entered as text take effect immediately |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Cancel is possible already during the start phase; “Stop after current files” also applies in continuous mode |
| <picture><img src="https://img.shields.io/badge/Minor-64748B?style=flat-square" alt="Minor"></picture> | Settings files without profiles and interrupted folder moves are repaired instead of blocking saving |
| <picture><img src="https://img.shields.io/badge/Minor-64748B?style=flat-square" alt="Minor"></picture> | Language “Automatic” and an unreachable update folder are reported correctly |

</details>

## 2.4.2

- New program icon in the style of the Gimbo apps: a white G above a film strip tile

## 2.4.1

- Window size, position and maximized state are kept for the next start
- The program name follows the language: “Gimbo Konverter” in German, “Gimbo Converter” in English. The program file is now called `Gimbo Converter.exe`
- When updating from within the program, the file keeps its current name, so shortcuts and autostart keep working

## 2.4.0

- New: “Repair” page. Makes finished files play directly again: a too high HEVC level is corrected losslessly, audio that TVs cannot play (DTS, TrueHD, FLAC …) is converted to AC3 or E-AC3
- For MKV and MP4, folders or files via drag and drop, preview per file, replaced only after a strict check

## 2.3.5

- Updates now come directly from the renamed project Gimbo-Converter

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-2.svg" alt="2 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Duplicates-8B5CF6?style=flat-square" alt="Duplicates"></picture> | Intact files are no longer randomly reported as “end not readable”, so the check is more reliable |
| <picture><img src="https://img.shields.io/badge/Language-3B82F6?style=flat-square" alt="Language"></picture> | English interface: date in the disk space notice shown correctly |

</details>

## 2.3.4

- Faster updates: downloads over several connections, with a speed display
- Sidebar can stay expanded permanently
- Earlier rename runs can be deleted
