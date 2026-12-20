<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="CHANGELOG.en.md">English</a>

<img src="docs/icon.png" width="72" alt="Gimbo Konverter">

# Änderungen

**Alle Neuerungen im Gimbo Konverter, die neueste Version zuerst.**

[Download](../../releases/latest) · [README](README.md)

</div>

## 4.0.5

- Eine weitere gründliche Prüfung: 15 Fehler behoben, vor allem bei mehreren PCs am NAS, beim Umbenennen und in der Warteschlange

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-15.svg" alt="15 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Vermerke aus einem NAS-Aussetzer erreichen die anderen PCs schon während eines Dauerlaufs, nicht erst an dessen Ende; sie bearbeiten diese Filme nicht mehr doppelt |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Ein einzelner zu langer Dateiname schaltet die gemeinsame Ablage nicht mehr zwei Minuten lang für alle Vermerke ab |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Statistik zurücksetzen nimmt die Uhr des Servers: geht ein PC vor, verschwinden keine Einträge der anderen PCs mehr |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Lese- oder Schreibfehler am Netz führen nicht mehr zu einem stundenlangen zweiten Versuch auf dem Prozessor |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Umbenennen und Rückgängig starten nicht mehr in einem Ordner, in dem gerade ein Lauf beginnt |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Die Vorschau liest jeden Ordner nur noch einmal: bei vielen Begleitdateien auf dem NAS kein Einfrieren mehr |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | „In Arbeit“ zeigt die Vorschau für alle Ziele derselben Quelle, nicht erst beim Umbenennen |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Sehr lange neue Namen werden gekürzt, die Folgenangabe (S01E02) bleibt dabei erhalten |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Die Liste zum Rückgängigmachen lädt schneller und zeigt die 200 neuesten Läufe je Ordner |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Profil umbenennen behält die Warnung „Speicherplatz wird knapp“ |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Die Analyse liest die Bibliothek nur noch einmal, auch mit Ausschlussmustern wie *sample* |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Die Größenschätzung wird nicht mehr von doppelten Quellen (Film.avi neben Film.mkv) verzerrt |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Eine Datei, die während des Kodierens eingereiht wurde, kommt danach nicht noch einmal dran |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | „Verarbeitet“ steht nicht mehr über „Gesamt“, wenn eine eingereihte Datei zurückgestellt wurde |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Wird ein Release neu gebaut, ist es sofort wieder ein Entwurf: installierte Programme sehen nie ungeprüfte Dateien |

</details>

## 4.0.4

- Eingebauter Changelog unter Einstellungen → Daten und Info: die installierte Version und alle früheren zum Aufklappen, mit allen Fehlerbehebungen. Die Neuerungen eines angebotenen Updates stehen jetzt direkt im Kasten „Programm-Update“ (wie bei Gimbo Defragger)

## 4.0.3

- Neues Programmsymbol ohne das kleine G oben links, passend zur übrigen Gimbo-Familie

## 4.0.2

- Wird ein Programm-Update angeboten, zeigt Gimbo in den Einstellungen gleich darunter, was neu ist: die Hauptpunkte der neuen Version und die Zahl der Fehlerbehebungen, aus den Release-Notizen auf GitHub

## 4.0.1

- Programm-Updates sind jetzt mit dem Gimbo-Schlüssel signiert. Gimbo installiert ein Update von GitHub nur, wenn die Signatur zur Prüfsumme passt; ein übernommenes GitHub-Konto allein kann so kein falsches Update verteilen. Das Update auf 4.0.1 selbst läuft noch ohne diese Prüfung

## 4.0.0

- Zehn weitere gründliche Prüfungen: über 100 Fehler behoben, vor allem bei Programm- und ffmpeg-Updates, mehreren PCs, Dauerbetrieb und Umbenennen
- Startet eine neue Version nach dem Update nicht sauber, holt Gimbo die vorherige von selbst zurück
- Ist der GPU-Encoder belegt (etwa durch ein Spiel) oder startet ffmpeg nicht, hält der Lauf an und versucht es später erneut, statt Filme als fehlerhaft zu vermerken
- Keine Verteilung über winget mehr: Gimbo gibt es als Setup und als portable ZIP von GitHub

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-30.svg" alt="30 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Startet eine neue Version kurz nach dem Update fehlerhaft, auch erst beim Laden des Fensters, kommt still die vorherige zurück |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Updates aus einem Netzwerkordner werden erst kopiert und dann geprüft, die neue EXE vor dem Tausch fest auf die Platte geschrieben |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Aktion nach dem Lauf: kein Herunterfahren oder Ruhezustand, solange ein Update lädt; der PC bleibt während der Wartezeit wach |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | ffmpeg-Update: lässt sich die neue Fassung nicht starten, läuft die bisherige weiter; eine Rücknahme wird nicht still wieder eingespielt |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Downloads warten nicht mehr bis zu 30 Minuten auf eine Antwort und erkennen einen abgebrochenen Download ohne Längenangabe |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Autostart setzt den Schalter im Task-Manager zurück, ein leeres Rechtsklickmenü wird entfernt, das Setup räumt auch auf, wenn die EXE nicht startet |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Explorer-Aufträge werden nicht während des Beendens abgeholt, der Hinweis auf Administratorrechte kommt nur einmal |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Bricht das Video einer neuen Datei vorzeitig ab, während der Ton bis zum Ende läuft, wird sie verworfen und das Original bleibt |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ist der GPU-Encoder belegt (Spiel, OBS) oder der Treiber gestört, hält der Lauf an und versucht es später, statt die Sammlung als fehlerhaft zu vermerken |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Startet ffmpeg nicht, meldet der Dauerbetrieb einen Fehlschlag und versucht es mit Abstand erneut, statt „beendet“ zu zeigen |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Reparieren und Nachbessern überschreiben nie eine Datei, die ein anderes Programm zwischendurch neu geschrieben hat |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Prüflauf: kaputte Dateien gelten nicht mehr als Netzwerkfehler, NAS-Papierkorb und Schnappschüsse werden übersprungen |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Problemliste ohne Gespensterfehler nach einem Profilwechsel, verwaiste Vermerke blockieren nichts mehr |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Alte Datenraten-Angaben anderer Programme in MKV-Dateien führen nicht mehr zum erneuten Kodieren schon kleiner Dateien |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Reine Ton-MKV (Soundtrack mit Titelbild) gelten nicht mehr als unlesbar, Titelbilder werden ohne Lesen der ganzen Datei übernommen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | SSIM-Probe bei jeder Bildraten-Senkung auf dem Raster der Kodierung, Hänger-Schutz auch bei TS-Dateien |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Alte AVI-Dateien: reines Ton-Umwandeln scheitert nicht mehr an fehlenden Zeitstempeln, gepackte B-Bilder werden entpackt |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Dolby Vision mit SDR-Basis gilt nicht mehr als HDR, die Bildrate wird auch bei TS/ASF ohne Durchschnittswert erkannt |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Ein kurz belegter Grafikchip schaltet AV1 und 10 Bit nicht mehr für Minuten ab |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Testlauf: Vergleichsausschnitt auch mit Blu-ray-/DVD-Ton und bei MP4 mit Titelbild, Dolby Vision mit zu altem ffmpeg wird klar übersprungen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Profile: unsinnige Werte aus Import oder Tippfehlern (x265-Voreinstellung, Tonrate, SSIM-Grenzen, Qualitätsausgleich) werden begrenzt |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Schlafzeit des PCs zählt nicht mehr als Kodierzeit, die Hänger-Erkennung übersteht ein Zurückstellen der Uhr |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Sperren: die Freigabe löscht nie die Sperre eines neuen Besitzers, eine gescheiterte Übernahme legt den Ordner zurück |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Warteschlange: kein Austragen bei einem NAS-Aussetzer, nur Erledigtes deckt einen Eintrag ab, keine Sperre ohne Besitzer |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Gemeinsame Ablage: Löschen und Neuschreiben bei ausgeschaltetem „Daten teilen“ werden vorgemerkt, Prüfvermerke angeglichen |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Andere PCs sehen die ffmpeg-Version, mit der ein PC wirklich arbeitet |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Serien: Release-Angaben in Klammern sind kein Folgentitel, Extras keine Specials, Teil 1/2 wird auch hinter 1x02 erkannt |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Filmnamen: Ton, Gruppe und Kennungen hinter der Qualität sind keine Fassung, Klammern im Titel bleiben, ANSI-.nfo werden richtig gelesen |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Sprachcodes mit Region („de-DE“) werden erkannt, passende Untertitel bleiben erhalten |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Konvertieren: zuverlässigere Hänger-Erkennung, die ffmpeg-Seite friert nicht mehr ein |

