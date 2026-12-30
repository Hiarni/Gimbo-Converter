<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="CHANGELOG.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="72" alt="Gimbo Converter">

# Changelog

**Everything new in Gimbo Converter, latest version first.**

[Download](../../releases/latest) · [README](README.en.md)

</div>

## 4.5.1

- Duplicates: before deleting, the kind of subtitles and audio tracks and separate subtitle files count as well
- Renaming reports empty analyses and no longer executes an outdated list
- “Skip check” shows the right state, unchecked files never count as checked

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-16.svg" alt="16 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Files kept unchecked no longer count as checked because of an old mark |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If a verification moves a file that was kept unchecked, the new version is checked again instead of being rebuilt endlessly |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Duplicates: a version with full subtitles is no longer deleted when the smaller one only has forced ones. Commentary and audio description tracks count separately as well |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Duplicates: if only the larger version has its own subtitle file, that version stays |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | After deleting duplicates in a single season, “encode” still takes only that season instead of the whole series |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Duplicates: two equivalent large versions are also found next to a small one with another resolution |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | After deleting duplicates the space warning is right at once, copied subtitles in the target folder go too, and an unreachable target is reported |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | If the new analysis fails after a changed setting, the old list can no longer be executed |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | A run that failed completely no longer appears under “Undo” with 0 files |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Rows deselected with “None” stay deselected when a name conflict is resolved |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | If the analysis finds nothing or leaves out folders ending with a dot, it now says so |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | The first click on “Rename” right after typing a name counts, and the wrong note about companion files that are already named correctly is gone |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | The start page now also shows, without any files, how the last run ended or what is being waited for |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | “Skip check” disappears as soon as the check is done. A click that comes too late is reported, and a paused file shows the right state afterwards |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | The question when skipping now says that an existing target file is replaced unchecked as well |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | “Resume” when converting and repairing now shows the play icon instead of the pause icon |

</details>

## 4.5.0

- The check after encoding can be skipped at your own risk: permanently in the profile (“Check finished files”) or with a button on the running file
- Unchecked files are shown as “not checked” in the results, the verification under “Tools” can catch up on it

## 4.4.1

- Rename offers to switch to Movies or Series more reliably when the wrong kind is selected

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-2.svg" alt="2 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | “Switch to Movies” and “Switch to Series” also appear when there is a sample or trailer next to the video |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | In the Series mode, movies are also recognised when the year is only in the folder name |

</details>

## 4.4.0

- New theme “Warm”: a light background in linen and brown, for windows, notices and the tray card
- Pick the theme side by side: Automatic · Light · Warm · Dark (“Automatic” used to be “Like Windows”)

## 4.3.0

- New interface, light and dark: progress ring and key figures on the start page, run, savings and free space in the title bar
- Sidebar with labels or icons only, switchable in the bar and in the settings
- Notifications appear as Gimbo's own cards at the bottom right
- Updates automatically, with notice only or by hand; ffmpeg is only updated after you confirm
- Prompts before exiting, resetting and clearing: Enter chooses No
- Thorough review: 62 bugs fixed, mainly in duplicates, renaming and at the end of a run
- If several PCs work together, please update all of them

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-62.svg" alt="62 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Files queued right at the end of a run are still processed |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | The warning before sleep or shutdown also appears in full screen |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Several notification cards no longer extend beyond the screen |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | An automatic update no longer lifts a pause set by hand |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | If Windows refuses to shut down, this is reported |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Ctrl+click no longer deselects a profile |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Exiting during an analysis keeps the files already read |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A very long log retention no longer prevents the program from starting |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A faulty backup does not block startup, and a briefly locked backup copy is not overwritten with defaults |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Backup and export no longer destroy the existing file when interrupted |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | The profile of a running job cannot be deleted |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Statistics: axes labelled correctly, PC comparison includes touch-ups |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Tools show the right profile after switching |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Test mode: a hanging ffmpeg is stopped, short videos get a quality measurement |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A finished run no longer waits for the next time window or wrongly reports a full disk; shutdown follows right away |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A restore file that is briefly locked at startup is waited for |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | ffmpeg in C:\ffmpeg is only used when the folder is in PATH |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A built-in ffmpeg damaged by a power failure is unpacked again |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A selection that cannot be queued (name ends with a dot or space) is reported |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Uninstalling also removes the unpacked ffmpeg (about 235 MB) |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | The last typed value is kept on Alt+F4 and when exiting from the tray icon |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Starting Gimbo while it is still closing opens it afterwards |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Free space and figures are current when opened from the tray |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | The menu opened with the keyboard appears at the tray icon |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | The progress bar without a percentage runs across the full width |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Duplicates: the version with better audio in one language is no longer deleted as equal |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Duplicates: links next to the original no longer cause the original to be deleted |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Duplicates: an old temporary file no longer blocks the group |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Repair and touch-up: badly damaged or cut audio no longer replaces the original |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Repair: cancelling during the replacement no longer deletes the only remaining version |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A target file placed during encoding is not overwritten, and a rewritten source is noticed |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A finished result is no longer lost when another program has the file open |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Truncated TS and M2TS videos are detected |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The time window applies again after waiting for disk space |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Space forecast and estimate include what finished during the analysis |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The problems list forgets old errors once the source was replaced and reports entries that cannot be removed |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A folder from another profile is matched to that profile during analysis |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Norwegian tracks tagged nb or nn are kept |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Duplicates: an audio track without a language is no longer deleted when it may be a language the other version lacks |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Files with AC-4 or MPEG-H audio are skipped with a reason instead of failing |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Repair and touch-up mention small faults in the audio |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A run ends right away even when a folder or another PC queued the last file |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The forecast no longer counts files that could not be made smaller as remaining |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The space forecast no longer misses entries after the statistics were reset |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Thousands of duplicate or missing episodes no longer freeze the window |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Locks on the NAS: network errors and empty lock folders no longer block other PCs |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Reset failures no longer return after the NAS was briefly away |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Very long file names: notes and taking over old locks also work on the NAS |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Notes about files that are long gone are removed after six months |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | The status for other PCs keeps updating when the clock is set back |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Renaming in the target folder warns while the source still has the old name |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Movies in collection folders such as “New (2024)” no longer count as reliably recognised |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Series starting with a number (“2 Broke Girls Episode 3”) get the right episode |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Names typed by hand also apply to unrecognised files |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | The undo list stays visible when the NAS is off |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Folders with thousands of movies and companion files are checked much faster |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Renaming works when two profiles write to the same target folder |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | An episode title made of a single word such as “Internal” is kept |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Raw AAC files and MP3 with a wrong length are no longer discarded after converting |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | DVD files (VOB, MPG) can be remuxed to MKV |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Target AV1 copies existing AV1 instead of encoding it again |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | A briefly locked result is renamed again instead of deleted |

</details>

## 4.2.3

- Several profiles with different sources and the same target no longer get in each other's way in the queue
- If several PCs work together, please update all of them: older versions still remove entries of other sources

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-4.svg" alt="4 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Entries of another source stay instead of disappearing after ten minutes as “no longer exists” |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | “Whole source” and folders with the same name are only processed by the right profile |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Folders with the same name from two sources are two entries instead of one |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Renaming only changes queue entries of its own source |

</details>

## 4.2.2

- Movie titles such as “The Extended Family” stay complete when renaming, also for file names with dots

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-2.svg" alt="2 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Movie titles with “Extended”, “Unrated” or “Directors” before the year (“The.Extended.Family.2015”) are no longer cut off |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If the NAS drops out while old notes are taken over, no half-written file is left behind |

</details>

## 4.2.1

