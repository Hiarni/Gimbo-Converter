<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="CHANGELOG.en.md">English</a>

<img src="docs/icon.png" width="72" alt="Gimbo Konverter">

# Änderungen

**Alle Neuerungen im Gimbo Konverter, die neueste Version zuerst.**

[Download](../../releases/latest) · [README](README.md)

</div>

## 2.5.0

- Schneller mit NVIDIA: Dekodieren, Deinterlacing und Verkleinern laufen auf der Grafikkarte, 4K → 1080p etwa viermal so schnell. Klappt es bei einer Datei nicht, wird sie automatisch auf dem normalen Weg kodiert
- AV1 als Ziel wählbar (im Profil unter „Qualität“): Dateien etwa 20–30 % kleiner bei ähnlicher Qualität. Für NVIDIA ab RTX 40, Intel Arc, AMD RX 7000 oder den Prozessor; AV1 spielen nur neuere Fernseher und Player ab
- Neu: Zielqualität je Datei (Profil → Erweitert). Gimbo sucht an kurzen Ausschnitten den sparsamsten Qualitätswert, der die gewünschte Bildqualität (SSIM) noch hält. Leichte Inhalte wie Zeichentrick oder Sitcoms werden dadurch deutlich kleiner
- AMD kodiert 10 Bit und behält HDR, wenn die Grafikkarte es kann (wird beim Lauf geprüft)
- Konvertieren: HDR nach SDR wird auf der Grafikkarte umgerechnet, etwa dreimal so schnell und mit besserer Farbumsetzung
- Neu: Benachrichtigung aufs Handy über ntfy oder Discord (Einstellungen → Hinweise und Darstellung)
- Netzlaufwerk: Ist die NAS kurz weg, wartet der Lauf und macht danach weiter, statt Dateien als Fehler zu werten. Hinweis, wenn andere PCs eine andere ffmpeg-Version nutzen
- Nach dem Kodieren wird geprüft, ob die HDR-Helligkeitsangaben in der neuen Datei angekommen sind
- Schnellerer Programmstart, Grundlage jetzt .NET 10

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-29.svg" alt="29 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Eine abgeschnittene oder unlesbare Zieldatei gilt nicht mehr dauerhaft als „vorhanden“, sie wird neu kodiert und ersetzt |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Fehlt ffmpeg, ist das Netz kurz weg oder antwortet ffprobe zu spät, zählt das nicht mehr als Fehlversuch der Datei; der Lauf hält bzw. wartet stattdessen |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Nach dem Warten auf das Netzlaufwerk werden Zeitfenster und freier Platz erneut geprüft |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Gezielt gewählte oder eingereihte Dateien beachten jetzt auch „nur die größte Quelle zählt“ |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Laufzeitprüfung bei „nur Ton“ genauer, bei TS/M2TS ohne falsche Fehler |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Hochkant-Videos werden nicht mehr unnötig verkleinert und in die richtige Auflösungsklasse eingeordnet |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Testmodus erneuert seine Vergleichsdatei und zeigt keine Werte aus alten Clips |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Sperren sind robust gegen Sommerzeit-Umstellung, abweichende Uhren, gleiche oder geklonte Rechnernamen und Netzaussetzer |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Nach einer rechtmäßigen Sperrübernahme löscht der frühere PC die Arbeitsdatei des neuen nicht mehr |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Vermerke, die während eines Netzaussetzers lokal gespeichert wurden, gehen nicht mehr verloren; gelöschte Vermerke kommen nicht zurück |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Untertitel behalten Kennzeichen wie „Hörgeschädigte“, nicht lesbare Tonspuren (AC-4, MPEG-H) lassen den Auftrag nicht mehr scheitern |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Laufzeit wird auch ohne Angabe im Container erkannt; ffmpeg-Versionen mit „n“ im Namen werden richtig erkannt |
| <picture><img src="https://img.shields.io/badge/Doppelte-8B5CF6?style=flat-square" alt="Doppelte"></picture> | Eine kürzere, aber vollständige Fassung wird nicht mehr als „unvollständige Kopie“ gelöscht |
| <picture><img src="https://img.shields.io/badge/Doppelte-8B5CF6?style=flat-square" alt="Doppelte"></picture> | Die komprimierte Datei bleibt, wenn sie zu einer anderen, bleibenden Quelle gehört |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Rückgängig lässt sich nach einem Teilfehler wiederholen, fehlende Dateien blockieren es nicht |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Ist der Zielordner nicht erreichbar oder kollidiert der neue Name mit einer anderen Datei, wird nichts umbenannt |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Folgenmuster „1x01-02“, „S01E01-05“ werden erkannt, „4x100m“ oder „S01E05-24 Stunden“ nicht mehr falsch |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Ein aufgelöster Namenskonflikt gibt auch die Partnerzeile wieder frei |
| <picture><img src="https://img.shields.io/badge/Konvertieren-EC4899?style=flat-square" alt="Konvertieren"></picture> | Frische Analyse vor dem Umwandeln, keine abgeschnittenen Ergebnisse bei Dateien, die gerade noch kopiert werden |
| <picture><img src="https://img.shields.io/badge/Konvertieren-EC4899?style=flat-square" alt="Konvertieren"></picture> | Große MP4-Dateien werden beim abschließenden Umschreiben nicht mehr als „hängt“ abgebrochen |
| <picture><img src="https://img.shields.io/badge/Reparieren-14B8A6?style=flat-square" alt="Reparieren"></picture> | Pause und automatische Pause greifen jederzeit, nicht nur während ffmpeg läuft |
| <picture><img src="https://img.shields.io/badge/Reparieren-14B8A6?style=flat-square" alt="Reparieren"></picture> | Nachbessern ersetzt keine Datei, die ein anderes Programm inzwischen geändert hat |
| <picture><img src="https://img.shields.io/badge/Updates-E5A00D?style=flat-square" alt="Updates"></picture> | Programm-Update hängt nicht mehr bei abgebrochener Verbindung und lässt sich abbrechen; ein abgelehntes Beenden stellt die alte Version wieder her |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Ein Fehler beim Start lässt keinen unsichtbaren Prozess mehr zurück, der weitere Starts verhindert |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Fensterlage stimmt auch mit mehreren Bildschirmen, Taskleiste oben und minimiertem Start |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Speichern eines Profils bricht eine laufende Bibliotheks-Analyse nicht mehr ab; Ordner per Texteingabe wirken sofort |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Abbrechen schon während der Startphase möglich; „Nach laufenden Dateien stoppen“ gilt auch im Dauerbetrieb |
| <picture><img src="https://img.shields.io/badge/Kleinigkeiten-64748B?style=flat-square" alt="Kleinigkeiten"></picture> | Einstellungsdateien ohne Profile und abgebrochene Ordner-Umzüge werden repariert statt das Speichern zu sperren |
| <picture><img src="https://img.shields.io/badge/Kleinigkeiten-64748B?style=flat-square" alt="Kleinigkeiten"></picture> | Sprache „Automatisch“ und nicht erreichbarer Update-Ordner melden sich richtig |