</details>

## 3.2.8

- Acht weitere gründliche Prüfungen: rund 140 Fehler behoben, vor allem bei mehreren PCs, Programm-Updates, Dauerbetrieb und Umbenennen
- Ordner-Verknüpfungen (Junctions) führen nicht mehr zu doppelt kodierten Filmen oder endloser Suche

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-27.svg" alt="27 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ordner-Verknüpfungen (Junctions), die in die Sammlung zurückführen, werden nicht mehr betreten: keine doppelt kodierten Filme und keine endlose Suche. Eine als Unterordner eingehängte zweite Platte wird weiter durchsucht |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Versteckte macOS-Begleitdateien („._Film.mkv“) gelten nicht mehr als kaputte Videos |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Prüfen und Nachbessern nehmen auch die kleinere von zwei gleichnamigen Dateien (Film.mkv und Film.mp4) mit |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Problemliste: gesperrte Dateien verschwinden nicht mehr, wenn daneben eine kleinere gleichnamige Datei liegt |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ausnahmeliste gilt nur für dieselbe Quellgröße: eine von Radarr/Sonarr ersetzte Quelle wird neu versucht |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Duplikate: eine andere Untertitelsprache verhindert das Löschen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Eine kaputte neue Datei, an der ffprobe jedes Mal hängt, wird nicht mehr endlos neu kodiert |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Hänger-Wächter: Ruhezustand, NAS-Aussetzer und langes Vorspulen gelten nicht mehr als Hänger |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Nach einem Upgrade der Quelle (z. B. 1080p auf 2160p) wird die alte, kleinere Ausgabe neu kodiert |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Dolby Vision Profil 7 und HDR10+ werden richtig erkannt |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Eine auffällige SSIM ersetzt keine vorhandene Datei mehr; HEVC-Level berücksichtigt die Datenrate |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Gemeinsame Ablage: Rücksicherung nach dem Neuanlegen holt keine gelöschten Vermerke mehr zurück und stellt auch Prüfvermerke wieder her |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Statistik: ein Lesefehler nach dem Zurücksetzen überschreibt keine neuen Protokolle mehr; PCs mit nachgehender Uhr zählen mit |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Abgleich nach Netzaussetzern berücksichtigt abweichende NAS-Uhren |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Ein abgebrochener Umzug der Daten kürzt keine Vermerke und verdoppelt keine Protokolle mehr |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Reste übernommener Sperren werden aus den Medienordnern geräumt |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Statusanzeige anderer PCs: gleiche Rechnernamen, umbenannte PCs und abweichende Uhren |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Rechtsklick-Aufträge warten nicht mehr auf das Zeitfenster des Dauerbetriebs |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Programm-Update: Tausch mit Wiederholung und Rücknahme, eine gescheiterte Version wird nicht erneut automatisch installiert, das Profil des laufenden Dauerbetriebs bleibt |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Nach dem Lauf: die zuletzt gewählte Aktion gilt, ein Fehlschlag wird gemeldet |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Explorer-Rechtsklick während Gimbo beendet wird geht nicht mehr verloren |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Ordnerfehler beim Prüfen und Nachbessern erscheinen als Meldung statt als allgemeiner Fehler |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Protokolle werden im Dauerbetrieb stündlich aufgeräumt, nicht nur beim Start |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Editionen vor dem Jahr („Film Extended Cut (2010)“) bleiben Edition statt Teil des Titels |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Titel mit Wörtern wie „Web“, „Complete“ oder „Extended“ werden nicht mehr abgeschnitten; Sprachangaben in Klammern fallen weg |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Doppelfolgen im Stil „S01E01-S01E02“ werden erkannt; Rückgängig meldet fehlende Videos |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Zielnamen gelten für die ganze Sitzung, auch nach „Fertige entfernen“ |

</details>

## 3.2.7

- Zweite gründliche Prüfung: Fehler beim Prüflauf, Kodieren, in der Warteschlange, beim Umbenennen und beim Herunterfahren nach dem Lauf behoben
- Dateien mit zwei Videospuren verlieren keine Spur mehr

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-15.svg" alt="15 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Prüflauf: stand „network“ im Pfad (z. B. „The Social Network“ oder ein NAS namens NetworkStorage), wurde eine kaputte Datei nie als DEFEKT erkannt |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Eine liegen gebliebene .part.mkv eines abgebrochenen Laufs blieb für immer liegen, wenn die Datei danach übersprungen wurde, und Umbenennen und Reparieren hielten sie für „wird gerade kodiert“ |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Eine Datei aus der Warteschlange wurde vergessen, wenn der Fehler nicht an ihr lag (NAS hing, Ziel nicht beschreibbar) |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Für übersprungene Serien blieben leere Ordner im Ziel zurück |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Durchsuchen großer Sammlungen auf dem NAS ist schneller (kein zusätzlicher Zugriff je Datei) |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Eine zweite Videospur (z. B. zweiter Blickwinkel) ging beim Kodieren still verloren; solche Dateien werden jetzt übersprungen, beim reinen Ton-Umbau kommt die Spur mit |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | DTS-HD HRA galt als verlustfrei und folgte dem falschen Schalter |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Kino-Breitbild (z. B. 2048x858) bekam die Qualitätsstufe für 4K statt für 1080p |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Datenspuren wie Zeitcode oder GPS fielen ohne Hinweis weg |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Bei verketteten Umbenennungen (E03 → E04, E02 → E03) fiel eine Folge aus der Warteschlange |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Eine beschädigte Statusdatei eines anderen PCs zeigte alle paar Sekunden ein Fehlerfenster |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | War ein Ordner beim ersten Lesen kurz nicht erreichbar, wanderten Untertitel und .nfo aller Folgen darin nicht mit |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Dateien, die sich nicht umwandeln lassen, belegten einen Namen, sodass eine andere unnötig „(2)“ bekam |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | „Danach: Nichts“ im Menü des Infobereichs stoppte ein bereits angekündigtes Herunterfahren nicht mehr |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | „Nein“ beim Wiederherstellen ließ eine früher bereitgelegte Sicherung liegen, die beim nächsten Start doch übernommen wurde |

</details>

## 3.2.6

- Gründliche Prüfung des ganzen Programms: Fehler beim Nachbessern, Prüfen, Reparieren, Konvertieren, Umbenennen und Wiederherstellen behoben
- Umbenennen großer Ordner auf dem NAS ist deutlich schneller

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-11.svg" alt="11 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Nachbessern machte eine nie geprüfte Zieldatei (z. B. abgeschnitten oder zu groß) zu „erfüllt die Vorgaben“, sodass sie nie neu kodiert wurde |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Prüflauf: war das NAS kurz weg oder die Datei von einem anderen Programm gesperrt, galt eine gesunde Datei als DEFEKT und wurde eventuell nach _Defekt verschoben |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Reparieren ersetzte das Original, obwohl die Dekodierprüfung hing oder nicht startete |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Wurde nur die zweite von zwei gleichnamigen Dateien neu gestartet, meldete sie „Gibt es schon“ mit der Datei der ersten und wurde nie umgewandelt |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Seltene Videoformate (.divx, .vob, .mts …) wurden nicht als Video erkannt: Untertitel wanderten zum falschen Video, und zwei Videos konnten denselben Namen bekommen |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Rückgängig übersprang ein inzwischen anders benanntes Video ohne Hinweis und benannte nur dessen Begleitdateien zurück |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Nach einem Vorlagenwechsel ließ sich eine als sicher markierte Zeile manchmal nicht anhaken |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Große Ordner (z. B. 2000 Folgen auf dem NAS) wurden für jede Datei komplett neu gelesen; jetzt einmal je Ordner |
| <picture><img src="https://img.shields.io/badge/Ablage_je_Ziel-0EA5E9?style=flat-square" alt="Ablage je Ziel"></picture> | Ein Absturz beim Schreiben konnte Kennung oder Zuordnung der Ablage leeren und alte Vermerke zurückbringen |
| <picture><img src="https://img.shields.io/badge/Setup_und_Programm-D946EF?style=flat-square" alt="Setup und Programm"></picture> | Wiederherstellen: startete Gimbo neu, während die Rückfrage noch offen war (z. B. Auto-Update), wurden die Einstellungen ohne Zustimmung ersetzt |
| <picture><img src="https://img.shields.io/badge/Setup_und_Programm-D946EF?style=flat-square" alt="Setup und Programm"></picture> | Ein Programm-Update von GitHub wurde auch ohne Prüfsumme installiert |

