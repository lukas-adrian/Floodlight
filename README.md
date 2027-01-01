# Floodlight

Ein Fußballmanager im Stil der Klassiker aus den 90ern und 2000ern, nur moderner. Kostenlos, für einen Spieler, auf Deutsch und Englisch.

*A football manager in the style of the classics. Free, single player, in German and English. The documentation is in German.*

**Stand:** Version 0.9.3, in Entwicklung. Fehler sind möglich, und Spielstände können mit einer neuen Version unbrauchbar werden.

**Herunterladen:** [Releases](https://github.com/lukas-adrian/Floodlight/releases)

![Live-Spiel, Tor zum 1:1](Screenshots/tor.jpg)

## Neu: der Stil „90er“
![Aufstellung im Stil 90er](Screenshots/aufstellung-90er.jpg)

Floodlight im Look der 90er: Pixelschrift, graue Kästen, kräftiges Blau, ein Stadion aus groben Bildpunkten und Bandenwerbung von erfundenen Firmen wie „Modem 56K“ und „Video-Rudi“. Einschalten geht jederzeit in den Einstellungen, auch mitten im Spielstand.

| | |
|---|---|
| ![Kader im Stil 90er](Screenshots/kader-90er.jpg) Kader | ![Tabelle im Stil 90er](Screenshots/tabelle-90er.jpg) Tabelle, Ergebnisse und Torjäger |
| ![Serien im Stil 90er](Screenshots/serien-90er.jpg) Platzverlauf, Tore nach Minuten und Serien | ![Vereinsgelände im Stil 90er](Screenshots/vereinsgelaende-90er.jpg) Vereinsgelände |

Wer es anders mag, nimmt einen der übrigen Stile oder baut sich im Stil-Editor einen eigenen.

## Was es kann
- Mehrere Länder und Ligen mit Auf- und Abstieg, nationale Pokale, Supercups und Europapokale
- Aufstellung per Ziehen, eigene Formationen, Taktik und Ansprachen vor dem Spiel und in der Pause
- Live-Spiel mit Konferenz, Wechseln, Elfmeterschießen Schuss für Schuss und Tabelle bis zur aktuellen Minute, oder sofort simulieren
- Training mit Trainingslagern und Einzeltraining, neue Positionen lernen, Jugend und zweite Mannschaft
- Transfers, Leihen, Verträge, Sponsoren, Kredite, Rechtsform und Vorstand
- Stadion ausbauen, Eintrittspreise, Fanartikel
- Großes Vereinsgelände mit eigener Landschaft für jeden Verein: Land kaufen, über 70 Gebäude und Bauwerke, eigene Straßen, Wünsche der Fans
- Statistiken mit Rekorden, ewigen Torjägern, Angstgegnern, Serien und Platzverlauf
- Ereignisse mit eigener Entscheidung, Humor und Privatleben (abschaltbar)
- Aussehen änderbar: mehrere Stile zur Auswahl, im Stil-Editor eigene anlegen mit eigenen Bildern, Symbolen, Farben, Rahmen und eigener Schrift, auf Wunsch für jede Ligastufe anders
- Datenbank-Editor für Ligen, Vereine, Spieler, Pokale, Wappen und Töne
- Ausführliche Hilfe mit Suche, im Spiel mit F1 (bisher nur auf Deutsch). Sie erklärt auch alle Ordner und Dateien

Die mitgelieferte Welt „floodlight_invented“ hat erfundene Vereine und Spieler. Wer Anstoss 3 oder We Are Football besitzt, kann im Datenbank-Editor die Daten aus seinem eigenen Spiel übernehmen.

Floodlight ist ein Hobbyprojekt und steht in keiner Verbindung zu den genannten Spielen, ihren Herstellern oder zu Vereinen und Verbänden.

## Bilder in den anderen Stilen
| | |
|---|---|
| ![Aufstellung](Screenshots/aufstellung.jpg) Aufstellung | ![Aufstellung im Stil Klassik](Screenshots/aufstellung-klassik.jpg) Dieselbe Aufstellung in einem anderen Stil |
| ![Live-Spiel](Screenshots/live-spiel.jpg) Live-Spiel | ![Kader](Screenshots/kader.jpg) Kader |
| ![Training](Screenshots/training.jpg) Training | ![Stadion](Screenshots/stadion.jpg) Stadion |
| ![Vereinsgelände](Screenshots/vereinsgelaende.jpg) Vereinsgelände | ![Hauptmenü](Screenshots/hauptmenue.jpg) Hauptmenü |

## Noch nicht fertig
- Einige Icons fehlen noch.
- Soundeffekte und Musik werden noch überarbeitet.
- Nationalmannschaften sind für später geplant.

## Voraussetzungen
- Windows 10 oder 11, 64 Bit (nur unter Windows 11 getestet)
- Bildschirm mit mindestens 1600 × 900 Punkten

## Portable Fassung
ZIP entpacken und `Floodlight.exe` starten. Es muss nichts installiert werden, .NET ist enthalten.

Für Linux (64 Bit) gibt es eine eigene Fassung als `tar.gz`. Der Ton läuft über PulseAudio oder PipeWire und ist noch kaum getestet. Unter Pop!_OS startet sie, mehr ist noch nicht getestet.

Die 3D-Ansicht des Stadions ist freiwillig und kommt als eigenes Paket. Es wird in den Ordner des Spiels entpackt, so dass dort der Ordner `Stadium3D` liegt.

Alles Eigene liegt im Unterordner `Data\User`: Spielstände, Einstellungen, Datenbanken, Wappen, Töne, Formationen und Stile. Der Ordner des Spiels darf deshalb nicht unter „Programme“ liegen.

Bei einer neuen Version im alten Ordner alles löschen außer `Data` und `Stadium3D`, dann das neue Paket darüber entpacken und alles überschreiben. `Data\User` bleibt dabei erhalten. Dateien aus älteren Fassungen (zum Beispiel `Data\Saves`) zieht das Spiel beim ersten Start selbst dorthin um.

## Selbst bauen
Benötigt wird das .NET SDK 10 oder neuer.

Echte Vereinsdaten gehören nicht zum Repository. Eigene Fassungen von `club_looks.json`, `club_stadiums.json`, `club_boards.json` und `club_ties.json` kommen nach `Data/User/World` und haben Vorrang. `Data/User` ist nicht im Git.

```
dotnet build Floodlight.Desktop -c Debug -p:Platform=x64
dotnet build Floodlight.Editor
dotnet build Floodlight.StyleEditor
```

Die portable Fassung (PowerShell 7), das Ergebnis liegt in `Portable`:

```
pwsh portable.ps1
pwsh portable.ps1 -Linux
```

Töne und Musik sind aus Lizenzgründen nicht im Repository. Eigene Dateien kommen in die Ordner unter `Data/Sounds`, dort liegt eine Anleitung.

## Aufbau
| Ordner | Inhalt |
|---|---|
| `Floodlight` | Oberfläche (Avalonia, MVVM) |
| `Floodlight.Core` | Spielregeln, Simulation, Datenbank (SQLite, EF Core) |
| `Floodlight.Desktop` | Startprogramm |
| `Floodlight.Editor`, `Floodlight.StyleEditor` | die beiden Editoren |
| `Floodlight.CLI` | Werkzeuge für die Entwicklung |
| `Data` | Welt, Texte, Übersetzungen, Bilder und Stile, vieles davon als JSON änderbar |

## Lizenz
Copyright (C) 2026 Lukasz Adrian Sikora

Floodlight steht unter der [PolyForm Noncommercial License 1.0.0](LICENSE.md). Der Quellcode ist offen: Du darfst ihn ansehen, kopieren, ändern und weitergeben, solange kein Geld damit verdient wird. Die Lizenz und der Hinweis „Required Notice“ müssen dabeibleiben.

Für eine kommerzielle Nutzung ist eine eigene Vereinbarung nötig, Kontakt über [github.com/lukas-adrian](https://github.com/lukas-adrian).

Verwendete Bibliotheken, Töne und Musik haben eigene Lizenzen. Sie stehen im Spiel unter „Mitwirkende“ und in `Data/General/credits.json`.