</details>

## 2.4.2

- Neues Programm-Icon im Stil der Gimbo-Apps: weißes G, darunter eine Filmstreifen-Kachel

## 2.4.1

- Fenstergröße, Position und Vollbild bleiben beim nächsten Start erhalten
- Der Programmname folgt der Sprache: „Gimbo Konverter“ auf Deutsch, „Gimbo Converter“ auf Englisch. Die Programmdatei heißt jetzt `Gimbo Converter.exe`
- Beim Update aus dem Programm behält die Datei ihren bisherigen Namen, Verknüpfungen und Autostart funktionieren weiter

## 2.4.0

- Neu: Seite „Reparieren“. Macht fertige Dateien wieder direkt abspielbar: ein zu hoher HEVC-Level wird verlustfrei korrigiert, Ton, den Fernseher nicht können (DTS, TrueHD, FLAC …), wird nach AC3 oder E-AC3 umgewandelt
- Für MKV und MP4, Ordner oder Dateien per Ziehen, Vorschau je Datei, Ersetzen erst nach strenger Prüfung

## 2.3.5

- Updates kommen jetzt direkt vom umbenannten Projekt Gimbo-Converter

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-2.svg" alt="2 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Doppelte-8B5CF6?style=flat-square" alt="Doppelte"></picture> | Intakte Dateien werden nicht mehr zufällig als „Ende nicht lesbar“ gemeldet, die Prüfung ist dadurch zuverlässiger |
| <picture><img src="https://img.shields.io/badge/Sprache-3B82F6?style=flat-square" alt="Sprache"></picture> | Englische Oberfläche: Datum im Hinweis zum Speicherplatz korrekt dargestellt |

</details>

## 2.3.4

- Schnellere Updates: Downloads über mehrere Verbindungen, mit Geschwindigkeitsanzeige
- Seitenleiste auf Wunsch dauerhaft ausgeklappt
- Frühere Umbenennen-Läufe lassen sich löschen