- 38 bugs fixed, mostly in renaming and with short NAS dropouts
- Dolby Vision is kept when repairing and converting MP4 files
- TV recordings (.ts) with a time jump are no longer discarded after encoding

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-38.svg" alt="38 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Links and today's log no longer cause an error when no default program is set |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | “Show in folder” when converting no longer freezes the window while the NAS is asleep |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Four hint texts corrected: ffmpeg updates, location of the statistics, skip list, phone notifications |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Year seasons such as “S2023E05” and episodes from 1000 are also recognised for duplicates, missing episodes and series names |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the NAS drops out during the check, this is reported as a read error instead of a damaged file |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the target is inside the source folder, finished files are not picked up again after a NAS dropout |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If copying a subtitle is interrupted, the existing one in the target is kept |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Series whose folder starts with a dot (“.hack”) also show up in the problem list on a NAS |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The analysis stops when source or target drops out instead of saving wrong numbers |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Dolby Vision is kept when repairing MP4 files and when converting to MP4 |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the NAS drops out briefly while the original is checked, touch-up and repair no longer replace it with a faulty result |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A version without language information is no longer deleted as a duplicate when the smaller one may be in another language (“…German…”) |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the NAS drops out for a few seconds after encoding, the finished result is no longer lost |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A brief dropout while reading a file no longer counts as a failed attempt |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Queued jobs are no longer lost when the NAS drops out briefly |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the NAS drops out during the search, Gimbo reports it instead of showing “nothing to do” |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | TV recordings (.ts) with a time jump are no longer discarded after encoding |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Finished entries reliably leave the queue even after a NAS dropout or a leftover lock |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If a run starts while the NAS is still waking up, a later dropout no longer upsets the queue |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If the network fails during sync, no half-written file is left in the shared storage |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Notes deleted offline no longer come back when the NAS drops out again during sync |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | “S01E05 (Part 1) - The Curse” keeps its whole title, and the number of a Windows copy “(1)” no longer becomes a title or movie edition |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Double episodes such as “S01E01+02”, “S01E01 & 02” and “S01E01 and E02” are recognised |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Titles with a number, hyphen or apostrophe such as “The.2nd.Half” no longer keep their dots |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Series such as “English Teacher” no longer lose their name when the file is called “English.Teacher.S01E01” |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo carries on when a target folder is not writable right now, only its episodes stay open |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo waits for an unplugged target drive instead of naming source and output differently |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo no longer always reports “in progress” for accented letters stored in two forms |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Episode titles no longer lose their last word when the quality follows in brackets (“Caught in the Web [WEBDL-1080p]…”) |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Double episodes are also recognised as “1x01+02”, “1x01 and 1x02”, “Episode 01-02” and “01 & 02” |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | An .nfo with several episodes, or with just “Episode 5” as title, no longer replaces the title in the file name |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Season folders such as “1. Staffel”, “Season 1 1080p” and “Staffel 1 Komplett” are recognised |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | “CD1” and “CD2” before the group name count as parts of a movie, UNCENSORED and SUBFRENCH no longer end up in the title |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | If the target drops out briefly in the middle of renaming, the source keeps its name too and is not encoded again |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | After “Check now” without a network, the app checks again in an hour instead of the next day |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | An update that was found stays on offer when GitHub cannot be reached at the next check |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | A found ffmpeg update stays on offer after a search without internet, and settled notices disappear from the start page |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | Gimbo does not restart for an automatic update while typed names or prepared lists are open |

</details>

## 4.2.0