</details>

## 3.2.5

- Helles Design mit mehr Kontrast: grauer Seitengrund mit weißen Karten, sichtbare Rahmen, Trennlinien und Knopfumrisse, dunklere Nebentexte

## 3.2.4

- Einstellungen sichern und wiederherstellen: alle Einstellungen und Profile in einer Datei (Einstellungen → Daten und Info); beim Wiederherstellen startet Gimbo neu, der alte Stand bleibt als Sicherung erhalten

## 3.2.3

- Scrollen ohne Springen: Listen und Seiten scrollen gleichmäßig, ein Klick verschiebt die Seite nicht mehr
- Umbenennen: Knopf „Aktualisieren“ neben „Ordner …“ und „Dateien …“ (auch F5) liest die gewählten Ordner neu ein

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-4.svg" alt="4 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Lange Listen (Verlauf, Bibliothek, Probleme, Konvertieren, Reparieren, Umbenennen) sprangen beim Scrollen um ganze Zeilen; jetzt scrollen sie gleichmäßig wie die Seiten |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Ein Klick auf ein Feld oder einen Knopf ließ die Seite an eine andere Stelle springen |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Listen und Seiten scrollten je Rastung unterschiedlich weit, auch bei Duplikaten und Lücken |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | „Neu einlesen“ war nur ein unbeschriftetes Symbol neben „Umbenennen“ und wurde übersehen |

</details>

## 3.2.2

- Gründliche Fehlersuche: Netzaussetzer und hängende NAS zählen nicht mehr als Fehlversuch, und frisch angekommene Dateien warten zuverlässig
- Nach einem Update über winget oder das Setup startet Gimbo wieder von selbst, und Deinstallieren lässt eine portable Kopie in Ruhe
- Der Fortschritt im Infobereich stimmt jetzt auch bei Prüflauf, Nachbessern und Testmodus
- Hinweis: Beim ersten Lauf nach dem Update liest Gimbo die Bibliothek einmal neu ein (für die zusätzlichen Spur-Kennzeichen)

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-41.svg" alt="41 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Eine kleine Datei, die gerade erst angekommen ist, gilt jetzt auch ohne erkennbare Schreibsperre (Linux-NAS) als „zu neu“ statt als „zu klein“ |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Zeitvergleiche auf Freigaben richten sich nach der Uhr des Servers: Geht sie vor oder nach, galten Dateien zu früh oder zu lange als „zu neu“ |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ein Zeitstempel weit in der Zukunft hielt eine Datei für immer als „zu neu“ zurück; liegt die Bereitzeit an einem anderen Tag, steht jetzt das Datum dabei |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Entstand gerade eine größere Fassung desselben Films, ging das Ziel an die kleinere; jetzt wartet die ganze Gruppe |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Rechtsklick-Auftrag, dessen Quelle sich beim Kodieren noch änderte, verschwand aus der Warteschlange statt erneut dranzukommen |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Warteschlangen-Lauf: Die Gesamtzahl wuchs erst beim Abholen, der Fortschritt sprang zurück; jetzt zählen alle Folgen eines Ordners sofort |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Eine während des Laufs gelöschte Datei zählte als Fehler und in der Statistik; jetzt wird sie still übersprungen |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Mit mehreren Plätzen beendeten sich freie Plätze, ein neuer Rechtsklick-Auftrag wartete dann auf einen belegten Platz |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Fehlende Leserechte oder ein zu langer Pfad galten als „wird noch geschrieben“, die Datei kam nie dran |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Rechtsklick auf eine Datei unter einem verbundenen Laufwerk (Z:\) fand das Profil mit dem Netzpfad (\\SERVER) nicht |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Der Hänger-Wächter hielt ffmpeg bei hängendem NAS für lebendig, weil ffmpeg 7 weiter gleiche Fortschrittszeilen schreibt |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Ein Hänger beim Kodieren zählte als Fehlversuch und startete mit GPU-Kette die ganze Datei ohne GPU neu |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Netzaussetzer („Invalid argument“) und Schreibfehler im Ziel zählten als Fehlversuch der Datei |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Nur-Ton-Umbau wurde verworfen, wenn schon das Original Bildfehler hatte (z. B. DVB-Aufnahme); jetzt wird mit dem Original verglichen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Gesperrte Dateien ließen eine halbfertige .part.mkv im Ziel liegen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Der Frühabbruch rechnete Schriften und Titelbilder mit hoch und brach Anime-Folgen zu Unrecht ab |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | NVIDIA- und Intel-Grafikkarten ohne 10 Bit scheiterten an jeder 10-Bit-Quelle; jetzt wird SDR in 8 Bit kodiert und HDR übersprungen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Videos mit ungerader Breite oder Höhe (z. B. 720×405) brachen beim Kodieren ab |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Kennzeichen wie „Originalton“, „Synchronisation“ oder „Hörfilm“ gingen beim Kodieren verloren |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Titelbilder als BMP oder WebP galten danach als „fehlt“, das Ergebnis wurde verworfen; jetzt werden sie als PNG übernommen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Bildratengrenze bei NTSC-Quellen: 59,94 fps wurde zu 30 statt 29,97 fps (Ruckler) |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Videos mit ungerader Breite oder Höhe brachen beim Konvertieren ab |
| <picture><img src="https://img.shields.io/badge/Ablage_je_Ziel-0EA5E9?style=flat-square" alt="Ablage je Ziel"></picture> | Legte der erste Lauf den Zielordner erst an, nutzte er kurz die gemeinsame Ablage und wechselte dann mitten im Lauf |
| <picture><img src="https://img.shields.io/badge/Ablage_je_Ziel-0EA5E9?style=flat-square" alt="Ablage je Ziel"></picture> | Gleichzeitige Zugriffe konnten eine sichere Zuordnung der Ablage durch eine unsichere ersetzen |
| <picture><img src="https://img.shields.io/badge/Ablage_je_Ziel-0EA5E9?style=flat-square" alt="Ablage je Ziel"></picture> | Eine leere Kennungsdatei (Abbruch beim Anlegen) heilte nie; jetzt wird sie nach 5 Minuten neu angelegt |
| <picture><img src="https://img.shields.io/badge/Ablage_je_Ziel-0EA5E9?style=flat-square" alt="Ablage je Ziel"></picture> | Bei schreibgeschützter Quelle teilten sich alle Ziele dieselbe lokale Ablage |
| <picture><img src="https://img.shields.io/badge/Ablage_je_Ziel-0EA5E9?style=flat-square" alt="Ablage je Ziel"></picture> | Umbenennen verschob Merkliste, Fehlversuche und Prüfvermerke nur in der Ablage eines Ziels |
| <picture><img src="https://img.shields.io/badge/Ablage_je_Ziel-0EA5E9?style=flat-square" alt="Ablage je Ziel"></picture> | Daten teilen ein- oder ausgeschaltet: Ein Ziel landete im lokalen Ordner eines anderen |
| <picture><img src="https://img.shields.io/badge/Ablage_je_Ziel-0EA5E9?style=flat-square" alt="Ablage je Ziel"></picture> | Wurde die versteckte Kennung .gimbo im Ziel gelöscht, bekam das Ziel eine neue Ablage und die alte blieb verwaist |
| <picture><img src="https://img.shields.io/badge/Ablage_je_Ziel-0EA5E9?style=flat-square" alt="Ablage je Ziel"></picture> | Die einmalige Übernahme der Vermerke wiederholte sich bei Netzfehlern oder einer einzelnen nicht kopierbaren Datei bei jedem Lauf |
| <picture><img src="https://img.shields.io/badge/Infobereich_und_Startseite-F59E0B?style=flat-square" alt="Infobereich und Startseite"></picture> | Prüflauf, Nachbessern und Testmodus zeigten im Ring 0 % |
| <picture><img src="https://img.shields.io/badge/Infobereich_und_Startseite-F59E0B?style=flat-square" alt="Infobereich und Startseite"></picture> | Eine abgebrochene Datei zählte als erledigt |
| <picture><img src="https://img.shields.io/badge/Infobereich_und_Startseite-F59E0B?style=flat-square" alt="Infobereich und Startseite"></picture> | Die Restzeit zählte Wartezeiten (Zeitfenster, NAS) mit, eine einzeln angehaltene Datei zeigte weiter „Kodieren“ |
| <picture><img src="https://img.shields.io/badge/Infobereich_und_Startseite-F59E0B?style=flat-square" alt="Infobereich und Startseite"></picture> | Ein Lauf, der nicht starten konnte, meldete nichts und die Karte zeigte „Bereit“ mit altem Text |
| <picture><img src="https://img.shields.io/badge/Infobereich_und_Startseite-F59E0B?style=flat-square" alt="Infobereich und Startseite"></picture> | Menü am Infobereich ohne „Wartet“; beim Start standen noch Zahlen und Profil des vorigen Laufs |
| <picture><img src="https://img.shields.io/badge/Infobereich_und_Startseite-F59E0B?style=flat-square" alt="Infobereich und Startseite"></picture> | Die Startseite rundete 99,5 % auf „100 %“ |
| <picture><img src="https://img.shields.io/badge/Infobereich_und_Startseite-F59E0B?style=flat-square" alt="Infobereich und Startseite"></picture> | Dauerbetrieb während des Wartens ausgeschaltet: doppelte Fertig-Meldung, die Aktion nach dem Lauf startete trotzdem |
| <picture><img src="https://img.shields.io/badge/Setup_und_Programm-D946EF?style=flat-square" alt="Setup und Programm"></picture> | Deinstallieren beendete auch eine portable Kopie von Gimbo; jetzt nur noch die installierte, und zwar sauber (gespeichert) |
| <picture><img src="https://img.shields.io/badge/Setup_und_Programm-D946EF?style=flat-square" alt="Setup und Programm"></picture> | Nach winget upgrade oder einem stillen Setup startete Gimbo nicht wieder |
| <picture><img src="https://img.shields.io/badge/Setup_und_Programm-D946EF?style=flat-square" alt="Setup und Programm"></picture> | Umstieg von portabel auf Setup: Autostart und Rechtsklickmenü zeigten weiter auf die portable EXE |
| <picture><img src="https://img.shields.io/badge/Setup_und_Programm-D946EF?style=flat-square" alt="Setup und Programm"></picture> | Deinstallieren ließ die Anmeldung für Benachrichtigungen und Reste von Updates zurück |

