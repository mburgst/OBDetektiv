# OBDetektiv

[![Build und Offline-Tests für Windows und Ubuntu](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml)
[![MIT](https://img.shields.io/badge/license-MIT-19766b)](LICENSE)
[![Windows 11 x64](https://img.shields.io/badge/Windows-11%20x64-1565c0)](docs/WINDOWS-PREVIEW.md)
[![.NET 10](https://img.shields.io/badge/.NET-10-593bb0)](global.json)
[![In Entwicklung](https://img.shields.io/badge/status-Entwicklung-916013)](docs/RELEASE-GATES.md)

**Lokale OBD-II-Diagnose für Windows.** Warum funktioniert der Tempomat nur manchmal? OBDetektiv vergleicht Signale aus zwei Zündzyklen, zeigt die Abweichung und erklärt, was du als Nächstes prüfen kannst. Auch Fehlercodes, Temperaturverläufe und Bordspannung lassen sich offline untersuchen.

[English](README.en.md) · [Schnellstart](#schnellstart) · [Demo](#den-tempomatfehler-selbst-durchspielen) · [Funktionen](#funktionen) · [Kompatibilität](#adapter-und-fahrzeug) · [Dokumentation](#dokumentation)

**Kostenlos und nur lesend.** Alle Daten bleiben lokal. Kein Konto, keine Werbung, keine Telemetrie und keine Pflicht zu Cloud oder KI. Fahrzeugabfragen sind experimentell. Das direkte Auslesen der Tempomat- und Bremssignale am Audi Q5 ist noch offen.

## Schnellstart

**Ohne Auto ausprobieren** · [Kurze Animation ansehen](docs/images/obdetektiv-demo.gif) oder [zum Signalvergleich springen](#den-tempomatfehler-selbst-durchspielen). Alle gezeigten Werte sind simuliert.

**Windows-Download** · Die Vorschau ist noch nicht veröffentlicht. Freigegebene Pakete erscheinen unter [Releases](https://github.com/mburgst/OBDetektiv/releases). Bis dahin kannst du die App aus dem Quellcode starten. [Hinweise zur Windows-Vorschau](docs/WINDOWS-PREVIEW.md)

### Aus dem Quellcode starten

Für die Desktop-App brauchst du Windows 11 und das [stabile .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Das Repository enthält den Quellcode. Zum ersten Build werden NuGet-Pakete benötigt. Du kannst den [Quellcode als ZIP](https://github.com/mburgst/OBDetektiv/archive/refs/heads/main.zip) entpacken und PowerShell im Projektordner öffnen oder mit Git klonen.

```powershell
git clone https://github.com/mburgst/OBDetektiv.git
cd OBDetektiv
```

Führe im Ordner mit `OBDetektiv.slnx` diese Befehle aus.

```powershell
dotnet build OBDetektiv.slnx -c Release
dotnet run --project src/OBDetektiv.Desktop -c Release --no-build
```

Für einen schnelleren lokalen Start unter Windows x64 führe einmal `.\start.ps1 -Prepare` aus. Öffne danach `artifacts\desktop-local\win-x64\OBDetektiv.Desktop.exe` direkt. `.\start.ps1` prüft zusätzlich den Quellstand und nutzt bei Änderungen den SDK-Start. [Startzeiten messen](docs/DEVELOPMENT-CHECKS.md#windows-x64-startup).

![Die Übersicht von OBDetektiv mit vier Diagnoseschritten und dem Gesamtbild eines simulierten Termins. Die dringendsten Befunde stehen oben.](docs/images/obdetektiv-overview.png)

*Übersicht mit simulierten Daten. Die Beispiele laufen ohne Fahrzeug, Adapter oder Treiber.*

### Den Tempomatfehler selbst durchspielen

**Mit eigenen Beobachtungen starten** · Öffne **Tempomat → Start dokumentieren**. Halte pro Zündzyklus fest, wie der Hebel vor dem Einschalten stand und ob der Tempomat funktionierte. Unter **Standprotokolle vergleichen …** sucht OBDetektiv aus bis zu 32 Starts eine passende Gegenprobe. Der [Ablauf](docs/Q5-STANDPROTOKOLL.md) funktioniert auch ohne Messdateien. Zum Ausprobieren genügt **Vier Starts simulieren**.

**Geführte Prüfung** · Unter **Mögliche Ursachen und Gegenbelege** siehst du die Reihenfolge mit Begründung. Antworte im Beispiel zuerst mit **Ja**, dann zur SET-Frage mit **Nein**. OBDetektiv zeigt den Widerspruch und fragt nach einem weiteren Startpaar. Ohne Nachweis wähle **Unklar**. Der HTML-Bericht hält den Verlauf fest.

**Nach dem Neustart fortsetzen** · Unter **Tempomat** dein Fahrzeugprofil wählen. Die letzte Prüfung öffnet sich wieder. Weitere Vergleiche findest du unter **Gespeicherte Tempomatprüfungen**. Ab der ersten Antwort enthält die private, unverschlüsselte Fahrzeughistorie die ausgewählten Standprotokolle und den Verlauf. Für die Rückkehr zu älteren Programmversionen vor der ersten Antwort eine [Sicherung](docs/HISTORY.md) anlegen. Die Simulation bleibt vorübergehend.

**Wiederkehrende Auffälligkeiten** · Bei Gleichstand berücksichtigt OBDetektiv [Alter und Zuverlässigkeit früherer Ergebnisse](docs/Q5-STANDPROTOKOLL.md#wiederkehrende-auffälligkeiten) dieses Fahrzeugs. Unter **Mögliche Ursachen und Gegenbelege** siehst du die Startpaare, Zeitangaben und Gegenbefunde. Ab 90 Tagen bleiben Ergebnisse sichtbar, ohne die Reihenfolge zu ändern.

Der erste Anwendungsfall ist ein **Audi Q5 8R, 2.0 TDI quattro, Baujahr 2010** mit einem **GODIAG GD101**. Der Tempomat funktioniert auf manchen Fahrten und reagiert auf anderen überhaupt nicht. Wie lässt sich feststellen, ob der SET-Befehl beim Motorsteuergerät ankommt?

![OBDetektiv zeigt im Signalvergleich zwei simulierte Zündzyklen. Bei SET unterscheiden sich die Eingänge des Motorsteuergeräts.](docs/images/obdetektiv-signal-comparison.png)

1. Öffne links **Tempomat** und klicke auf **Signalmonitor und Zündzyklen**. Über **Strg+K** findest du ihn auch als **Signalmonitor**.
2. Wähle **SET fällt im Motor aus** und klicke **Vergleich simulieren**.
3. Vergleiche die drei Phasen vor, während und nach dem Tastendruck.
4. Aktiviere **Nur Auffälligkeiten, Lücken und Sperren**. Übrig bleibt die abweichende SET-Spur.

| SET-Signal | Zündzyklus A | Zündzyklus B |
| --- | --- | --- |
| 16 · Lenksäulenelektronik | aus → **an** → aus | aus → **an** → aus |
| 01 · Motorsteuergerät | aus → **an** → aus | aus → **aus** → aus |

In B erkennt die Lenksäule den Tastendruck. Am Motoreingang bleibt das Signal aus. Prüfe zuerst, ob die Signalzuordnung und die Bedienfolge in beiden Aufnahmen stimmen. Danach lohnt sich ein Blick auf die Weiterleitung und die Freigabebedingungen. Der Vergleich allein beweist keinen defekten Hebel. [Eigene Aufnahmen vergleichen](docs/GRA-ZYKLEN.md)

### Dasselbe Beispiel als JSON

Nach dem Build kannst du die Auswertung direkt in PowerShell starten.

```powershell
dotnet run --project src/OBDetektiv.Cli -c Release --no-build -- gra-cycle demo set
```

Die CLI nutzt denselben Diagnosekern wie die Desktop-App. Der Befehl öffnet keinen Anschluss. In der JSON-Ausgabe steht `source` auf `simulation`. Eine der zwölf Signalspuren weicht ab (`changed`), elf stimmen überein (`same`). Unter `nextCheck` findest du den nächsten Prüfschritt.

## Funktionen

[Termine, Messqualität und Nachprüfung](docs/TERMINE-UND-NACHPRUEFUNG.md) beschreibt den Ablauf vom Profil über den Vergleich zweier Tempomat-Zyklen bis zur eigenen Referenzfahrt. Für den Einstieg ohne Auto auf der Übersicht **Tempomat prüfen** wählen und den SET-Ausfall simulieren.

| Bereich | Was du damit machen kannst |
| --- | --- |
| **Fehlerspeicher** | Bestätigte, anstehende und permanente Codes in Klartext mit Dringlichkeit sehen. Dazu gibt es die passende Prüfung und einen Text für die Werkstatt zum Kopieren. |
| **Fahrzeugdaten** | Motorkontrollleuchte, Abgas-Selbsttests, Freeze Frame und die Strecke seit dem letzten Löschen in einem Gebrauchtwagen-Check auswerten. |
| **Live-Daten** | Standardwerte über ELM327 im Stand aufzeichnen. Nur die bestätigte passive Mode-01-Aufzeichnung darf während der Fahrt weiterlaufen. Die Auswertung prüft unter anderem Ladedruck, Luftmasse, Gemisch und Bordnetz. |
| **[Thermostat](docs/THERMOSTAT.md) und Batterie** | Warmlauf und Betriebstemperatur beurteilen, zwei Thermostat-Tests vergleichen und die Spannung beim Motorstart messen. |
| **Berichte** | Geänderte Diagnosetermine werden automatisch lokal und unverschlüsselt gespeichert. Nach einem unerwarteten Ende bietet die App beim Start an, den zuletzt geöffneten Termin wiederherzustellen. In der **Versionshistorie** kannst du zwei Speicherstände nebeneinander vergleichen oder frühere Fassungen als neuen Stand wiederherstellen. Messreihen werden automatisch ab Messbeginn verglichen. Unter **Zeitbezug** kannst du zu UTC oder zur gespeicherten Reihenfolge wechseln. **Messdetails** lässt sich nach Messgröße und Zeitpaaren filtern. Unter **Fahrmanöver und Betriebszustände** siehst du vergleichbare Abschnitte beider Messreihen mit Mittelwerten und Differenzen. Unter **Wiederkehrende Auffälligkeiten** siehst du ab drei passenden Messreihen nach Plausibilität geordnete Ursachen, Gegenbefunde und gezielte Prüfschritte. Mit **Prüfplan starten** führt dich OBDetektiv durch die Eingrenzung und passt die nächsten Schritte nach jedem gespeicherten Ergebnis an. Für den aktuellen Schritt schlägt die App anhand der Messwerte ein Ergebnis vor. Du kannst es übernehmen, ändern oder selbst wählen. Fehlen Messwerte, führt dich **Messung vorbereiten** durch eine passende Gegenprobe. Die Vorschau zeigt sofort, wie sich die neuen Messwerte auf den Vorschlag auswirken. Bei unklaren oder widersprüchlichen Ergebnissen empfiehlt der Plan die nächste Gegenprobe und zeigt, wie die möglichen Antworten die Ursachenrangfolge ändern würden. Unter **Zeit und Messquellen** speichert OBDetektiv deine Prüfzeit und verfügbaren Datenquellen für das jeweilige Fahrzeugprofil und berücksichtigt sie beim nächsten Termin. Unter **Im Profil erkannt** siehst du, welche Messmöglichkeiten frühere Aufnahmen belegen. Bei gleichem Nutzen bevorzugt der Prüfplan Gegenproben mit aktuellen und wiederholt gemeinsam erfassten Messwerten. Bei Lücken oder einem mindestens 90 Tage alten Beleg schlägt er eine **Kontrollmessung** vor und nennt die betroffenen Messwerte. Nach der Kontrolle zeigt die Vorschau, wie sich die Zuverlässigkeit ändert. Beim Speichern des Ergebnisses aktualisiert die App das Fahrzeugprofil automatisch. Ohne Profil gilt die Auswahl nur für den geöffneten Vergleich. Mit **Gegenprobe öffnen** kannst du sie durchführen. Optional kannst du mehrere Termine desselben Fahrzeugprofils einbeziehen. Gesamtbild, Kurzbericht und druckbarer HTML-Bericht bleiben separat verfügbar. |
| **Fahrzeughistorie** | Fehlercodes, Fahrzeugdaten und Batterietests über mehrere Termine verfolgen. Wartungsplan und Fahrzeugakte gehören dazu. |
| **Tempomat und Expertenansicht** | [Signale aus zwei Zündzyklen vergleichen](docs/GRA-ZYKLEN.md), [Hypothesen prüfen](docs/ADAPTIVE-DIAGNOSIS.md) und [CSV-Dateien anderer Programme auswerten](docs/EXTERNAL-MEASUREMENTS.md). |

Fehlerspeicher, Fahrzeugdaten, Live-Daten, Thermostat, Batterie und Verlauf haben jeweils ein Beispiel ohne Auto.

![Der Reiter Fehlerspeicher zeigt vier simulierte Fehlercodes, sortiert nach Dringlichkeit.](docs/images/obdetektiv-fault-codes.png)

*Fehlerspeicher mit vier simulierten Codes.*

## Adapter und Fahrzeug

**Wo verbinde ich den GD101?** Oben auf **OBD-Adapter verbinden** klicken. Unter **Hardware → ELM327 · GD101 über USB** zeigt **Anschlüsse suchen** die passenden Windows-Anschlüsse an. Die Suche öffnet keinen Port. Eine Adapterprobe und eine Fahrzeugabfrage brauchen jeweils eine eigene Bestätigung.

| Adapter oder Funktion | Status | Umfang |
| --- | --- | --- |
| Desktop, CLI und Beispiele | Offline nutzbar | Auswertungen und Simulation ohne Adapter oder Treiber. |
| [ELM327 über USB](docs/ELM327.md) | Experimentell | Adapterkennung und Versorgungsspannung über **Kennung und Spannung lesen**. Dieser Weg benötigt keine J2534-DLL. |
| [Fehlerspeicher auslesen](docs/ELM327.md#fehlerspeicher-auslesen) | Experimentell | Die Schaltfläche auf der Übersicht öffnet die Vorbereitung. Der experimentelle ELM327-Weg liest abgasbezogene OBD-II-Codes vom Antwortgeber `7E8`: bestätigte (Mode 03), anstehende (Mode 07) und permanente (Mode 0A). Der Fahrzeugtest am Q5 steht aus. |
| [Live-Werte aufzeichnen](docs/ELM327.md#live-werte-aufzeichnen) | Experimentell | Standard-OBD-Werte des Motorsteuergeräts über ELM327. Die Aufzeichnung darf nach eigener Bestätigung während der Fahrt weiterlaufen. Der Fahrzeugtest am Q5 steht aus. |
| [J2534 Pass-Thru](docs/FIRST-HARDWARE-TEST.md) | Öffnen unbestätigt | Unter **Hardware → Treiberdatei offline prüfen** die DLL mit dem historischen Ladebefund abgleichen. Im Windows-Gast ließen sich alle zehn geprüften Exporte der GD101-V2.3-Datei auflösen. Zwei frühere Versuche, den Adapter zu öffnen, endeten mit Timeout. |
| [Audi Gateway 19, ABS 03 und Lenksäule 16](docs/Q5-DIAGNOSEWEGE.md) | Nur offline | KWP2000- und TP-2.0-Aufnahmen offline prüfen, simulierte Dialoge auswerten und [Modulbefunde](docs/GRA-MODULBEFUNDE.md) vergleichen. Die direkten Audi-Abfragen sind gesperrt, bis der jeweilige Diagnoseweg belegt ist. |

Eine leere Antwort gilt nur für den abgefragten Umfang. Andere Steuergeräte können Fehler gespeichert haben. Ein Timeout lässt keine Aussage über den Fehlerspeicher zu.

### Vorbereitung für Hardwaretests

Erstelle bei Bedarf mit `.\package-windows.ps1` das [lokale Windows-Paket](docs/LOCAL-PACKAGE.md). Entpacke die ZIP-Datei aus `artifacts` vollständig in einen neuen Ordner. Starte `OBDetektiv.Desktop.exe` und wähle **Hardware → Worker vorab offline prüfen**. So prüfst du, ob die mitgelieferten Hilfsprozesse starten. Den Adaptertreiber musst du separat beziehen.

Lies vor jeder echten Abfrage den [GD101-Leitfaden](docs/GD101-STANDTEST.md). Arbeite im Stand bei stabiler Versorgung und mit einem einzigen Diagnoseprogramm. Einzige Ausnahme ist die Live-Aufzeichnung über ELM327: Du startest sie im Stand, unterwegs bedienst du nichts. Bestätige nur einzelne Lesevorgänge auf geprüften Diagnosewegen. Stoppe bei Kommunikationsfehlern oder unklarem Verbindungsabschluss. OBDetektiv löscht keine Fehler und bietet weder Codierung noch Stellgliedtests oder Flashen an.

## Dokumentation

| Ziel | Einstieg |
| --- | --- |
| Ein Symptom systematisch untersuchen | [Diagnoseakte](docs/DIAGNOSTIC-DOSSIER.md) · [Hypothesen und Gegenbelege](docs/ADAPTIVE-DIAGNOSIS.md) · [Reparaturvergleich](docs/REPAIR-COMPARISON.md) |
| Messwerte auswerten | [CSV und TSV importieren](docs/EXTERNAL-MEASUREMENTS.md) · [Messwert-Workbench](docs/MEASUREMENT-WORKBENCH.md) · [Zeitreihen und Trigger](docs/RECORDER-AND-TRIGGERS.md) |
| Am Auto testen | [Erster Test am Q5](docs/Q5-ERSTTEST.md) · [Thermostat prüfen](docs/THERMOSTAT.md) · Fahrzeugdaten unter **Fehlerspeicher** · Diagnosebericht unter **Berichte** · [Live-Werte aufzeichnen](docs/ELM327.md#live-werte-aufzeichnen) |
| Eine Tempomatprüfung dokumentieren | [Standprotokoll](docs/Q5-STANDPROTOKOLL.md) · [GRA-Signale erfassen](docs/GRA-CAPTURE.md) · [Zündzyklen vergleichen](docs/GRA-ZYKLEN.md) |
| Fahrzeugdaten verwalten | [SQLite-Historie](docs/HISTORY.md) · [Referenzscans](docs/REFERENCE-SCANS.md) · [Sicherung und Datenschutz](docs/BACKUP-AND-PRIVACY.md) |
| Entwicklung verfolgen | [Roadmap](docs/ROADMAP.md) · [Änderungen](docs/CHANGELOG.md) · [Prüfergebnisse](docs/CODEX-STATUS.md) · [Frühere Versionsnotizen](https://github.com/mburgst/OBDetektiv/blob/f0c2a9899eacade2897669c13da228a1b4d6646e/README.md) |

**Datenschutz** · Lokale Akten, Datenbanken und Exporte können Fahrzeugkennungen und unverschlüsselte Rohdaten enthalten. Bewahre sie außerhalb des Repositorys auf. Verwende für öffentliche Fehlerberichte ausschließlich synthetische Beispiele. [Sicherheitshinweise](SECURITY.md)

## Entwicklung und Lizenz

OBDetektiv besteht aus einer Avalonia-Oberfläche, einer JSON-CLI, einem gemeinsamen C#-Diagnosekern, lokaler SQLite-Historie und separaten Windows-Prozessen für Adapterzugriffe. Die [CI](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml) prüft den Build und Offline-Fälle unter Windows und Ubuntu. Die Hardwareanbindung ist für Windows vorgesehen.

```powershell
dotnet test OBDetektiv.slnx -c Release
.\validate-offline.ps1
```

Der erste Befehl startet beide C#-Prüfprogramme. Das Skript ergänzt unter Windows unter anderem CLI-Ablehnungen, Datei- und Datenschutzprüfungen. [Testanleitung und Abdeckung](docs/DEVELOPMENT-CHECKS.md) · [Manueller Klicktest](docs/WINDOWS-KLICKTEST.md)

> OBDetektiv hieß bis Dezember 2026 **AutoDiag**. Beim ersten Start übernimmt OBDetektiv vorhandene Daten aus `%LocalAppData%\AutoDiag` als Kopie nach `%LocalAppData%\OBDetektiv`. Der alte Ordner bleibt unverändert. Gespeicherte Akten und Exporte (`autodiag.*`-Formate) lassen sich weiter öffnen.

[Mitmachen](CONTRIBUTING.md) · [Fehler melden](https://github.com/mburgst/OBDetektiv/issues) · [Clean-Room-Grundsätze](docs/CLEAN-ROOM.md) · [Freigabekriterien](docs/RELEASE-GATES.md)

OBDetektiv steht unter der **[MIT-Lizenz](LICENSE)**. Für Abhängigkeiten und separat bezogene Treiber gelten deren eigene Lizenzen. OBDetektiv ist ein unabhängiges Projekt ohne Verbindung zu Audi oder GODIAG.

Das bevorzugte Windows-ZIP verwendet eine separat installierte .NET-Laufzeit. Lizenztexte und Herkunft der mitgelieferten Komponenten stehen im ZIP unter `licenses/`. Der [Vergleich der Varianten](docs/WINDOWS-RUNTIME-REVIEW.md) beschreibt die älteren Pakete mit eingebetteter Laufzeit.