- Thorough review: 144 bugs fixed, mainly when renaming, in the library and with several PCs on a NAS
- Renaming: undo works episode by episode and also takes along outputs encoded later
- Short NAS dropouts no longer upset the queue, locks or marks

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-144.svg" alt="144 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | “Previous version” no longer removes the ffmpeg of a run that is just starting |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | The update check only says “up to date” when GitHub answered, and waits at most 30 seconds |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A restored backup no longer takes over the update folder, automatic install, ffmpeg folder and push address; these stay as set on this PC |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | If the statistics file stays locked at start, the totals are no longer overwritten with 0 later |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | On sign-out all runs are cancelled first, renaming and deleting are awaited first, and probe results are saved |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A leftover update no longer silently rolls back the running version on a later startup error |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | An ffmpeg version you rolled back is no longer announced daily as an automatic update |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A custom ffmpeg older than 4.4 is rejected instead of marking every file as failed |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | If a log cannot be archived on reset, the statistics page says so instead of reporting success |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A too-old ffmpeg is reported with its version and the minimum 4.4 when choosing the folder |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | "Load" on the ffmpeg page no longer freezes the window when a NAS is asleep |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Exiting cancels a running ffmpeg update, as the prompt says |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | If settings.json is briefly locked at startup (virus scanner), a staged backup restore is no longer discarded |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | On the ffmpeg page, a slow load from a sleeping NAS no longer overwrites a later choice |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | With several files at once the target no longer runs full: another file waits until enough space above the reserve remains |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A file on which ffmpeg hangs every time no longer comes back in every run, it is listed under Problems after two attempts |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Exiting, restarting or updating no longer interrupts “Delete duplicates” halfway through the list |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Analysis and runs start faster on a NAS: the search no longer enters .gimbo, snapshots and the target folder, and it can be cancelled |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | “Waiting for the time window” also appears when only a second slot is waiting |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If a backup or virus scanner holds the statistics at startup, the totals are no longer lost |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A crash while saving the space forecast no longer wipes all analysis results |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If ffmpeg hangs on a file, it is encoded at most twice per run instead of three times |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Signing out or an installer no longer interrupts renaming or “Delete duplicates” mid-list |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | With several files at once, a waiting file checks the space reserve again before it starts instead of filling the target |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If space runs low while another slot is still writing, continuous mode waits for it to finish instead of stopping |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A newer subtitle or .nfo in the source replaces the old file in the target; files changed later in the target stay |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Subtitles as .ttml or .smi, .tbn images and chapters (.xml) are copied to the target too, as when renaming |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | "Touch up" can be cancelled during the file search on the NAS too |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If write permission is missing when touching up or repairing, the message says so instead of "file is open" |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A source with a lasting read error is no longer re-encoded every pass: after one retry it counts as a failed attempt |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If a media server holds the target file open, the finished result waits up to 15 min instead of being discarded |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A hang gets its retry even after another short dropout |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If another slot removes a new target folder at that moment, the episode is tried again right away |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | An old .part.mkv left by a crash no longer holds back repairing a file forever |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Queue: changes in quick succession are read even with coarse NAS timestamps |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Queue: while one slot searches a large folder, the others keep working |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If another PC resets the statistics, encodes recorded only on this PC since then are kept |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | An empty shared ID heals on the next sync without two PCs creating different ones |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the run stops after a hang before the retry, it no longer counts as a failed attempt |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The verification run no longer keeps moving files whose video was copied unchanged from an already damaged original |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | After a network outage, leftover temporary files no longer stop the run for lack of space |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A verification run with a day limit no longer stalls at the start on large libraries and can be cancelled at once |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Files copied from already damaged originals are still fully checked by the verification run, and new errors are detected |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The low-space warning no longer appears wrongly after the statistics are reset |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Touch-up no longer deletes another PC's temporary file when a check hangs |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | With several parallel encodes, a file no longer wrongly reports "in progress on this PC" |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | After touch-up or repair, the verification run no longer wrongly reports files from damaged originals as broken |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The verification run detects new damage even in heavily damaged files and also checks touched-up files when limited to recent days |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Leftover temporary files next to finished files are removed and no longer block renaming |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the profile changes during a verification run, the verified marks no longer end up in the wrong store |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | With several parallel encodes, low space no longer stops the run while another file is still being checked or replaced |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | After resetting the statistics, the space forecast still warns when space gets tight |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Verifying a whole folder skips files already checked and unchanged since |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A copied video whose original is damaged further in is no longer reported as broken and rebuilt by a check run |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A video already damaged in the original no longer counts as newly damaged after an ffmpeg update |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | When a slot waits for free space, the status line says so |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | When a profile drops an audio track that runs longer than the video and the other tracks, the output no longer counts as truncated |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Long subtitles in MKV no longer skew progress and size forecast, so good encodes no longer abort early |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A finished temp file left behind by a network dropout frees its space again on the next attempt |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Badly damaged recordings with the video copied unchanged are compared with the source instead of being discarded as damaged |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A queue run no longer silently ends before the remaining entries after a short NAS dropout |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A failure is no longer counted twice after a short NAS dropout while recording it |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Bitrate and expected savings are correct even for films whose last subtitle ends long after the picture |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Progress while checking no longer stops short of 100 % for films with long subtitles after the picture |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | .gimbo-tmp files left behind after a crash are removed on the next touch-up or repair |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A short NAS dropout while comparing with the original no longer counts as "file damaged"; the file is retried next run |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If the NAS is full or read-only, marks are no longer lost: they stay local and are synced once there is space again |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If a file is queued again while it is running, its entry is no longer lost |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | With several files at once a folder entry is searched only once |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Cancelling also works while a large queued folder is being scanned |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | A short NAS hiccup while releasing no longer blocks the queue for minutes on all PCs |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | A PC that hung for long no longer overwrites other PCs' entries afterwards |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | An orphaned lock in which Finder or Explorer created files no longer blocks the file forever |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Toggling “Coordinate with other PCs” no longer switches the store in the middle of a run |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | When two profiles with different sources write to the same target, the run and the display use the same store: statistics, problems and queued episodes are no longer missing |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | The status for other PCs follows the store of the running run, not a switch changed meanwhile |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | An entry from another PC whose file is briefly missing is no longer removed at once because of a slow clock |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If the NAS connection drops while an error mark is written, the failure count no longer starts over at 0 |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | A folder of your own named "_Test" or "_Status" in the target folder is no longer deleted as a leftover |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If touch-up or repair fails after another PC took over the file, that PC's work in progress is kept |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | After another PC resets the statistics, no entries are lost any more, even with a clock that runs differently |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Reset also works while another PC briefly reads the log, and otherwise reports "not fully reset" |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | A local mirror left behind by a reset no longer overwrites another PC's new statistics |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | A short network dropout while writing a mark no longer loses it, so the file is not encoded again |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | After an NAS outage with a wrong NAS clock, marks deleted locally are no longer lost |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Another PC's lock is no longer taken over by a wrong PC clock while the NAS time can't be read |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Renaming and “Delete duplicates” no longer run at the same time |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Episode titles like “Ein Tag bei RTL” or “Das DVD-Komplott” are no longer cut off |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Orphaned subtitles keep their language code for Swedish, Danish, Finnish and many more languages too |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | IDs like [tvdbid-…] in the series folder no longer end up in the new file name |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Episode titles no longer keep groups like “x265-Sparks” and are no longer cut at “Complete” or “Proper” in dotted names |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Season folders with extras (“Season 1 [Bluray]”) and season-pack folders give the right series name |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | With source equal to target, orphaned companion files are renamed again |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | A taken name in the target folder shows in the preview instead of only when renaming |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo also covers a file whose rename was interrupted by closing the app |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Orphaned subtitles keep languages like “pt-BR” or “German” |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Codec or HDR tags with a group ("H.265-Sparks") and scene tags such as WS, PDTV or UNRATED no longer stay in the episode title |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | A checksum in anime names ("[E3A1B2C4]") is no longer read as the episode number |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | If two videos with the same name sit side by side ("Episode.mkv", "Episode.mp4"), renaming shows both as a conflict instead of skipping one that was then encoded twice |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | The rename preview for large libraries on the NAS responds faster |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Signing out or running setup during renaming no longer leaves lines out of the program log |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Sonarr names like "Caught in the Web WEBDL-1080p" keep the last title word |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | A version tag like "S01E03v2" no longer becomes the episode title "v2" |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | "Folge 5a" becomes S01E05a instead of title "a" |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Movies with spaces: audio and language tags like "Dual Audio Hindi" no longer become the edition |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | The undo log is on the NAS before each move, even after a crash |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Dropping folders from network drives no longer freezes the window |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | The rename preview of large libraries on the NAS is much faster |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Source tags like HDRip, SATRip or WEBHD no longer become the episode title or movie edition |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | If the target folder is inside the chosen folder, the encoded files no longer show up twice in the list |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | A later undo also brings back subtitles and .nfo of a video renamed elsewhere |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Preview and checks when renaming are much faster for large folders on the NAS |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Source tags like Hybrid, UHDRip, iTunes or CAM no longer become the movie edition or episode title |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Folders like "Series 1", episodes from 1000 and names like "13 Reasons Why - E01" are recognised correctly |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Names that differ only in how accented letters are encoded no longer count as taken when renaming or undoing either |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Titles like "The Hybrid", double episodes from 1000 and season-pack folders with "Series" are recognised correctly |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | With nested profiles (e.g. "Series" and "Series\Kids"), the outputs of both profiles are renamed too |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Double episodes like "1x16 - 1x17" and year seasons ("S2023E05") are recognised, tags like "[ABCD1234]" and language words like "Hindi" no longer end up in the title |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Movies like "Trailer Park Boys" are no longer skipped as trailers |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo also waits while an enclosing profile is encoding the file |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | When sources or switches change, the running analysis stops and restarts instead of finishing first |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Plex editions like "{edition-Final Cut}" are kept instead of mangled, "Theatrical Cut" stays as is |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Scene tags like DOKU, REPACK2, FiNAL or NETFLIX no longer end up in the title or edition |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Episode titles with dots like "eps1.0_hellofriend" or "…And the Bag's in the River" are kept |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo no longer separates source and output while the output is open |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | "Clear" cancels a running analysis |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo keeps an episode on its new name while its target (second NAS, USB disk) is not reachable |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo with the source NAS asleep leaves the episode at its new name instead of renaming only the output back |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Orphaned subtitles and other companion files stay with their episode on undo |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Episode titles with dots after " - " ("Der.Anfang") become "Der Anfang" again |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Editions stay as named: "Ultimate Cut", "{edition-Theatrical}" and "{edition-Extended Edition}" are no longer rewritten |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Movies no longer take title and year from a generic folder such as "New 2024" |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | When a source is picked via another path than in the profile (drive letter instead of network path), the analysis says so instead of silently not renaming the output |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Episode titles with dots and short words ("The.End.of.It") get spaces |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Analysing large movie libraries on the NAS is faster |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo also takes back outputs encoded after the rename, so the episode is not encoded again |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo works while another PC is processing some episodes; only those stay open, and an old leftover lock no longer blocks it |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo completes even if an output was meanwhile moved to _Defekt or deleted |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | If the target folder is briefly unreadable during renaming, the episode is left unchanged instead of the output keeping its old name |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | With source and target in the same folder, converted .mp4 episodes can be renamed again (no more "same name") |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | If the daily update search fails for lack of network (Wi-Fi not up at startup), it is retried after an hour instead of the next day |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | "Load" on the ffmpeg page only takes the folder that was actually checked |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | Leftovers of an ffmpeg update cut off by sign-out or setup are cleaned up at the next start |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | If the update check fails (network not ready yet), it is retried after one hour instead of two |

</details>

## 4.0.6