</details>

## 3.2.1

- Frisch kopierte Filme werden nicht mehr als „zu klein“ ausgelassen, und der Fortschritt im Infobereich zählt die laufende Datei mit

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-2.svg" alt="2 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ein Film, der beim Start gerade erst auf die Freigabe kopiert oder entpackt wurde, galt als „zu klein“ und blieb liegen. Jetzt zählt er als „zu neu“ und kommt beim nächsten Lauf dran |
| <picture><img src="https://img.shields.io/badge/Infobereich-F59E0B?style=flat-square" alt="Infobereich"></picture> | Karte und Menü am Infobereich zählten nur fertige Dateien: Bei einer einzelnen Datei blieb der Fortschritt bis zum Schluss bei 0 %. Jetzt zählt die laufende Datei mit, auch im Ring auf der Startseite |

</details>

## 3.2.0

- Neues App-Icon: eigene Farbe und großes Motiv, in Taskleiste und Infobereich klar zu unterscheiden
- Mehrere Profile mit derselben Quelle, aber verschiedenen Zielordnern haben jetzt je eine eigene Ablage: Fehlversuche, Warteschlange, Prüfvermerke und Statistik des einen Ziels gelten nicht mehr für das andere. Dafür liegt im Zielordner ein kleiner versteckter Ordner `.gimbo` mit einer Kennung, an der jeder PC das Ziel erkennt

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-1.svg" alt="1 Fehlerbehebung – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Mehrere Dateien gleichzeitig per Rechtsklick übergeben: Sie kamen manchmal in anderer Reihenfolge an als ausgewählt |

</details>

## 3.1.0

- Neu als Setup und Hauptdownload: installiert für den angemeldeten Benutzer ohne Administratorrechte, mit Startmenü-Eintrag und Deinstallation unter „Apps“ (entfernt auch Autostart und Explorer-Menü, Einstellungen und Statistik bleiben). Die portable ZIP gibt es weiterhin, `winget install Hiarni.GimboConverter` installiert künftig das Setup

## 3.0.6

