<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="README.en.md">English</a>

<img src="docs/icon.png" width="112" alt="Gimbo Konverter">

# Gimbo Konverter

**Macht Serien- und Filmbibliotheken deutlich kleiner, ohne sichtbaren Qualitätsverlust.**

HEVC oder AV1 mit der Grafikkarte (NVIDIA, AMD, Intel) oder dem Prozessor · mehrere PCs arbeiten gemeinsam an einer Bibliothek

[Download](../../releases/latest) · [Schnellstart](#schnellstart) · [Funktionen](#funktionen) · [Änderungen](CHANGELOG.md)

<sub>Windows 10/11 (64 Bit) · Setup oder portable ZIP · ffmpeg eingebaut · Deutsch und Englisch</sub>

</div>

![Startseite](docs/screenshots/start.png)

## Schnellstart

1. **Setup** (empfohlen): `Gimbo-Converter-Setup-….exe` aus [Releases](../../releases/latest) ausführen. Es installiert für den angemeldeten Benutzer ohne Administratorrechte, legt einen Startmenü-Eintrag an und lässt sich unter „Apps“ wieder entfernen (dabei verschwinden auch Autostart und Explorer-Menü; Einstellungen und Statistik bleiben).
   **Portabel**: die ZIP entpacken und `Gimbo Converter.exe` starten, ohne Installation.
2. **Profil** wählen (*NVIDIA*, *AMD*, *Intel* oder *Prozessor*), Quell- und Zielordner eintragen.
3. Optional unter **Werkzeuge → Testmodus** den passenden Qualitätswert ermitteln.
4. **Start** drücken. Der Rest läuft von allein, auch über Nacht und im Hintergrund.

> **Mehrere PCs:** überall denselben Quell- und Zielordner eintragen, die PCs stimmen sich selbst ab.
> Zeigt Windows eine SmartScreen-Warnung: *Weitere Informationen* → *Trotzdem ausführen*.

## Funktionen

| Bereich | Was es tut |
|---|---|
| **Kodierung** | Bei NVIDIA läuft die ganze Kette auf der Grafikkarte (4K → 1080p etwa viermal so schnell), HEVC oder AV1, AMD kodiert 10 Bit und behält HDR, wenn die Karte es kann, auf Wunsch Zielqualität je Datei: der sparsamste Wert, der die gewünschte Bildqualität hält |
| **Start** | Fortschrittsring mit Restzeit und Endzeit, laufende Dateien mit Fortschritt, Laufzeit, Tempo und Ersparnis, jede einzeln anhalten oder überspringen, farbige Kennzahlen, gemeinsame Warteschlange aller PCs, Ordner oder einzelne Dateien vorziehen |
| **Bibliothek** | Größe, Codec und Ersparnis je Serie und Film, doppelte Dateien, fehlende Folgen, Probleme, für den ganzen Quellordner oder einen frei gewählten Ordner |
| **Statistik** | Diagramme für Platzgewinn pro Tag, Woche oder Monat und Ersparnis über die Zeit, Ergebnisse und Codecs als Ring, PC-Vergleich, Ranglisten und Prognose bis zum Abschluss |
| **Konvertieren** | Einzelne Dateien für Geräte (*Maximal kompatibel*, *Handy und Tablet*, *Apple*, *AV1, maximal klein*), Containerwechsel oder nur Ton |
| **Umbenennen** | Einheitliches Schema wie `S01E02 - Titel.mkv`, Begleitdateien wandern mit, mit Vorschau und Rückgängig |
| **Reparieren** | Macht fertige Dateien wieder direkt abspielbar: zu hohen HEVC-Level verlustfrei korrigieren, DTS, TrueHD, FLAC und Co. nach AC3 oder E-AC3 umwandeln, am Ort und geprüft |
| **Werkzeuge** | Testmodus mit Bildvergleich, fertige Dateien nachbessern, Prüflauf auf beschädigte Dateien, jeweils für einen Ordner oder ausgewählte Dateien |
| **Rechtsklickmenü** | Untermenü „Gimbo Konverter“ im Explorer an Videodateien und Ordnern: Komprimieren, Konvertieren, Umbenennen, Reparieren, Prüfen, Nachbessern, Analysieren, Testkodierung, jede Funktion einzeln einschaltbar, ohne Adminrechte |
| **Infobereich** | Karte mit Fortschritt per Klick, Doppelklick öffnet das Fenster, Menü mit Pause, Stopp, „Danach“ (Standby, Ruhezustand, Herunterfahren), Profilwechsel und Ordnern, Windows-Benachrichtigungen mit Ergebnis und Knöpfen |
| **Hintergrund** | Start mit Windows, Dauerbetrieb, Zeitfenster, Pause bei Spielen und Filmen im Vollbild oder solange jemand am PC arbeitet, wartet bei kurz fehlendem Netzlaufwerk oder belegtem GPU-Encoder (etwa durch ein Spiel) und versucht es später erneut, Benachrichtigung aufs Handy (ntfy oder Discord) |
| **Updates** | Sucht täglich nach neuen Versionen von Gimbo und vom eingebauten ffmpeg und zeigt vorher, was neu ist; alle Änderungen stehen auch im Programm (Einstellungen → Daten und Info). Installiert auf Knopfdruck oder automatisch, sobald gerade nichts bearbeitet wird (im Dauerbetrieb in der Pause zwischen zwei Durchläufen), und macht danach von selbst weiter. Als Setup installiert, bleibt auch der Eintrag unter „Apps“ aktuell. Für mehrere PCs zusätzlich ein Update-Ordner im Netzwerk, ffmpeg lässt sich auf die vorherige Version zurückstellen |
| **Einstellungen** | Helles oder dunkles Design oder wie Windows, Deutsch oder Englisch, alle Einstellungen und Profile in einer Datei sichern und wiederherstellen, etwa für eine Neuinstallation oder einen zweiten PC |

## Darauf ist Verlass

- **Beim Komprimieren bleiben die Originale unangetastet.** Kodiert wird in einen eigenen Zielordner. Reparieren, Nachbessern, Umbenennen und das Löschen von Doppelten ändern Dateien nur auf Auftrag, mit Vorschau und Prüfung.
- **Jede neue Datei wird geprüft:** alle Spuren vorhanden, gleiche Laufzeit, fehlerfrei dekodierbar (standardmäßig von Anfang bis Ende, im Profil umschaltbar).
- **Keine Doppelarbeit:** Jede Datei bearbeitet nur ein PC. Fällt einer aus, übernehmen die anderen.
- **Fernsehtauglich und HDR bleibt HDR:** Der Medienserver muss nicht umrechnen.
- **Sichere Updates:** Jedes Update wird mit Prüfsumme und Gimbo-Signatur geprüft, ein Update ohne passende Signatur wird nicht installiert. Startet eine neue Version nicht sauber, holt Gimbo die vorherige von selbst zurück.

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
<td><img src="docs/screenshots/profil-erweitert.png" alt="Profil, Erweitert"><br><sub><b>Profil · Zielqualität je Datei</b></sub></td>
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
<td colspan="2"><img src="docs/screenshots/start-hell.png" alt="Helles Design"><br><sub><b>Helles Design</b></sub></td>
</tr>
</table>

<p align="center"><img src="docs/banner.png" width="760" alt="Gimbo Konverter"></p>

## Lizenz und Rechtliches

- **Lizenz:** Gimbo Konverter steht unter der [MIT-Lizenz](LICENSE). Nutzen, ändern und weitergeben ist erlaubt, solange der Copyright-Hinweis erhalten bleibt. Die Software wird ohne Gewähr bereitgestellt.
- **FFmpeg:** Der Download enthält unveränderte FFmpeg-Programmdateien unter der GPL-3.0. Lizenztexte, Quellcode-Hinweise und alle weiteren Komponenten stehen in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- **Datenschutz:** Keine Telemetrie, kein Konto. Das Programm verbindet sich nur mit GitHub (Update-Prüfung und Downloads von Gimbo und ffmpeg) und, wenn du es einrichtest, mit deiner Adresse für Handy-Benachrichtigungen (ntfy oder Discord).
- **Nutzung:** Gimbo Konverter umgeht keinen Kopierschutz. Verwende es nur für Medien, die du rechtmäßig besitzt.
- **Marken:** NVIDIA, AMD, Intel, Apple und Windows sind Marken ihrer jeweiligen Inhaber.

## Bauen

```powershell
dotnet publish app/src/FilmKonverter.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

Benötigt das .NET 10 SDK. Ergebnis: `publish\GimboKonverter.exe` (das Release benennt sie in `Gimbo Converter.exe` um). ffmpeg ist nur im Release eingebettet; ein eigener Build nutzt ein installiertes ffmpeg oder die Seite „ffmpeg“. Einstellungen und Protokolle liegen unter `%APPDATA%\GimboKonverter`.

---

<div align="center"><sub>Entwickelt von <a href="https://github.com/Hiarni">Hiarni</a> · <a href="LICENSE">MIT-Lizenz</a></sub></div>