- Thorough review: 7 bugs fixed, mainly in the queue, with several PCs and when renaming

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-7.svg" alt="7 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A queued file that is still being copied is retried after the waiting time instead of again and again right away |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A scheduled run no longer starts while duplicates are being deleted |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If the NAS rejects a single mark, the shared store stays on for all others |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | After a repair, a film also counts as done via another path (drive letter instead of network path) and is not encoded again |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A new profile named like a deleted one no longer shows an old space warning |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Test mode reports correctly when a scheduled run starts while it checks the file |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Very long names typed by hand are shortened, part episodes such as S01E01a are kept |

</details>

## 4.0.5

- Thorough review: 15 bugs fixed, mainly with several PCs on a NAS, renaming and the queue

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-15.svg" alt="15 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Marks written during a NAS outage reach the other PCs during a long run, not only at its end; they no longer process these films twice |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | A single file name that is too long no longer switches off the shared store for all marks for two minutes |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Resetting the statistics uses the server's clock: if one PC runs fast, entries of the other PCs no longer disappear |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Network read or write errors no longer lead to an hours-long second attempt on the CPU |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Renaming and undo no longer start in a folder where a run is just starting |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | The preview reads each folder only once: no more freezing with many companion files on a NAS |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | The preview shows “in progress” for every target of the same source, not only when renaming |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Very long new names are shortened while keeping the episode tag (S01E02) |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | The undo list loads faster and shows the 200 newest runs per folder |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Renaming a profile keeps the “running out of space” warning |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The analysis reads the library only once, also with exclude patterns such as *sample* |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The size estimate is no longer skewed by duplicate sources (Film.avi next to Film.mkv) |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A file queued while it was being encoded is not processed again afterwards |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | “Processed” no longer exceeds “Total” when a queued file was put back |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | When a release is rebuilt it becomes a draft first: installed copies never see unverified files |

</details>

## 4.0.4

- Built-in changelog under Settings → Data and info
- What is new in an offered update shows right inside the “Program update” box

## 4.0.3

- New program icon without the small G, matching the rest of the Gimbo family

## 4.0.2

- When an update is offered, Gimbo shows in the settings what is new

## 4.0.1

- Program updates are signed with the Gimbo key and are only installed if the signature matches

## 4.0.0

- Ten thorough reviews: over 100 bugs fixed, mainly in updates, multiple PCs, continuous mode and renaming
- If a new version does not start cleanly after an update, Gimbo restores the previous one
- If the GPU encoder is busy or ffmpeg does not start, the run retries later instead of marking films as failed
- No more winget: Gimbo comes as a setup and as a portable ZIP from GitHub

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-30.svg" alt="30 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | If a new version fails shortly after an update, even only while loading the window, the previous one comes back silently |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Updates from a network folder are copied first and then verified; the new EXE is written to disk before the swap |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | After-run action: no shutdown or sleep while an update is loading; the PC stays awake during the countdown |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | ffmpeg update: if the new build does not start, the previous one keeps running; a rollback is not silently reinstalled |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Downloads no longer wait up to 30 minutes for an answer and detect an aborted download without a length |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Autostart resets the switch in Task Manager, an empty context menu is removed, the setup also cleans up when the EXE does not start |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Explorer requests are not picked up while exiting, the administrator hint appears only once |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the video of a new file stops early while the audio runs to the end, the file is discarded and the original is kept |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If the GPU encoder is busy (game, OBS) or the driver is disturbed, the run stops and tries later instead of marking the library as failed |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If ffmpeg does not start, continuous mode reports a failure and retries after a while instead of showing “finished” |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Repair and touch-up never overwrite a file that another program has rewritten in the meantime |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Verify: broken files no longer count as network errors, NAS recycle bins and snapshots are skipped |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Problems list without ghost errors after a profile change, orphaned marks no longer block anything |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Stale bitrate tags from other programs in MKV files no longer cause already small files to be encoded again |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Audio-only MKV files (soundtrack with cover) no longer count as unreadable, covers are taken over without reading the whole file |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | SSIM sample on the encoding's frame grid for every frame rate reduction, stall protection for TS files too |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Old AVI files: audio-only conversion no longer fails on missing timestamps, packed B-frames are unpacked |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Dolby Vision with an SDR base no longer counts as HDR, the frame rate is detected for TS/ASF without an average value too |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | A briefly busy graphics chip no longer switches off AV1 and 10 bit for minutes |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Test run: reference clip also with Blu-ray/DVD audio and for MP4 with a cover, Dolby Vision with a too old ffmpeg is skipped clearly |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Profiles: nonsense values from an import or typos (x265 preset, audio bitrate, SSIM limits, quality adjustment) are clamped |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Time the PC sleeps no longer counts as encoding time, stall detection survives the clock being set back |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Locks: releasing never deletes a new owner's lock, a failed takeover puts the folder back |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Queue: no removal during a NAS outage, only finished work covers an entry, no lock without an owner |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Shared store: deletes and rewrites while “Share data” is off are queued, verify marks are aligned |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Other PCs see the ffmpeg version a PC is really working with |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Series: release info in brackets is no episode title, extras are no specials, part 1/2 is detected after 1x02 too |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Film names: audio, group and tags after the quality are no edition, brackets in the title stay, ANSI .nfo files are read correctly |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Language codes with a region (“de-DE”) are recognised, matching subtitles are kept |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Convert: more reliable stall detection, the ffmpeg page no longer freezes |

</details>

## 3.2.8

- Eight thorough reviews: about 140 bugs fixed, mainly with several PCs, updates, continuous mode and renaming
- Folder links (junctions) no longer cause films to be encoded twice or an endless scan

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-27.svg" alt="27 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Folder links (junctions) that lead back into the library are no longer followed: no films encoded twice and no endless scan. A second disk mounted as a subfolder is still scanned |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Hidden macOS companion files (“._Film.mkv”) no longer count as broken videos |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Verify and touch-up also include the smaller of two same-name files (Film.mkv and Film.mp4) |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Problems list: blocked files no longer disappear when a smaller same-name file sits next to them |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The exception list only applies to the same source size: a source replaced by Radarr/Sonarr is tried again |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Duplicates: a different subtitle language prevents deletion |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | A broken new file that makes ffprobe hang every time is no longer re-encoded forever |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Stall watcher: sleep, NAS outages and long seeking no longer count as a stall |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | After a source upgrade (e.g. 1080p to 2160p) the old, smaller output is re-encoded |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Dolby Vision profile 7 and HDR10+ are detected correctly |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | An unusual SSIM no longer replaces an existing file; the HEVC level takes the bitrate into account |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Shared store: restoring after it was recreated no longer brings back deleted marks and also restores verification marks |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Statistics: a read error after a reset no longer overwrites new logs; PCs with a slow clock are counted |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Syncing after network outages takes differing NAS clocks into account |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | An interrupted data move no longer shortens marks or duplicates logs |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Leftovers of taken-over locks are cleaned out of the media folders |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Status of other PCs: same computer names, renamed PCs and differing clocks |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Right-click jobs no longer wait for the continuous mode's time window |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Program update: swap with retries and rollback, a failed version is not installed automatically again, the running continuous profile is kept |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | After the run: the last chosen action applies, a failure is reported |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | An Explorer right-click while Gimbo is closing is no longer lost |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Folder errors in verify and touch-up show as a message instead of a generic error |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Logs are cleaned up hourly in continuous mode, not only at startup |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Editions before the year (“Film Extended Cut (2010)”) stay an edition instead of becoming part of the title |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Titles with words like “Web”, “Complete” or “Extended” are no longer cut; language tags in brackets are removed |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Double episodes like “S01E01-S01E02” are detected; undo reports missing videos |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Target names apply for the whole session, also after “Remove finished” |

</details>

## 3.2.7