- Gründliche Fehlersuche: Umbenennen hält die Liste nach dem Umbenennen aktuell und ordnet Begleitdateien auch in Ordnern mit mehreren Serien richtig zu. Automatische Updates laufen im Dauerbetrieb ohne Hänger durch, und mehrere PCs verlieren bei Netzaussetzern keine Vermerke und keine Statistik mehr

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-53.svg" alt="53 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | „Überspringen“ wirkte in der zweiten Runde eines Warteschlangen-Laufs nicht |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Prüflauf und Nachbessern: Die Kennzahlkarten hießen „komprimiert“ und „bereits vorhanden“; jetzt stehen dort „in Ordnung“, „nachgebessert“, „würde ändern“ usw. |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | „Gegen 21:40 Uhr“ blieb in der Pause stehen und stimmte danach nicht mehr |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Dauerbetrieb: Der Nachtest eines geänderten Encoders ließ sich nicht abbrechen |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Dauerbetrieb: Nach dem Umbenennen des Profils kamen weitere Änderungen am Profil nicht mehr im Lauf an |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Abbrechen und Überspringen ließen das Fenster bei langsamem Netzlaufwerk kurz hängen |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Die automatische Pause rechnete in Ortszeit und verschob sich bei der Zeitumstellung um eine Stunde |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Die Platzprognose zog auch ersetzte Dateien als schon geschrieben ab, die Warnung „Speicherplatz wird knapp“ blieb dann aus |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | „Kodieren“ an einer Gruppe nach der Analyse eines Ordners außerhalb der Profile endete mit einem Fehler; jetzt gehen die offenen Dateien an Konvertieren |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Die Prognose der Statistik verwendete auch die Analyse eines Unterordners oder fremden Ordners |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Den Quellordner des Profils selbst gewählt: Die Analyse galt als Teilanalyse, ohne Platzvorschau |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Probleme: Fand ein Filter nichts, stand dort „Keine Probleme“, obwohl es andere gab |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Englische Oberfläche: Probleme, Statistik und Einstellungen zeigten deutsche Datumsformate |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Statistik: Die Punkte der Summenkurve trugen bei langen Zeiträumen das Datum vom Anfang ihres Abschnitts statt vom Ende |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Prüf-Dekodierung, SSIM-Messung und Zielqualitäts-Proben hatten keinen Wächter gegen ein hängendes ffmpeg |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Eine unlesbare Quelle mit vorhandener Zieldatei wurde je Lauf bis zu elfmal versucht und nie vermerkt |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | AAC-LATM mit 4 Kanälen (DVB-T2) wurde als 4.0 statt wie angezeigt als 5.1 kodiert |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Zu niedrige Datenrate mit „Dann nur den Ton umwandeln“: Überzählige Tonspuren wurden nicht entfernt, die Datei wurde übersprungen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Umgewandelte Tonspuren behielten veraltete Statistik-Angaben der Quelle (z. B. eine falsche Bildzahl) |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Im Netzaussetzer gelöschte Vermerke (etwa „Zurücksetzen“ unter Probleme) kamen nach dem Abgleich zurück |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Ein Fehlversuch im Netzaussetzer zählte nicht, wenn die Uhr des NAS vorging |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Statistik im Netzaussetzer zurückgesetzt: Die danach geschriebenen Datensätze gingen beim Abgleich verloren |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Zwei PCs konnten gleichzeitig dieselbe verwaiste Sperre übernehmen und dieselbe Datei kodieren |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Eine neue Analyse mit geänderter Quelle leitete die Vermerke eines laufenden Laufs in eine andere Ablage um |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Mischbetrieb mit alten Versionen ohne gemeinsame Ablage: Später angehängte Statistik ging verloren |
| <picture><img src="https://img.shields.io/badge/Umbenennen-8B5CF6?style=flat-square" alt="Umbenennen"></picture> | Die Schalter für nfo-Dateien und Zieldateien sowie der Serienfilter wirkten erst nach einer neuen Analyse |
| <picture><img src="https://img.shields.io/badge/Umbenennen-8B5CF6?style=flat-square" alt="Umbenennen"></picture> | Nach dem Umbenennen oder Rückgängigmachen einzelner Dateien zeigte die Liste noch die alten Namen |
| <picture><img src="https://img.shields.io/badge/Umbenennen-8B5CF6?style=flat-square" alt="Umbenennen"></picture> | Eine liegengebliebene Begleitdatei, deren neuer Name schon belegt ist, ließ die Folge als Änderung erscheinen, obwohl nichts passierte; jetzt steht ein Hinweis da |
| <picture><img src="https://img.shields.io/badge/Umbenennen-8B5CF6?style=flat-square" alt="Umbenennen"></picture> | Rückgängig machen über mehrere Profile zog die Vermerke nur im ersten Profil mit |
| <picture><img src="https://img.shields.io/badge/Umbenennen-8B5CF6?style=flat-square" alt="Umbenennen"></picture> | In Ordnern mit mehreren Serien konnten liegengebliebene Begleitdateien der falschen Serie zugeordnet werden |
| <picture><img src="https://img.shields.io/badge/Umbenennen-8B5CF6?style=flat-square" alt="Umbenennen"></picture> | Ein Jahr direkt nach der Folgenkennung („S01E01.2019.1080p“) wurde zum Folgentitel |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Rechtsklick „Konvertieren“ und „Reparieren“ wechselten erst nach dem Einlesen aller Dateien auf die Seite |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Als „nicht lesbar“ markierte Dateien ließen sich nicht erneut hinzufügen; jetzt werden sie neu eingelesen |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Reste abgebrochener Umwandlungen (.gimbo-tmp) blieben im Zielordner liegen |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Reparieren von MP4: Der erste Untertitel wurde ungewollt zum Standard-Untertitel |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Reparieren hatte keinen Wächter gegen ein hängendes ffmpeg |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Prüflauf und Testmodus liefen nicht mit der eingestellten ffmpeg-Priorität |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Nachbessern nahm in einzelnen Fällen Dateien aus den Arbeitsordnern des Programms |
| <picture><img src="https://img.shields.io/badge/Konvertieren-14B8A6?style=flat-square" alt="Konvertieren"></picture> | Bildvergleich: Der Regler reichte bis hinter das Ende des Ausschnitts, dort gab es kein Bild |
| <picture><img src="https://img.shields.io/badge/Profile-EC4899?style=flat-square" alt="Profile"></picture> | Qualität, QP, AQ-Stärke und Lookahead nahmen eingetippte Werte außerhalb des gültigen Bereichs an, ffmpeg scheiterte dann an jeder Datei |
| <picture><img src="https://img.shields.io/badge/Profile-EC4899?style=flat-square" alt="Profile"></picture> | „Neu aus Vorlage“ verwarf eine gerade getippte, noch nicht übernommene Eingabe |
| <picture><img src="https://img.shields.io/badge/Profile-EC4899?style=flat-square" alt="Profile"></picture> | Dateitypen als „*.mkv“ oder ein leeres Feld ließen die Bibliothek still leer bleiben |
| <picture><img src="https://img.shields.io/badge/Profile-EC4899?style=flat-square" alt="Profile"></picture> | Englische Oberfläche: Neue Profile hießen „Prozessor“ oder „Neues Profil“ |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Automatisches Update im Dauerbetrieb blieb an der Rückfrage „Wirklich beenden?“ hängen |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Wurde ein Lauf beim Beenden oder für ein Update abgebrochen, konnte trotzdem die Aktion nach dem Lauf (etwa Energiesparen) starten |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | „Jetzt aktualisieren“ in der Benachrichtigung tat nach einem Neustart von Gimbo nichts |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Das Vorbereiten eines Updates ließ das Fenster kurz einfrieren |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | War der Download fertig, während die Rückfrage zum Beenden offen war, wurde das Update zurückgenommen |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Ein Programm-Update übersah ein gerade laufendes ffmpeg-Update |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Nach einem automatischen Update kam ein minimiertes Fenster versteckt im Infobereich zurück |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Ein zweites automatisches ffmpeg-Update löschte das ffmpeg, mit dem der Dauerbetrieb gerade lief |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | „Ansehen“ bei einem reinen ffmpeg-Update öffnete die Einstellungen statt der ffmpeg-Seite |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Zeitfenster: „24:00“ als Ende wurde abgelehnt |

</details>

## 3.0.5

- Programm-Update ohne Rückfrage am Ende: Nach einem Klick auf „Jetzt aktualisieren“ lädt und prüft Gimbo die neue Version, setzt sie ein und startet von selbst neu, wie Gimbo Defragger und Gimbo Backup. Beginnt während des Ladens eine Arbeit, bleibt alles beim Alten

## 3.0.4

- Gründliche Fehlersuche: Überspringen und Anhalten einzelner Dateien treffen jetzt immer die gemeinte Datei, auch während Wartezeiten und automatischer Pausen. Das Rechtsklickmenü nimmt große Auswahlen vollständig an, die Profile zeigen Änderungen sofort, und Gimbo startet sauber, auch wenn schon eine Kopie mit Administratorrechten läuft

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-26.svg" alt="26 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | „Überspringen“ konnte schon die nächste Datei treffen, wenn sie während der Rückfrage auf demselben Platz nachgerückt war |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | „Überspringen“ wirkte nicht, solange eine Datei auf ein Netzlaufwerk oder das Zeitfenster wartete |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Prüfen und Nachbessern: Eine Datei, die schon ersetzt oder als defekt eingetragen war, galt nach einem späten Klick auf „Überspringen“ als unverändert; jetzt zählt ihr Ergebnis |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Eine übersprungene Datei verschwand aus der Warteschlange, statt beim nächsten Lauf wieder dranzukommen |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | „Anhalten“ für eine Datei, die gerade fertig wurde, hielt stattdessen die nächste Datei auf diesem Platz an |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Fortsetzen an einer einzeln angehaltenen Karte pausierte den ganzen Lauf, wenn sie als einzige noch lief, und tat bei pausiertem Lauf nichts |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Das Ende einer automatischen Pause (Vollbild, Arbeit am PC) setzte auch von Hand angehaltene Dateien fort |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Wurde eine Datei abgebrochen, bevor ffmpeg lief, blieb ihre Karte nach dem Lauf mit weiterlaufender Zeit stehen |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Stoppen und Beenden im Dauerbetrieb ließen das Fenster bis zu zehn Sekunden hängen |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Bei der Umstellung auf Sommer- oder Winterzeit sprangen „Läuft seit“ und die Abstände zwischen den Prüfungen um eine Stunde |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Lief Gimbo schon mit Administratorrechten, endete ein zweiter Start mit „Zugriff verweigert“; jetzt kommt ein verständlicher Hinweis |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | winget-Installation: Scheiterte das Anlegen des Startmenü-Eintrags einmal, wurde es nie wieder versucht |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Konnten die Einstellungen nicht gelesen werden, wurden Autostart und Rechtsklickmenü nach Standardwerten umgestellt |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | „Updates automatisch installieren“ spielte Updates auch ein, wenn die tägliche Suche ausgeschaltet war |
| <picture><img src="https://img.shields.io/badge/Rechtsklickmen%C3%BC-8B5CF6?style=flat-square" alt="Rechtsklickmenü"></picture> | Testkodierung und Bibliothek analysieren nahmen bei mehreren markierten Dateien oder Ordnern stillschweigend nur den ersten; sie stehen jetzt nur bei Einzelauswahl im Menü |
| <picture><img src="https://img.shields.io/badge/Rechtsklickmen%C3%BC-8B5CF6?style=flat-square" alt="Rechtsklickmenü"></picture> | Prüfen und Nachbessern mit vielen markierten Dateien: Es kam nur der letzte Teil der Auswahl an |
| <picture><img src="https://img.shields.io/badge/Rechtsklickmen%C3%BC-8B5CF6?style=flat-square" alt="Rechtsklickmenü"></picture> | Analysieren während einer laufenden Analyse tauschte den Ordner darunter aus; jetzt kommt ein Hinweis |
| <picture><img src="https://img.shields.io/badge/Rechtsklickmen%C3%BC-8B5CF6?style=flat-square" alt="Rechtsklickmenü"></picture> | Das Menü zeigte nach jedem Start auf die gerade gestartete Kopie, etwa eine Testkopie statt der installierten |
| <picture><img src="https://img.shields.io/badge/Rechtsklickmen%C3%BC-8B5CF6?style=flat-square" alt="Rechtsklickmenü"></picture> | Konnte das Menü nicht eingetragen werden, blieb der Schalter in den Einstellungen trotzdem an |
| <picture><img src="https://img.shields.io/badge/Rechtsklickmen%C3%BC-8B5CF6?style=flat-square" alt="Rechtsklickmenü"></picture> | Nachbessern an einem Ordner ohne Videos zeigte keinen Hinweis |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ein Ordner mit Laufwerksbuchstaben galt bei einem Profil mit Netzwerkpfad (oder umgekehrt) als fremder Ordner, ohne Abgleich mit dem Ziel |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | „Alles Offene kodieren“ nach der Analyse eines einzelnen Ordners startete die ganze Bibliothek |
| <picture><img src="https://img.shields.io/badge/Profile-EC4899?style=flat-square" alt="Profile"></picture> | Die Einstellungen zu SSIM und Ziel-SSIM ließen sich auch bei ausgeschalteter Funktion ändern; jetzt sind sie ausgegraut |
| <picture><img src="https://img.shields.io/badge/Profile-EC4899?style=flat-square" alt="Profile"></picture> | Bei NVIDIA und AMD stand unter den Encoder-Einstellungen ein leerer Kasten |
| <picture><img src="https://img.shields.io/badge/Profile-EC4899?style=flat-square" alt="Profile"></picture> | Der Text zur Größen-Grenze änderte sich erst nach einem Profilwechsel |
| <picture><img src="https://img.shields.io/badge/Profile-EC4899?style=flat-square" alt="Profile"></picture> | Die Profilliste zeigte geänderte Qualität und Encoder erst nach einem Profilwechsel |

