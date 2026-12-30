<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="README.en.md">English</a>

<img src="docs/icon.png" width="112" alt="Gimbo Konverter">

# Gimbo Konverter

**Macht Serien- und Filmbibliotheken deutlich kleiner, ohne sichtbaren Qualitätsverlust.**

HEVC oder AV1 mit der Grafikkarte (NVIDIA, AMD, Intel) oder dem Prozessor · mehrere PCs arbeiten gemeinsam an einer Bibliothek

![Version](https://img.shields.io/github/v/release/Hiarni/Gimbo-Converter?label=Version&color=5b6cff)
![Windows](https://img.shields.io/badge/Windows-10%2F11-0078d4?logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0naHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmcnIHZpZXdCb3g9JzAgMCAyNCAyNCcgZmlsbD0nd2hpdGUnPjxwYXRoIGQ9J00zIDNoMThhMSAxIDAgMCAxIDEgMXYxMmExIDEgMCAwIDEtMSAxaC03djJoM3YySDd2LTJoM3YtMkgzYTEgMSAwIDAgMS0xLTFWNGExIDEgMCAwIDEgMS0xem0xIDJ2MTBoMTZWNXonLz48L3N2Zz4%3D&logoColor=white)
![.NET](https://img.shields.io/badge/.NET_10-WPF-512bd4?logo=dotnet&logoColor=white)
![Lizenz](https://img.shields.io/badge/Lizenz-MIT-f5a623)

[**Herunterladen**](../../releases/latest) · [**Alle Versionen**](../../releases) · [**Änderungen**](CHANGELOG.md)

<sub>Windows 10/11 (64 Bit) · Setup oder portable ZIP · ffmpeg eingebaut · Deutsch und Englisch</sub>

</div>

![Startseite](docs/screenshots/start.png)

## Schnellstart

1. **Setup** aus [Releases](../../releases/latest) ausführen (ohne Administratorrechte, unter „Apps“ wieder entfernbar) oder die **portable ZIP** entpacken.
2. **Profil** wählen (*NVIDIA*, *AMD*, *Intel* oder *Prozessor*), Quell- und Zielordner eintragen.
3. **Start** drücken. Der Rest läuft von allein, auch über Nacht und im Hintergrund.

> **Mehrere PCs:** überall denselben Quell- und Zielordner eintragen, die PCs stimmen sich selbst ab.
> SmartScreen-Warnung: *Weitere Informationen* → *Trotzdem ausführen*.

## Funktionen

| Bereich | Was es tut |
|---|---|
| **Kodierung** | HEVC oder AV1 auf NVIDIA, AMD, Intel oder dem Prozessor; bei NVIDIA die ganze Kette auf der Grafikkarte; 10 Bit und HDR bleiben; auf Wunsch Zielqualität je Datei |
| **Start** | Fortschritt mit Restzeit, laufende Dateien einzeln anhalten oder überspringen, auf eigene Gefahr auch nur ihre Prüfung, gemeinsame Warteschlange aller PCs |
| **Bibliothek** | Größe, Codec und Ersparnis je Serie und Film, Doppelte, fehlende Folgen, Probleme |
| **Statistik** | Platzgewinn über die Zeit, PC-Vergleich, Prognose bis zum Abschluss |
| **Konvertieren** | Einzelne Dateien für Fernseher, Handy, Apple oder kleinstes AV1, Containerwechsel, nur Ton |
| **Umbenennen** | Einheitliche Namen für Serien und Filme, z. B. `S01E02 - Titel.mkv`, mit Begleitdateien, Vorschau und Rückgängig |
| **Reparieren** | Zu hohen HEVC-Level verlustfrei korrigieren, DTS, TrueHD und Co. nach AC3 oder E-AC3 |
| **Werkzeuge** | Testmodus mit Bildvergleich, Nachbessern, Prüflauf für beschädigte und noch ungeprüfte Dateien |
| **Explorer und Infobereich** | Rechtsklickmenü für Dateien und Ordner, Fortschrittskarte, Pause, „Danach“ (Standby, Herunterfahren), Benachrichtigungen |
| **Hintergrund** | Start mit Windows, Dauerbetrieb, Zeitfenster, Pause bei Spielen oder wenn jemand am PC arbeitet, Nachricht aufs Handy (ntfy, Discord) |
| **Updates** | Gimbo und ffmpeg täglich prüfen, Neuerungen vorab sehen; Gimbo auf Knopfdruck oder automatisch in Arbeitspausen, ffmpeg immer erst nach Rückfrage |
| **Einstellungen** | Hell, warm, dunkel oder automatisch wie Windows, Seitenleiste mit Beschriftung oder nur mit Symbolen, Deutsch oder Englisch, alles in einer Datei sichern und wiederherstellen |

**Was geht und was nicht:** Läuft unter Windows 10/11 (64 Bit), Quellen auf lokalen Platten oder NAS-Freigaben, Ausgabe als MKV oder MP4. Kein macOS oder Linux, keine kopiergeschützten Medien.

## Darauf ist Verlass

Gimbo ändert nichts, was es nicht vorher geprüft hat.

- **Originale bleiben unangetastet:** Kodiert wird in einen eigenen Zielordner; Reparieren, Umbenennen und Löschen von Doppelten nur auf Auftrag, mit Vorschau.
- **Jede neue Datei wird geprüft:** alle Spuren da, gleiche Laufzeit, fehlerfrei dekodierbar (auf eigene Gefahr abschaltbar).
- **Keine Doppelarbeit:** Jede Datei bearbeitet nur ein PC; fällt einer aus, übernehmen die anderen. Kurze NAS-Aussetzer bringen nichts durcheinander.
- **Fernsehtauglich, HDR bleibt HDR:** Der Medienserver muss nicht umrechnen.
- **Sichere Updates:** nur mit passender Gimbo-Signatur; startet eine neue Version nicht sauber, kommt die vorherige zurück.

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/screenshots/tray-karte.png" alt="Infobereich, Karte"><br><sub><b>Infobereich · Karte per Klick</b></sub></td>
<td width="50%"><img src="docs/screenshots/tray-menue.png" alt="Infobereich, Menü"><br><sub><b>Infobereich · Rechtsklick-Menü</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/bibliothek.png" alt="Bibliothek"><br><sub><b>Bibliothek</b></sub></td>
<td width="50%"><img src="docs/screenshots/bibliothek-doppelte.png" alt="Doppelte"><br><sub><b>Doppelte Dateien</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/statistik.png" alt="Statistik"><br><sub><b>Statistik</b></sub></td>
<td><img src="docs/screenshots/konvertieren.png" alt="Konvertieren"><br><sub><b>Konvertieren</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/reparieren.png" alt="Reparieren"><br><sub><b>Reparieren</b></sub></td>
<td><img src="docs/screenshots/umbenennen-serien.png" alt="Umbenennen"><br><sub><b>Umbenennen</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/profil-qualitaet.png" alt="Profil, Qualität"><br><sub><b>Profil · Qualität und Video-Codec</b></sub></td>
<td><img src="docs/screenshots/profil-video.png" alt="Profil, Video"><br><sub><b>Profil · GPU-Kette und 10 Bit</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/profil-erweitert.png" alt="Profil, Erweitert"><br><sub><b>Profil · Prüfung und Zielqualität je Datei</b></sub></td>
<td><img src="docs/screenshots/werkzeuge.png" alt="Werkzeuge"><br><sub><b>Werkzeuge</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/einstellungen-arbeitsweise.png" alt="Einstellungen, Arbeitsweise"><br><sub><b>Einstellungen · Vollbild-Pause, Dauerbetrieb, Zeitfenster</b></sub></td>
<td><img src="docs/screenshots/einstellungen-hinweise.png" alt="Einstellungen, Hinweise"><br><sub><b>Benachrichtigung aufs Handy</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/start-leer.png" alt="Start ohne Lauf"><br><sub><b>Start · bereit, mit Gesamtersparnis</b></sub></td>
<td><img src="docs/screenshots/hinweis-fertig.png" alt="Hinweis nach dem Lauf"><br><sub><b>Hinweis nach dem Lauf</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/start-hell.png" alt="Helles Design"><br><sub><b>Helles Design</b></sub></td>
<td><img src="docs/screenshots/start-warm.png" alt="Warmes Design"><br><sub><b>Warmes Design</b></sub></td>
</tr>
</table>

<p align="center"><img src="docs/banner.png" width="760" alt="Gimbo Konverter"></p>

## Lizenz und Rechtliches

- **Lizenz:** [MIT](LICENSE), ohne Gewähr.
- **Fremdwerkzeuge:** Der Download enthält unverändertes FFmpeg (GPL-3.0); für mitgeladene Komponenten gelten deren Bedingungen, siehe [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- **Server:** Keine Telemetrie, kein Konto. Gimbo spricht nur mit GitHub (Updates von Gimbo und ffmpeg) und, falls eingerichtet, mit deiner Adresse für Handy-Nachrichten (ntfy oder Discord).
- **Nutzung:** Umgeht keinen Kopierschutz. Nur für Medien verwenden, die du besitzt oder bearbeiten darfst.

## Bauen

```powershell
dotnet publish app/src/FilmKonverter.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

Benötigt das .NET 10 SDK. ffmpeg ist nur im Release eingebettet; ein eigener Build nutzt ein installiertes ffmpeg.

---

<div align="center"><sub>Entwickelt von <a href="https://github.com/Hiarni">Hiarni</a> · <a href="LICENSE">MIT-Lizenz</a></sub></div>