- Thorough review: fixes for verification, encoding, the queue, renaming and shutdown
- Files with two video tracks no longer lose a track

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-15.svg" alt="15 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Verification: if the path contained “network” (e.g. “The Social Network” or a NAS named NetworkStorage), a damaged file was never flagged as DAMAGED |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A leftover .part.mkv from an interrupted run stayed forever if the file was skipped afterwards, and renaming and repair considered it “being encoded” |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A file from the queue was forgotten when the error was not its fault (NAS hung, target not writable) |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Skipped series left empty folders in the target |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Scanning large collections on a NAS is faster (no extra access per file) |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | A second video track (e.g. a second camera angle) was silently lost when encoding; such files are now skipped, and an audio-only rebuild keeps the track |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | DTS-HD HRA counted as lossless and followed the wrong switch |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Cinema widescreen (e.g. 2048x858) got the 4K quality level instead of 1080p |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Data tracks such as timecode or GPS were dropped without a note |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Chained renames (E03 → E04, E02 → E03) dropped an episode from the queue |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | A damaged status file from another PC showed an error window every few seconds |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | If a folder was briefly unreachable on the first read, subtitles and .nfo of all episodes in it were not moved along |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Files that cannot be converted took up a name, so another one needlessly got “(2)” |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | “Afterwards: Nothing” in the notification area menu no longer stopped an already announced shutdown |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | “No” when restoring left an earlier staged backup in place, which was then applied at the next start |

</details>

## 3.2.6

- Thorough review: fixes for touch-up, verification, repair, convert, renaming and restore
- Renaming large folders on a NAS is much faster

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-11.svg" alt="11 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Touching up marked a never-checked target file (e.g. truncated or too large) as “meets the requirements”, so it was never re-encoded |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Verification: if the NAS was briefly gone or another program locked the file, a healthy file counted as DAMAGED and could be moved to _Defekt |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Repair replaced the original although the decoding check stalled or did not start |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Restarting only the second of two files with the same name reported “Already exists” with the first file's output and never converted it |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Rare video formats (.divx, .vob, .mts …) were not recognised as videos: subtitles moved to the wrong video, and two videos could end up with the same name |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Undo silently skipped a video that had been renamed elsewhere and renamed only its companion files back |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | After changing the template, a row marked as safe sometimes could not be ticked |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | Large folders (e.g. 2000 episodes on a NAS) were read completely for every file; now once per folder |
| <picture><img src="https://img.shields.io/badge/Store_per_target-0EA5E9?style=flat-square" alt="Store per target"></picture> | A crash while writing could empty the store's ID or mapping and bring back old notes |
| <picture><img src="https://img.shields.io/badge/Setup_and_program-D946EF?style=flat-square" alt="Setup and program"></picture> | Restore: if Gimbo restarted while the confirmation was still open (e.g. auto-update), the settings were replaced without consent |
| <picture><img src="https://img.shields.io/badge/Setup_and_program-D946EF?style=flat-square" alt="Setup and program"></picture> | A program update from GitHub was installed even without a checksum |

</details>

## 3.2.5

- Light theme with more contrast: grey background, white cards, visible borders and darker secondary text

## 3.2.4

- Back up and restore all settings and profiles in one file (Settings → Data and info)

## 3.2.3

- Scrolling without jumps: lists and pages scroll smoothly, a click no longer moves the page
- Rename: “Refresh” button (also F5) reads the chosen folders again

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-4.svg" alt="4 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Long lists (history, library, problems, convert, repair, rename) jumped by whole rows when scrolling; they now scroll smoothly like the pages |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Clicking a field or button made the page jump to another position |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Lists and pages scrolled different distances per wheel notch, also in duplicates and gaps |
| <picture><img src="https://img.shields.io/badge/Renaming-F59E0B?style=flat-square" alt="Renaming"></picture> | “Re-scan” was only an unlabelled icon next to “Rename” and was easy to miss |

</details>

## 3.2.2

- Network dropouts and a hanging NAS no longer count as failed attempts, newly arrived files reliably wait
- After an update Gimbo starts again on its own, uninstalling leaves a portable copy alone
- Progress in the notification area is correct for verify, touch-up and test mode too

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-41.svg" alt="41 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A small file that has only just arrived now counts as “too new” instead of “too small” even without a visible write lock (Linux NAS) |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Time comparisons on shares now follow the server’s clock: if it was ahead or behind, files counted as “too new” too early or for too long |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A timestamp far in the future held a file back as “too new” forever; if the ready time is on another day, the date is now shown |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | If a larger version of the same film was still being written, the target went to the smaller one; now the whole group waits |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A context-menu job whose source was still changing while encoding vanished from the queue instead of coming up again |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Queue run: the total only grew when a file was picked up and the progress jumped back; now all episodes of a folder count right away |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A file deleted during the run counted as an error and in the statistics; now it is skipped quietly |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | With several slots, idle slots ended, so a new context-menu job waited for a busy slot |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Missing read permissions or a path that is too long counted as “still being written”, so the file never came up |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Right-clicking a file on a mapped drive (Z:\) did not find the profile that uses the network path (\\SERVER) |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | The hang watchdog considered ffmpeg alive when the NAS hung, because ffmpeg 7 keeps writing identical progress lines |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | A hang while encoding counted as a failed attempt and, with the GPU pipeline, restarted the whole file without the GPU |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Network dropouts (“Invalid argument”) and write errors in the target counted as a failed attempt of the file |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Audio-only rebuild was discarded if the original already had picture errors (for example a DVB recording); now it is compared with the original |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Blocked files left a half-finished .part.mkv in the target |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Early abort extrapolated fonts and cover pictures and wrongly aborted anime episodes |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | NVIDIA and Intel GPUs without 10-bit support failed on every 10-bit source; now SDR is encoded in 8 bit and HDR is skipped |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Videos with odd width or height (for example 720×405) failed to encode |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Flags such as “original”, “dub” or “descriptions” were lost when encoding |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | BMP or WebP cover pictures counted as “missing” afterwards and the result was discarded; now they are carried over as PNG |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Frame rate limit with NTSC sources: 59.94 fps became 30 instead of 29.97 fps (judder) |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Videos with odd width or height failed to convert |
| <picture><img src="https://img.shields.io/badge/Store_per_target-0EA5E9?style=flat-square" alt="Store per target"></picture> | If the first run created the target folder itself, it briefly used the shared store and then switched in the middle of the run |
| <picture><img src="https://img.shields.io/badge/Store_per_target-0EA5E9?style=flat-square" alt="Store per target"></picture> | Simultaneous access could replace a settled store assignment with an unsettled one |
| <picture><img src="https://img.shields.io/badge/Store_per_target-0EA5E9?style=flat-square" alt="Store per target"></picture> | An empty ID file (interrupted while being created) never healed; now it is recreated after 5 minutes |
| <picture><img src="https://img.shields.io/badge/Store_per_target-0EA5E9?style=flat-square" alt="Store per target"></picture> | With a read-only source, all targets shared the same local store |
| <picture><img src="https://img.shields.io/badge/Store_per_target-0EA5E9?style=flat-square" alt="Store per target"></picture> | Renaming moved the skip list, failed attempts and check marks only in the store of one target |
| <picture><img src="https://img.shields.io/badge/Store_per_target-0EA5E9?style=flat-square" alt="Store per target"></picture> | Turning data sharing on or off made one target end up in another target’s local folder |
| <picture><img src="https://img.shields.io/badge/Store_per_target-0EA5E9?style=flat-square" alt="Store per target"></picture> | If the hidden .gimbo ID in the target was deleted, the target got a new store and the old one was orphaned |
| <picture><img src="https://img.shields.io/badge/Store_per_target-0EA5E9?style=flat-square" alt="Store per target"></picture> | The one-time takeover of marks repeated on every run after network errors or a single file that could not be copied |
| <picture><img src="https://img.shields.io/badge/Notification_area_and_start_page-F59E0B?style=flat-square" alt="Notification area and start page"></picture> | Verify, touch-up and test mode showed 0 % in the ring |
| <picture><img src="https://img.shields.io/badge/Notification_area_and_start_page-F59E0B?style=flat-square" alt="Notification area and start page"></picture> | A cancelled file counted as done |
| <picture><img src="https://img.shields.io/badge/Notification_area_and_start_page-F59E0B?style=flat-square" alt="Notification area and start page"></picture> | The remaining time included waiting periods (time window, NAS), and a single paused file still showed “Encoding” |
| <picture><img src="https://img.shields.io/badge/Notification_area_and_start_page-F59E0B?style=flat-square" alt="Notification area and start page"></picture> | A run that could not start reported nothing and the card showed “Ready” with old text |
| <picture><img src="https://img.shields.io/badge/Notification_area_and_start_page-F59E0B?style=flat-square" alt="Notification area and start page"></picture> | Notification area menu without “Waiting”; at start the numbers and profile of the previous run were still shown |
| <picture><img src="https://img.shields.io/badge/Notification_area_and_start_page-F59E0B?style=flat-square" alt="Notification area and start page"></picture> | The start page rounded 99.5 % up to “100 %” |
| <picture><img src="https://img.shields.io/badge/Notification_area_and_start_page-F59E0B?style=flat-square" alt="Notification area and start page"></picture> | Continuous mode switched off while waiting: double completion message, and the action after the run still started |
| <picture><img src="https://img.shields.io/badge/Setup_and_program-D946EF?style=flat-square" alt="Setup and program"></picture> | Uninstalling also closed a portable copy of Gimbo; now only the installed one, and cleanly (saved) |
| <picture><img src="https://img.shields.io/badge/Setup_and_program-D946EF?style=flat-square" alt="Setup and program"></picture> | After winget upgrade or a silent setup, Gimbo did not start again |
| <picture><img src="https://img.shields.io/badge/Setup_and_program-D946EF?style=flat-square" alt="Setup and program"></picture> | Switching from portable to setup: autostart and context menu still pointed to the portable EXE |
| <picture><img src="https://img.shields.io/badge/Setup_and_program-D946EF?style=flat-square" alt="Setup and program"></picture> | Uninstalling left the notification registration and update leftovers behind |