</details>

## 3.0.3

- Ruhigere Einstellungen: Was zusammengehört, steht in einem gemeinsamen Kasten mit feinen Trennlinien, die Symbole sind schlicht grau statt in bunten Kreisen. Einstellungen, die von der Zeile darüber abhängen, sind eingerückt, so sieht man sofort, was wozu gehört. Gilt für Einstellungen, Profile und ffmpeg; Farbe zeigt nur noch, was etwas bedeutet, etwa Schalter oder ob ffmpeg gefunden wurde

## 3.0.2

- Fenstergröße zurücksetzen: Unter Einstellungen → Start und Fenster stellt „Zurücksetzen“ die ursprüngliche Größe wieder her, mittig auf dem Bildschirm, auf dem das Fenster gerade ist (auch aus maximiert, passend zur Skalierung des Bildschirms). Größe und Lage merkt sich Gimbo wie bisher von selbst

## 3.0.1

- Aufgeräumter auf großen Bildschirmen: Der Inhalt aller Seiten steht in einer mittigen Spalte, die im kleinen Fenster die ganze Breite nutzt und auf Breitbild nur so breit wird, wie es sich gut lesen lässt (Einstellungen schmal, Übersichten und Listen breiter). Kopf, Reiter und Karten schließen bündig ab, Dateien lassen sich weiter überall auf der Seite ablegen

## 3.0.0

- Einzelne Dateien steuern: Jede laufende Datei auf der Startseite hat „Anhalten“ und „Überspringen“. Überspringen bricht nur diese Datei ab, sie bleibt unverändert ohne Fehlvermerk und kommt im nächsten Lauf wieder dran; die Arbeit geht mit der nächsten Datei weiter. Das geht beim Komprimieren, im Prüflauf und beim Nachbessern, Anhalten bei mehreren gleichzeitigen Dateien nur für die eine
- Rechtsklickmenü im Explorer: ein Untermenü „Gimbo Konverter“ an Videodateien und Ordnern mit Komprimieren, Konvertieren, Umbenennen, Reparieren, Prüfen, Nachbessern, Bibliothek analysieren und Testkodierung, jede Funktion in den Einstellungen einzeln wählbar. Mehrere markierte Dateien landen als eine Auswahl im Programm
- Quelle frei wählbar: Die Bibliothek analysiert auf Wunsch nur einen Ordner, etwa eine Serie oder Staffel im Quellordner (mit Abgleich gegen das Ziel), oder einen Ordner außerhalb jedes Profils, dessen Dateien „kodieren“ an Konvertieren übergibt. Der Prüflauf nimmt jetzt auch einen beliebigen Ordner
- Jede laufende Datei zeigt, wie lange sie schon bearbeitet wird („Läuft seit“); die Position im Film heißt jetzt „Stelle“. Unter „Über“ führen Knöpfe zu GitHub, zu den Änderungen und zu den Downloads
- Startseite übersichtlicher: Die laufenden Dateien stehen direkt unter dem Fortschrittsring. Jede Karte zeigt groß den Dateinamen und darunter den Ordner, dazu immer Quelle und Ziel; Datenrate, Ton und Untertitel klappen per Klick auf. Restzeit und erwartete Größe sind hervorgehoben, die übrigen Werte stehen dezent in einer Zeile
- Kürzere Knopfleiste: ein Knopf für Start und Pause, „Stoppen“ als Menü (nach den laufenden Dateien oder sofort), die Profilauswahl nur, solange nichts läuft. Andere PCs und Warteschlange stehen nebeneinander, der Verlauf zeigt bei komprimierten Dateien das Ergebnis („2,5 GB → 1,0 GB · −61 %“) statt noch einmal den Pfad

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-9.svg" alt="9 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Bei mehreren Dateien gleichzeitig stand unter der laufenden Datei eine leere zweite Karte |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | Nach dem Ende aller Dateien blieben die letzten Karten stehen; jetzt verschwinden sie kurz danach und nur der Verlauf bleibt |
| <picture><img src="https://img.shields.io/badge/Startseite-F59E0B?style=flat-square" alt="Startseite"></picture> | „Erwartet“, „Bisher“ und „Rest“ der vorigen Datei standen nach einem Sprung noch da, bis die neue Datei so weit war |
| <picture><img src="https://img.shields.io/badge/Leistung-14B8A6?style=flat-square" alt="Leistung"></picture> | Zwischen zwei Durchläufen im Dauerbetrieb und bei verstecktem Fenster wurde alle paar Sekunden auf dem Netzlaufwerk geschrieben und gelesen; jetzt nur bei Änderungen und als Lebenszeichen einmal pro Minute |
| <picture><img src="https://img.shields.io/badge/Leistung-14B8A6?style=flat-square" alt="Leistung"></picture> | Warteschlange und andere PCs wurden alle paar Sekunden neu aufgebaut, auch wenn sich nichts geändert hatte |
| <picture><img src="https://img.shields.io/badge/Leistung-14B8A6?style=flat-square" alt="Leistung"></picture> | Die Platzprognose las alle zehn Minuten das ganze Statistik-Protokoll aller PCs; jetzt nur, was seit der Analyse dazugekommen ist |
| <picture><img src="https://img.shields.io/badge/Leistung-14B8A6?style=flat-square" alt="Leistung"></picture> | Die Statistik-Seite hielt alle Datensätze auch nach dem Verlassen im Speicher |
| <picture><img src="https://img.shields.io/badge/Leistung-14B8A6?style=flat-square" alt="Leistung"></picture> | Eine stark beschädigte Datei konnte beim Prüfen zig MB Fehlermeldungen von ffmpeg in den Speicher laden; jetzt bleiben Anfang, Ende und die entscheidenden Lese- und Platzfehler |
| <picture><img src="https://img.shields.io/badge/Leistung-14B8A6?style=flat-square" alt="Leistung"></picture> | Der Fortschritt von ffmpeg kommt einmal pro Sekunde statt zweimal, die Oberfläche wird dadurch halb so oft aktualisiert |

</details>

## 2.8.2

- Infobereich: Die Karte mit dem Fortschritt erscheint erst beim Linksklick aufs Symbol, nicht mehr schon beim Darüberfahren, und bleibt offen, bis man daneben klickt. Ein Doppelklick öffnet das Fenster, beim Darüberfahren zeigt Windows nur den kurzen Tooltip mit dem Stand

## 2.8.1

- Über winget installierbar: `winget install Hiarni.GimboConverter` (sobald Microsoft das Paket freigegeben hat), danach `gimbo-converter` starten; beim ersten Start legt Gimbo einen Eintrag im Startmenü an
- Über winget installiert, aktualisiert sich Gimbo auch über winget: „Jetzt aktualisieren“ beendet Gimbo, ruft `winget upgrade` auf und startet danach neu. Eine neue Version, die Microsoft noch prüft, wird nur angekündigt
- Neue Einstellung „Updates automatisch installieren“: Neue Versionen von Gimbo und ffmpeg werden ohne Knopfdruck eingespielt, sobald gerade nichts bearbeitet wird, im Dauerbetrieb in der Pause zwischen zwei Durchläufen. Gimbo startet dafür kurz neu, bleibt dabei im Infobereich und setzt den Dauerbetrieb fort
- Eigenes Symbol im Infobereich, in der Karte, im Hinweisfenster und in den Windows-Benachrichtigungen: das blaue Filmfeld aus der Mitte des App-Icons statt des ganzen Logos. Es ist neben der Uhr gut zu erkennen und nicht mit anderen Gimbo-Programmen zu verwechseln

## 2.7.0

- Einzelne Dateien wählen: „Vorziehen“ nimmt Ordner oder Dateien, Nachbessern und Prüflauf arbeiten auch mit ausgewählten Dateien, ffmpeg lässt sich direkt über die ffmpeg.exe wählen
- Helles und dunkles Design überarbeitet: alle Texte gut lesbar (Kontrast nach WCAG), Hinweisbänder passend zum Design, ein Wechsel greift sofort überall

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-16.svg" alt="16 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Infobereich-0EA5E9?style=flat-square" alt="Infobereich"></picture> | Scheitert das Anlegen des Symbols beim Windows-Start oder startet der Explorer neu, kommt das Symbol wieder; ohne Symbol versteckt sich das Fenster nicht mehr |
| <picture><img src="https://img.shields.io/badge/Infobereich-0EA5E9?style=flat-square" alt="Infobereich"></picture> | „Öffnen“ in einer Benachrichtigung zeigt das Fenster auch bei beendetem Programm, statt es gleich wieder zu verstecken |
| <picture><img src="https://img.shields.io/badge/Infobereich-0EA5E9?style=flat-square" alt="Infobereich"></picture> | Karte und Hinweisfenster überdecken bei automatisch ausgeblendeter Taskleiste nicht mehr Taskleiste und Symbol |
| <picture><img src="https://img.shields.io/badge/Infobereich-0EA5E9?style=flat-square" alt="Infobereich"></picture> | Die Restzeit auf der Karte zählt Pausen und frühere Durchläufe im Dauerbetrieb nicht mehr mit |
| <picture><img src="https://img.shields.io/badge/Infobereich-0EA5E9?style=flat-square" alt="Infobereich"></picture> | Benachrichtigungen fallen nach einem einzelnen Fehler nicht mehr bis zum Neustart weg, und ältere Hinweise werden im Infocenter nicht mehr ersetzt |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Eine vorgezogene, gerade erst fertige Datei kommt dran, sobald sie fertig geschrieben ist, statt still liegen zu bleiben |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Vorgezogene Einträge ziehen beim Umbenennen mit, verschwundene Einträge werden gemeldet |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ordnernamen mit Punkt am Ende führen nicht mehr dazu, dass eine andere Datei bearbeitet wird |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ein Laufwerk als Quelle (z. B. M:\) wird beim Vorziehen und in den Zielpfaden richtig behandelt |
| <picture><img src="https://img.shields.io/badge/Werkzeuge-EF4444?style=flat-square" alt="Werkzeuge"></picture> | Prüflauf und Nachbessern bearbeiten keine Dateien aus Arbeitsordnern wie _Test oder .gimbo und verschieben sie nicht |
| <picture><img src="https://img.shields.io/badge/Werkzeuge-EF4444?style=flat-square" alt="Werkzeuge"></picture> | Gezielt gewählte Dateien werden im Prüflauf immer neu geprüft |
| <picture><img src="https://img.shields.io/badge/Werkzeuge-EF4444?style=flat-square" alt="Werkzeuge"></picture> | Der Prüflauf meldet Dateien, die gerade noch kopiert werden, nicht mehr als defekt |
| <picture><img src="https://img.shields.io/badge/Werkzeuge-EF4444?style=flat-square" alt="Werkzeuge"></picture> | Prüflauf und Nachbessern bleiben bei hängendem ffmpeg nicht mehr ewig stehen |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Nach einem Wechsel zwischen hell und dunkel waren manche Texte unsichtbar oder behielten alte Farben |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Diagramme hielten alte Seiten im Speicher fest, bei langem Betrieb wuchs der Speicherbedarf |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Kennzahlkarten konnten in seltenen Fällen auf Höhe 0 schrumpfen |

</details>

## 2.6.0

- Neue Optik: Start, Statistik und Bibliothek mit Diagrammen, Fortschrittsring und farbigen Kennzahlen, alle Seiten mit einheitlichen Köpfen, Karten und farbigen Chips
- Infobereich: Beim Darüberfahren zeigt eine Karte Fortschritt, Restzeit und laufende Dateien, das Rechtsklick-Menü kann jetzt Pause bei PC-Nutzung, „Danach“, Profilwechsel und Ordner öffnen
- Hinweise kommen als Windows-Benachrichtigung, nach dem Lauf mit farbigem Ergebnisbalken und den Knöpfen „Öffnen“ und „Zielordner“
- Eindeutige Symbole: gleiche Aktion, gleiches Symbol, jeder Symbol-Knopf erklärt sich per Tooltip
- Ohne laufenden Lauf begrüßt die Startseite mit der Gesamtersparnis, Konvertieren und Reparieren haben Auswahlkarten und eine Fläche zum Hineinziehen

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-5.svg" alt="5 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Konvertieren und Reparieren stürzen nach mehrmaligem Seitenwechsel nicht mehr ab (gekoppelte Auswahlknöpfe schalteten sich endlos um) |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Die ffmpeg-Seite zeigt kein grünes Häkchen mehr, wenn ffmpeg gar nicht geladen ist |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Unterstriche in Knopftexten von Rückfragen werden nicht mehr verschluckt |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Werkzeuge und Reparieren haben in der Navigation eindeutige Symbole, Abbrechen und Aktualisieren überall dasselbe |
| <picture><img src="https://img.shields.io/badge/Infobereich-0EA5E9?style=flat-square" alt="Infobereich"></picture> | Lange Dateinamen im Infobereich werden nicht mehr mitten im Wort abgeschnitten, sondern lesbar gekürzt |

</details>

## 2.5.2