</details>

## 3.2.1

- Freshly copied films no longer count as “too small”, progress in the notification area includes the running file

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-2.svg" alt="2 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A film that was still being copied or extracted to the share when the run started counted as “too small” and was left out. It now counts as “too new” and is processed in the next run |
| <picture><img src="https://img.shields.io/badge/Notification_area-F59E0B?style=flat-square" alt="Notification area"></picture> | The notification area card and menu only counted finished files: with a single file the progress stayed at 0 % until the end. The running file now counts too, also in the ring on the start page |

</details>

## 3.2.0

- New app icon: its own colour and a large motif, easy to tell apart in the taskbar and notification area
- Profiles with the same source but different targets each have their own store (`.gimbo` folder in the target)

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-1.svg" alt="1 bug fix – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Several files passed at once via the context menu sometimes arrived in a different order than selected |

</details>

## 3.1.0

- New main download: a setup without administrator rights, with a Start menu entry and uninstall under “Apps”
- The portable ZIP is still available

## 3.0.6

- Thorough bug hunt in renaming, automatic updates in continuous mode and several PCs

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-53.svg" alt="53 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | “Skip” had no effect in the second round of a queue run |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | Verify and touch-up: the KPI cards said “compressed” and “already done”; they now say “fine”, “touched up”, “would change” and so on |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | “Around 21:40” stayed on screen during a pause and was wrong afterwards |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | Continuous mode: the re-test of a changed encoder could not be cancelled |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | Continuous mode: after renaming the profile, further changes to it no longer reached the run |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | Cancel and skip briefly froze the window on a slow network drive |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | The automatic pause calculated in local time and shifted by an hour when the clocks changed |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The space forecast also deducted replaced files as already written, so the “disk space is getting tight” warning did not appear |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | “Encode” on a group after analysing a folder outside the profiles ended with an error; now the open files go to Convert |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | The statistics forecast also used the analysis of a subfolder or a foreign folder |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Choosing the profile’s own source folder made the analysis count as partial, without space preview |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Problems: when a filter found nothing, it said “No problems” although there were others |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | English interface: problems, statistics and settings showed German date formats |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Statistics: over long periods, the points of the cumulative curve carried the date from the start of their section instead of the end |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Check decoding, SSIM measurement and target quality samples had no watchdog against a hanging ffmpeg |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | An unreadable source with an existing target file was tried up to eleven times per run and never recorded |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | AAC-LATM with 4 channels (DVB-T2) was encoded as 4.0 instead of 5.1 as shown |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Bitrate too low with “Then only convert the audio”: surplus audio tracks were not removed, the file was skipped |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Converted audio tracks kept outdated statistics tags from the source (for example a wrong frame count) |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Marks deleted during a network outage (for example “Reset” under Problems) came back after the sync |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | A failed attempt during a network outage did not count if the NAS clock was ahead |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Statistics reset during a network outage: records written afterwards were lost at the sync |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Two PCs could take over the same orphaned lock at the same time and encode the same file |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | A new analysis with a changed source redirected the marks of a running run to another store |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Mixed operation with old versions without a shared store: statistics appended later were lost |
| <picture><img src="https://img.shields.io/badge/Renaming-8B5CF6?style=flat-square" alt="Renaming"></picture> | The switches for nfo files and target files and the series filter only took effect after a new analysis |
| <picture><img src="https://img.shields.io/badge/Renaming-8B5CF6?style=flat-square" alt="Renaming"></picture> | After renaming or undoing single files, the list still showed the old names |
| <picture><img src="https://img.shields.io/badge/Renaming-8B5CF6?style=flat-square" alt="Renaming"></picture> | A leftover companion file whose new name was already taken made the episode look like a change although nothing happened; now a note explains it |
| <picture><img src="https://img.shields.io/badge/Renaming-8B5CF6?style=flat-square" alt="Renaming"></picture> | Undo across several profiles only moved the marks back in the first profile |
| <picture><img src="https://img.shields.io/badge/Renaming-8B5CF6?style=flat-square" alt="Renaming"></picture> | In folders with several series, leftover companion files could be assigned to the wrong series |
| <picture><img src="https://img.shields.io/badge/Renaming-8B5CF6?style=flat-square" alt="Renaming"></picture> | A year right after the episode marker (“S01E01.2019.1080p”) became the episode title |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Context menu “Convert” and “Repair” only switched to the page after all files had been read |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Files marked “not readable” could not be added again; now they are read again |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Leftovers of cancelled conversions (.gimbo-tmp) stayed in the target folder |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Repairing MP4: the first subtitle unintentionally became the default subtitle |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Repair had no watchdog against a hanging ffmpeg |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Verify and test mode did not run with the configured ffmpeg priority |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Touch-up occasionally picked up files from the program’s work folders |
| <picture><img src="https://img.shields.io/badge/Convert-14B8A6?style=flat-square" alt="Convert"></picture> | Picture comparison: the slider went past the end of the clip, where there was no frame |
| <picture><img src="https://img.shields.io/badge/Profiles-EC4899?style=flat-square" alt="Profiles"></picture> | Quality, QP, AQ strength and lookahead accepted typed values outside the valid range, then ffmpeg failed on every file |
| <picture><img src="https://img.shields.io/badge/Profiles-EC4899?style=flat-square" alt="Profiles"></picture> | “New from template” discarded input that had just been typed but not yet applied |
| <picture><img src="https://img.shields.io/badge/Profiles-EC4899?style=flat-square" alt="Profiles"></picture> | File types given as “*.mkv” or an empty field silently left the library empty |
| <picture><img src="https://img.shields.io/badge/Profiles-EC4899?style=flat-square" alt="Profiles"></picture> | English interface: new profiles were called “Prozessor” or “Neues Profil” |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Automatic update in continuous mode got stuck at the “Really exit?” prompt |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | If a run was cancelled on exit or for an update, the action after the run (such as sleep) could still start |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | “Update now” in the notification did nothing after Gimbo had been restarted |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Preparing an update briefly froze the window |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | If the download finished while the exit prompt was open, the update was withdrawn |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A program update overlooked an ffmpeg update that was running |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | After an automatic update a minimised window came back hidden in the notification area |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | A second automatic ffmpeg update deleted the ffmpeg the continuous run was using |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | “View” for an ffmpeg-only update opened the settings instead of the ffmpeg page |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Time window: “24:00” was rejected as the end |

</details>

## 3.0.5

- Program update without a final prompt: Gimbo downloads and checks the new version, installs it and restarts

## 3.0.4

- Thorough bug hunt, mainly in skipping and pausing single files and in the context menu

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-26.svg" alt="26 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | “Skip” could hit the next file if it had moved up on the same slot while the confirmation was open |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | “Skip” had no effect while a file was waiting for a network drive or the time window |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | Verify and touch-up: a file that had already been replaced or recorded as damaged counted as unchanged after a late click on “Skip”; now its result counts |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | A skipped file vanished from the queue instead of coming up again in the next run |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | “Pause” for a file that was just finishing paused the next file on that slot instead |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | Resuming a single paused card paused the whole run if it was the only one left, and did nothing while the run was paused |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | The end of an automatic pause (full screen, working at the PC) also resumed files paused by hand |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | If a file was cancelled before ffmpeg started, its card stayed after the run with the time still counting |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Stopping and exiting in continuous mode froze the window for up to ten seconds |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | When the clocks changed, “Running for” and the intervals between checks jumped by an hour |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | If Gimbo was already running with administrator rights, a second start ended with “Access denied”; now a clear notice appears |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | winget installation: if creating the Start menu entry failed once, it was never tried again |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | If the settings could not be read, autostart and the context menu were switched to default values |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | “Install updates automatically” installed updates even with the daily check switched off |
| <picture><img src="https://img.shields.io/badge/Context_menu-8B5CF6?style=flat-square" alt="Context menu"></picture> | Test encode and Analyse library silently took only the first of several selected files or folders; they now only appear for a single selection |
| <picture><img src="https://img.shields.io/badge/Context_menu-8B5CF6?style=flat-square" alt="Context menu"></picture> | Verify and touch-up with many selected files: only the last part of the selection arrived |
| <picture><img src="https://img.shields.io/badge/Context_menu-8B5CF6?style=flat-square" alt="Context menu"></picture> | Analysing while an analysis was running swapped the folder underneath it; now a notice appears |
| <picture><img src="https://img.shields.io/badge/Context_menu-8B5CF6?style=flat-square" alt="Context menu"></picture> | After every start the menu pointed to the copy just started, for example a test copy instead of the installed one |
| <picture><img src="https://img.shields.io/badge/Context_menu-8B5CF6?style=flat-square" alt="Context menu"></picture> | If the menu could not be registered, its switch in the settings stayed on anyway |
| <picture><img src="https://img.shields.io/badge/Context_menu-8B5CF6?style=flat-square" alt="Context menu"></picture> | Touch-up on a folder without videos showed no notice |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A folder given with a drive letter counted as a foreign folder without comparison to the target when the profile used a network path (or vice versa) |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | “Encode everything open” after analysing a single folder started the whole library |
| <picture><img src="https://img.shields.io/badge/Profiles-EC4899?style=flat-square" alt="Profiles"></picture> | The SSIM and target SSIM settings could be changed with the feature switched off; now they are greyed out |
| <picture><img src="https://img.shields.io/badge/Profiles-EC4899?style=flat-square" alt="Profiles"></picture> | With NVIDIA and AMD an empty box showed below the encoder settings |
| <picture><img src="https://img.shields.io/badge/Profiles-EC4899?style=flat-square" alt="Profiles"></picture> | The text for the size limit only changed after switching profiles |
| <picture><img src="https://img.shields.io/badge/Profiles-EC4899?style=flat-square" alt="Profiles"></picture> | The profile list only showed a changed quality and encoder after switching profiles |

</details>

## 3.0.3

- Calmer settings: related options share one box, plain grey icons, dependent rows indented

## 3.0.2

- “Reset” under Settings → Startup and window restores the original window size

## 3.0.1

- On large screens the content of every page sits in a centred column of readable width

## 3.0.0

- Pause or skip single files in progress when compressing, in the check run and when touching up
- Explorer context menu with all functions, and the library can analyse any chosen folder
- Clearer start page and shorter button bar, each file in progress shows how long it has been running

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-9.svg" alt="9 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | With several files at once, an empty second card showed below the file in progress |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | After all files finished the last cards stayed; now they disappear shortly after and only the history remains |
| <picture><img src="https://img.shields.io/badge/Start_page-F59E0B?style=flat-square" alt="Start page"></picture> | “Expected”, “So far” and “Left” of the previous file stayed after a jump until the new file got that far |
| <picture><img src="https://img.shields.io/badge/Performance-14B8A6?style=flat-square" alt="Performance"></picture> | Between two passes in continuous mode and with the window hidden, the network drive was written and read every few seconds; now only on changes and once a minute as a sign of life |
| <picture><img src="https://img.shields.io/badge/Performance-14B8A6?style=flat-square" alt="Performance"></picture> | Queue and other PCs were rebuilt every few seconds even when nothing had changed |
| <picture><img src="https://img.shields.io/badge/Performance-14B8A6?style=flat-square" alt="Performance"></picture> | The space forecast read the whole statistics log of all PCs every ten minutes; now only what was added since the analysis |
| <picture><img src="https://img.shields.io/badge/Performance-14B8A6?style=flat-square" alt="Performance"></picture> | The statistics page kept all records in memory even after leaving it |
| <picture><img src="https://img.shields.io/badge/Performance-14B8A6?style=flat-square" alt="Performance"></picture> | A badly damaged file could load tens of MB of ffmpeg error messages into memory during a check; now the start, the end and the decisive read and space errors are kept |
| <picture><img src="https://img.shields.io/badge/Performance-14B8A6?style=flat-square" alt="Performance"></picture> | ffmpeg reports progress once a second instead of twice, so the interface updates half as often |

</details>

## 2.8.2

- Notification area: the progress card opens on left-click instead of hover, a double-click opens the window

## 2.8.1

- Installable and updatable via winget
- New setting “Install updates automatically” for Gimbo and ffmpeg, in continuous mode between two passes
- Own icon in the notification area and notifications: the blue film tile from the app icon

## 2.7.0