- Umbenennen erkennt Serienfolgen im Modus Filme (und Filme im Modus Serien) und bietet den Wechsel an. Fassungen wie Extended oder Director's Cut bleiben im Namen erhalten
- Rückfragen erscheinen in der Sprache und im Design des Programms, das helle Design ist überall gut lesbar
- Mehrere PCs: Ein kurzer Ausfall des Ziels oder der gemeinsamen Ablage kostet keine Sperren, Vermerke oder Statistik mehr

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-35.svg" alt="35 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Quellen im Vollbereich (yuvj420p, z. B. von Kameras und Handys) werden nicht mehr nach dem Kodieren verworfen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Titelbilder bleiben beim Komprimieren und Konvertieren erhalten, in MKV als Anhang |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Die Qualitätsmessung (SSIM) stimmt jetzt auch bei MP4 mit 23,976 Bildern pro Sekunde und bei TS-Aufnahmen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Die Zielqualitätssuche nimmt bei TS-Aufnahmen genau den gewünschten Ausschnitt |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Hängt ffmpeg ohne Fortschritt, wird es nach 15 Minuten beendet und die Datei erneut ohne Grafikkarte versucht |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Eine nicht erkannte Spur der Quelle wird angezeigt statt still wegzufallen |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Eine gerade noch kopierte Datei gilt als „zu neu“ statt als Fehlversuch |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Schreibgeschützte Zieldateien werden ersetzt; schreibgeschützte Originale meldet Reparieren vorab, statt umsonst zu rechnen |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Begleitdateien wie .mka, .mks, .edl und Kodi-Bilder (Film-poster.jpg usw.) werden mitkopiert |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Warteschlangen-Einträge mit Pfaden außerhalb der Quelle werden abgelehnt, nichts wird an falscher Stelle geschrieben |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ein Ziel im Quellordner wird auch erkannt, wenn einmal über Laufwerksbuchstaben und einmal über den Netzwerkpfad zugegriffen wird |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Fällt das Ziel kurz aus, gilt die Datei nicht mehr als „von anderem PC übernommen“ und die Sperre bleibt nicht liegen |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Vermerke und Statistik gehen nicht mehr verloren, wenn die gemeinsame Ablage beim Schreiben wegfällt |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Ändert sich das Profil während eines Laufs, bleibt die Ablage des laufenden Laufs gleich |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Serienfolgen im Modus Filme werden nie zum Filmnamen umbenannt; ein Hinweis bietet den Wechsel des Modus an |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Fassungen nach dem Jahr (Extended, Director's Cut, 3D, Open Matte usw.) bleiben erhalten, auch aus dem Ordnernamen |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | „Part 1“ wird nicht mehr zu „CD1“, „Doctor Who (2005) (2005)“ und „S01E04 - – Titel“ entstehen nicht mehr |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Samples und Trailer werden im Modus Serien nicht umbenannt, „&“- und „+“-Doppelfolgen werden erkannt |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Weichen Ordner- und Dateijahr ab oder mischt ein Ordner mehrere Serien, steht der Eintrag auf „prüfen“ |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Ein belegter Name einer Begleitdatei fällt schon in der Analyse auf; Rückgängig verschiebt nur innerhalb der Ordner des Laufs |
| <picture><img src="https://img.shields.io/badge/Konvertieren-8B5CF6?style=flat-square" alt="Konvertieren"></picture> | Liegen Film.mkv und Film.mp4 nebeneinander, bekommt die Ausgabe einen eigenen Namen statt „gibt es schon“ |
| <picture><img src="https://img.shields.io/badge/Konvertieren-8B5CF6?style=flat-square" alt="Konvertieren"></picture> | In MP4 wird der erste Untertitel nicht mehr ungewollt zum Standard |
| <picture><img src="https://img.shields.io/badge/Konvertieren-8B5CF6?style=flat-square" alt="Konvertieren"></picture> | Ist das Ziel nicht beschreibbar, gibt es eine klare Meldung statt eines sinnlosen Ersatzwegs |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Einstellungen werden auch gespeichert, wenn die Datei schreibgeschützt oder kurz gesperrt ist; Kommentare oder einzelne falsche Werte machen die Datei nicht mehr unbrauchbar |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Updates prüfen Version und, wenn vorhanden, die Prüfsumme; eine schreibgeschützte EXE blockiert das nächste Update nicht mehr |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Beim Beenden während eines Updates fragt das Programm nach, alte Download-Reste werden weggeräumt |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Profil-Import lehnt leere oder fremde Dateien mit klarer Meldung ab |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Die gespeicherte Fensterlage wird auf den Bildschirm begrenzt, der Autostart-Eintrag einer anderen Kopie bleibt stehen |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Der Dauerbetrieb rechnet über die Zeitumstellung richtig, Startfehler werden gemeldet statt zu hängen |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Rückfragen folgen der Sprache und dem Design des Programms |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Im hellen Design sind alle Farben gut lesbar, Abzeichen haben mehr Kontrast |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Bibliothek und Umbenennen scrollen in kleinen Fenstern, statt die Liste zu verstecken |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Kontrollkästchen in der Umbenennen-Liste sind wieder vollständig zu sehen |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-EC4899?style=flat-square" alt="Oberfläche"></picture> | Menü „Neu aus Vorlage“ und ausgewählter Profileintrag sind lesbar, Auswahlkreise stehen auf Höhe der Überschrift |
| <picture><img src="https://img.shields.io/badge/Kleinigkeiten-64748B?style=flat-square" alt="Kleinigkeiten"></picture> | Scrollleisten liegen nicht mehr auf den Karten, Zahl und Einheit („54 %“, „300 GB“) werden nicht mehr getrennt, der Ordnername „_Defekt“ steht in den Werkzeugen wieder mit Unterstrich |

</details>

## 2.5.1

- Das eingebaute ffmpeg ist jetzt der volle Build: AV1 über den Prozessor und die HDR-Umrechnung auf der Grafikkarte funktionieren damit überall, ohne eigenes ffmpeg. Auch das ffmpeg-Update im Programm lädt ab jetzt den vollen Build
- Untertitel bleiben aus, wenn sie in der Quelle aus waren: ffmpeg hatte bei mehreren Spuren ohne Standard von sich aus die erste eingeschaltet

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Converter@main/docs/badges/fix-de-20.svg" alt="20 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Nach HDR → SDR stehen keine HDR-Helligkeitsangaben mehr in der Datei, Fernseher schalten nicht mehr fälschlich auf HDR |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | AAC-LATM aus DVB-T2-Aufnahmen wird für MKV nach AAC umgewandelt statt in einer Form kopiert, die viele Geräte nicht abspielen |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Ein Untertitel, der über das Videoende läuft, lässt die Laufzeitprüfung nicht mehr scheitern |
| <picture><img src="https://img.shields.io/badge/Kodierung-3B82F6?style=flat-square" alt="Kodierung"></picture> | Fortschritt bei variabler Bildrate gleichmäßig und am Ende bei 100 % |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Gezieltes „Kodieren“ während des Dauerbetriebs wird nicht mehr still verworfen |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Ist die alte Zieldatei gerade in einem Player geöffnet, wird mehrmals versucht und kein Fehlversuch vermerkt |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Bei vollem Ziel hält der Lauf an, statt das Ziel immer wieder vollzuschreiben |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Pause hält auch Qualitätsmessungen an, diese laufen mit der eingestellten Priorität; „Fortsetzen“ von Hand wird nicht sofort wieder automatisch pausiert |
| <picture><img src="https://img.shields.io/badge/Bibliothek-10B981?style=flat-square" alt="Bibliothek"></picture> | Fehlende Folgen und Doppelte werden je Serie ermittelt, auch wenn der Quellordner eine Ebene höher liegt |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Vermerke, die während eines Netzaussetzers entstehen, gehen nicht mehr verloren |
| <picture><img src="https://img.shields.io/badge/Mehrere_PCs-0EA5E9?style=flat-square" alt="Mehrere PCs"></picture> | Sperren älterer Programmversionen auf gleichnamigen PCs werden nicht mehr sofort übernommen |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | „Teil 5“ und höher, „S01E01-E02a“ und „S01E01 - E10 Titel“ werden richtig gelesen, ein einzelnes „Teil 1“ bleibt Titel |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Rückgängig beachtet Sperren im Zielordner, Protokolle überschreiben sich nicht mehr |
| <picture><img src="https://img.shields.io/badge/Umbenennen-F59E0B?style=flat-square" alt="Umbenennen"></picture> | Die Vorschau überschreibt keine Eingaben mehr, umbenannt wird genau die bestätigte Auswahl |
| <picture><img src="https://img.shields.io/badge/Reparieren-14B8A6?style=flat-square" alt="Reparieren"></picture> | Reparieren behält die Untertitel-Kennzeichen, reparierte Zeilen erscheinen nicht wieder als bereit |
| <picture><img src="https://img.shields.io/badge/Werkzeuge-EF4444?style=flat-square" alt="Werkzeuge"></picture> | Testmodus meldet gescheiterte Proben als Fehler; Prüflauf und Nachbessern lassen sich jederzeit pausieren |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Beenden über das Infobereich-Symbol während der Rückfrage stürzt nicht mehr ab |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | Taskleiste zeigt Fehler rot, Hinweise für jede fertige Datei kommen auch ohne Lauf-Hinweis, Warnungen auch ohne sichtbares Symbol |
| <picture><img src="https://img.shields.io/badge/Programm-D946EF?style=flat-square" alt="Programm"></picture> | „Immer minimiert starten“ versteckt das Fenster nur dann im Infobereich, wenn Minimieren dorthin eingeschaltet ist |
| <picture><img src="https://img.shields.io/badge/Kleinigkeiten-64748B?style=flat-square" alt="Kleinigkeiten"></picture> | Große Ordner werden schnell hinzugefügt, zwei fehlende Symbole im Profil und ein abgeschnittener Text auf der ffmpeg-Seite behoben |

</details>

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

- Fenstergröße, Position und maximierter Zustand bleiben beim nächsten Start erhalten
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