- Choose single files: prioritise, touch-up and check run also take files, ffmpeg directly via ffmpeg.exe
- Light and dark theme reworked: all texts easy to read (contrast per WCAG), switching applies at once

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-16.svg" alt="16 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Notification_area-0EA5E9?style=flat-square" alt="Notification area"></picture> | If creating the icon fails at Windows start or Explorer restarts, the icon comes back; without an icon the window no longer hides |
| <picture><img src="https://img.shields.io/badge/Notification_area-0EA5E9?style=flat-square" alt="Notification area"></picture> | “Open” in a notification shows the window even when the program was closed, instead of hiding it again |
| <picture><img src="https://img.shields.io/badge/Notification_area-0EA5E9?style=flat-square" alt="Notification area"></picture> | Card and notice window no longer cover the taskbar and icon when the taskbar auto-hides |
| <picture><img src="https://img.shields.io/badge/Notification_area-0EA5E9?style=flat-square" alt="Notification area"></picture> | The time left on the card no longer counts pauses and earlier passes in continuous mode |
| <picture><img src="https://img.shields.io/badge/Notification_area-0EA5E9?style=flat-square" alt="Notification area"></picture> | Notifications no longer stop until restart after a single error, and older notices are no longer replaced in the notification centre |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A prioritised file that has only just finished downloading is processed once it is fully written instead of silently staying behind |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Prioritised entries follow a rename, entries that disappear are reported |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Folder names ending with a dot no longer cause a different file to be processed |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A drive as source (e.g. M:\) is handled correctly when prioritising and in target paths |
| <picture><img src="https://img.shields.io/badge/Tools-EF4444?style=flat-square" alt="Tools"></picture> | Check run and touch-up no longer process or move files from work folders such as _Test or .gimbo |
| <picture><img src="https://img.shields.io/badge/Tools-EF4444?style=flat-square" alt="Tools"></picture> | Files chosen explicitly are always checked again in the check run |
| <picture><img src="https://img.shields.io/badge/Tools-EF4444?style=flat-square" alt="Tools"></picture> | The check run no longer reports files that are still being copied as damaged |
| <picture><img src="https://img.shields.io/badge/Tools-EF4444?style=flat-square" alt="Tools"></picture> | Check run and touch-up no longer stay stuck forever when ffmpeg hangs |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | After switching between light and dark some texts were invisible or kept their old colours |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | Charts kept old pages in memory, memory use grew over long runs |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | Key figure cards could shrink to zero height in rare cases |

</details>

## 2.6.0

- New look: Start, Statistics and Library with charts, a progress ring and consistent cards
- Notification area with a progress card and an extended right-click menu
- Notices as Windows notifications, after a run with the result and the buttons “Open” and “Target folder”

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-5.svg" alt="5 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Convert and Repair no longer crash after switching pages several times (linked option buttons toggled each other endlessly) |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | The ffmpeg page no longer shows a green check mark when ffmpeg is not loaded at all |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | Underscores in prompt button texts are no longer swallowed |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | Tools and Repair have distinct icons in the navigation, Cancel and Refresh use the same icon everywhere |
| <picture><img src="https://img.shields.io/badge/Notification_area-0EA5E9?style=flat-square" alt="Notification area"></picture> | Long file names in the notification area are no longer cut mid-word but shortened readably |

</details>

## 2.5.2

- Rename detects episodes in Movies mode and vice versa, editions such as Extended stay in the name
- Prompts in the program's language and theme, the light theme is easy to read everywhere
- Multiple PCs: a short outage of the target or shared storage no longer costs locks, notes or statistics

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-en-35.svg" alt="35 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Full-range sources (yuvj420p, e.g. from cameras and phones) are no longer discarded after encoding |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | Cover images are kept when compressing and converting, in MKV as an attachment |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | The quality measurement (SSIM) is now also correct for MP4 at 23.976 frames per second and for TS recordings |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | The target quality search uses exactly the intended clip for TS recordings |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | If ffmpeg hangs without progress, it is stopped after 15 minutes and the file is retried without the graphics card |
| <picture><img src="https://img.shields.io/badge/Encoding-3B82F6?style=flat-square" alt="Encoding"></picture> | An unrecognised track in the source is shown instead of being dropped silently |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A file that is still being copied counts as “too new” instead of a failed attempt |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Read-only target files are replaced; Repair reports read-only originals up front instead of encoding for nothing |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Companion files such as .mka, .mks, .edl and Kodi images (Movie-poster.jpg etc.) are copied along |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | Queue entries with paths outside the source are rejected, nothing is written in the wrong place |
| <picture><img src="https://img.shields.io/badge/Library-10B981?style=flat-square" alt="Library"></picture> | A target inside the source folder is also detected when one is reached by drive letter and the other by network path |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If the target drops out briefly, the file no longer counts as “taken over by another PC” and the lock is not left behind |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | Notes and statistics are no longer lost if the shared storage drops out while writing |
| <picture><img src="https://img.shields.io/badge/Multiple_PCs-0EA5E9?style=flat-square" alt="Multiple PCs"></picture> | If the profile changes during a run, the running job keeps its storage |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | Episodes in Movies mode are never renamed to a movie name; a notice offers to switch the mode |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | Editions after the year (Extended, Director's Cut, 3D, Open Matte etc.) are kept, also from the folder name |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | “Part 1” no longer becomes “CD1”, “Doctor Who (2005) (2005)” and “S01E04 - – Title” no longer occur |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | Samples and trailers are not renamed in Series mode, “&” and “+” double episodes are recognised |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | If folder and file year differ or a folder mixes several series, the entry is marked “check” |
| <picture><img src="https://img.shields.io/badge/Rename-F59E0B?style=flat-square" alt="Rename"></picture> | A taken name of a companion file is found during analysis; Undo only moves within the run's folders |
| <picture><img src="https://img.shields.io/badge/Convert-8B5CF6?style=flat-square" alt="Convert"></picture> | If Movie.mkv and Movie.mp4 sit side by side, the output gets its own name instead of “already exists” |
| <picture><img src="https://img.shields.io/badge/Convert-8B5CF6?style=flat-square" alt="Convert"></picture> | In MP4 the first subtitle no longer becomes the default unintentionally |
| <picture><img src="https://img.shields.io/badge/Convert-8B5CF6?style=flat-square" alt="Convert"></picture> | If the target is not writable, there is a clear message instead of a pointless fallback |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Settings are also saved if the file is read-only or briefly locked; comments or single wrong values no longer make the file unusable |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Updates check the version and, if present, the checksum; a read-only EXE no longer blocks the next update |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Exiting during an update asks first, old download leftovers are cleaned up |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Profile import rejects empty or foreign files with a clear message |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | The saved window position is limited to the screen, the autostart entry of another copy is left alone |
| <picture><img src="https://img.shields.io/badge/Program-D946EF?style=flat-square" alt="Program"></picture> | Continuous mode handles the clock change correctly, start errors are reported instead of hanging |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | Prompts follow the language and theme of the program |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | In the light theme all colours are easy to read, badges have more contrast |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | Library and Rename scroll in small windows instead of hiding the list |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | Checkboxes in the Rename list are fully visible again |
| <picture><img src="https://img.shields.io/badge/Interface-EC4899?style=flat-square" alt="Interface"></picture> | The “New from template” menu and the selected profile are readable, radio circles line up with the heading |
| <picture><img src="https://img.shields.io/badge/Minor-64748B?style=flat-square" alt="Minor"></picture> | Scroll bars no longer cover the cards, number and unit (“54 %”, “300 GB”) are no longer split, the folder name “_Defekt” shows its underscore again in Tools |

</details>

## 2.5.1

- The built-in ffmpeg is the full build: AV1 on the CPU and HDR conversion on the GPU work everywhere
- Subtitles stay off if they were off in the source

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

- Faster with NVIDIA: decoding and downscaling on the graphics card, 4K → 1080p about four times as fast
- AV1 as a target and target quality per file (SSIM) for much smaller files
- Notifications to the phone via ntfy or Discord, and the run waits if the NAS is briefly gone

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
- The program name follows the language, the program file is called `Gimbo Converter.exe`
- Updates keep the file name, so shortcuts and autostart keep working

## 2.4.0

- New “Repair” page: fixes too high HEVC levels losslessly and converts DTS, TrueHD or FLAC to AC3/E-AC3
- For MKV and MP4, with a preview per file, replaced only after a strict check

## 2.3.5

- Updates come directly from the renamed project Gimbo-Converter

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
