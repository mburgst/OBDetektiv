# OBDetektiv

**Lokale Fahrzeugdiagnose für Windows · OBD-II, Fehlerspeicher und Messwertvergleich**

> OBDetektiv hieß bis Dezember 2026 **AutoDiag**. Beim ersten Start übernimmt OBDetektiv vorhandene Daten aus `%LocalAppData%\AutoDiag` als Kopie nach `%LocalAppData%\OBDetektiv`. Der alte Ordner bleibt unverändert. Gespeicherte Akten und Exporte (`autodiag.*`-Formate) lassen sich weiter öffnen.

[English](README.en.md) · [Schnellstart](#schnellstart) · [Adapter und Fahrzeug](#adapter-und-fahrzeug) · [Dokumentation](#dokumentation) · [MIT-Lizenz](LICENSE)

[![Build und Offline-Tests für Windows und Ubuntu](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml)

OBDetektiv hilft dir, sporadische Fahrzeugfehler einzugrenzen. Du kannst Messwerte vergleichen, Fehlercodes einordnen und festhalten, welche Beobachtungen für oder gegen eine Ursache sprechen. Die Diagnoseakte zeigt, welche Prüfung als Nächstes zwischen den möglichen Ursachen unterscheiden kann.

Der erste Anwendungsfall ist ein **Audi Q5 8R, 2.0 TDI quattro, Baujahr 2010** mit einem **GODIAG GD101**. Der Tempomat funktioniert auf manchen Fahrten und reagiert auf anderen überhaupt nicht. Wie lässt sich feststellen, ob der SET-Befehl beim Motorsteuergerät ankommt?

![OBDetektiv zeigt im Signalvergleich zwei simulierte Zündzyklen. Bei SET unterscheiden sich die Eingänge des Motorsteuergeräts.](docs/images/obdetektiv-signal-comparison.png)

*Signalvergleich mit synthetischen Daten. Das Beispiel lässt sich ohne Fahrzeug, Adapter oder Treiber nachvollziehen.*

> **Entwicklungsstand** · Die Offline-Auswertung ist nutzbar. Die Fahrzeugabfragen sind experimentell. Das direkte Auslesen von Tempomathebel und Bremspedal am Q5 ist noch offen. OBDetektiv ist kostenlos, quelloffen und arbeitet lokal ohne Konto, Werbung oder verpflichtende KI- und Cloud-Dienste. Es sendet keine Nutzungsdaten.

## Schnellstart

**Ohne Entwicklungsumgebung** · Sobald eine Windows-Vorschau freigegeben ist, findest du sie unter [GitHub Releases](https://github.com/mburgst/OBDetektiv/releases). Wähle unter **Assets** das ZIP mit der Endung `-win-x64.zip`, klicke im Explorer auf **Alle extrahieren** und öffne **OBDetektiv-Start.cmd**. Die [Windows-Vorschau](docs/WINDOWS-PREVIEW.md) prüft lokal, ob die [.NET Runtime 10 für Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0) verfügbar ist. Sie genügt für Desktop und ELM327. Nur für einen 32-Bit-J2534-Treiber brauchst du zusätzlich die x86-Laufzeit. Springe dann zum [Tempomatbeispiel](#den-tempomatfehler-selbst-durchspielen).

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

### Den Tempomatfehler selbst durchspielen

1. Öffne **Signalvergleich** in der linken Navigation. Über **Strg+K** findest du auch den **Signalmonitor**.
2. Wähle **SET fällt im Motor aus** und klicke **Vergleich simulieren**.
3. Vergleiche die drei Phasen vor, während und nach dem Tastendruck.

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

## Adapter und Fahrzeug

**Wo verbinde ich den GD101?** Oben auf **OBD-Adapter verbinden** klicken. Unter **Hardware → ELM327 · GD101 über USB** zeigt **Anschlüsse suchen** die passenden Windows-Anschlüsse an. Die Suche öffnet keinen Port. Eine Adapterprobe und eine Fahrzeugabfrage brauchen jeweils eine eigene Bestätigung.

| Aufgabe | Was OBDetektiv heute unterstützt |
| --- | --- |
| [ELM327 über USB](docs/ELM327.md) | Adapterkennung und Versorgungsspannung über **Kennung und Spannung lesen**. Dieser Weg benötigt keine J2534-DLL. |
| [Fehlerspeicher auslesen](docs/ELM327.md#fehlerspeicher-auslesen) | Die Schaltfläche auf der Übersicht öffnet die Vorbereitung. Der experimentelle ELM327-Weg liest bestätigte, gespeicherte abgasbezogene OBD-II-Codes über Mode 03 vom Antwortgeber `7E8`. Der Fahrzeugtest am Q5 steht aus. |
| [J2534 Pass-Thru](docs/FIRST-HARDWARE-TEST.md) | Unter **Hardware → Treiberdatei offline prüfen** die DLL mit dem historischen Ladebefund abgleichen. Im Windows-Gast ließen sich alle zehn geprüften Exporte der GD101-V2.3-Datei auflösen. Zwei frühere Versuche, den Adapter zu öffnen, endeten mit Timeout. |
| [Audi Gateway 19, ABS 03 und Lenksäule 16](docs/Q5-DIAGNOSEWEGE.md) | KWP2000- und TP-2.0-Aufnahmen offline prüfen, simulierte Dialoge auswerten und [Modulbefunde](docs/GRA-MODULBEFUNDE.md) vergleichen. Die direkten Audi-Abfragen sind gesperrt, bis der jeweilige Diagnoseweg belegt ist. |

Eine leere Mode-03-Antwort gilt nur für den abgefragten Umfang. Andere Steuergeräte können Fehler gespeichert haben. Ein Timeout lässt keine Aussage über den Fehlerspeicher zu.

### Vorbereitung für Hardwaretests

Erstelle bei Bedarf mit `.\package-windows.ps1` das [lokale Windows-Paket](docs/LOCAL-PACKAGE.md). Entpacke die ZIP-Datei aus `artifacts` vollständig in einen neuen Ordner. Starte `OBDetektiv.Desktop.exe` und wähle **Hardware → Worker vorab offline prüfen**. So prüfst du, ob die mitgelieferten Hilfsprozesse starten. Den Adaptertreiber musst du separat beziehen.

Lies vor jeder echten Abfrage den [GD101-Leitfaden](docs/GD101-STANDTEST.md). Arbeite nur im Stand bei stabiler Versorgung und mit einem einzigen Diagnoseprogramm. Bestätige nur einzelne Lesevorgänge auf geprüften Diagnosewegen. Stoppe bei Kommunikationsfehlern oder unklarem Verbindungsabschluss. OBDetektiv löscht keine Fehler und bietet weder Codierung noch Stellgliedtests oder Flashen an.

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
dotnet run --project tests/OBDetektiv.Checks -c Release --no-build
dotnet run --project tests/OBDetektiv.UiSmoke -c Release --no-build
.\validate-offline.ps1
```

Die erste Zeile startet die C#-Regressionstests nach dem Build, die zweite den automatischen Oberflächentest ohne Bildschirm. Das Skript führt die vollständige Offline-Prüfung mit Build, Oberflächentest und CLI-Fällen aus und läuft mit Windows PowerShell 5.1 und PowerShell 7. Dafür wird kein Adapter benötigt. Den restlichen Klicktest von Hand beschreibt [Klicktest unter Windows](docs/WINDOWS-KLICKTEST.md).

[Mitmachen](CONTRIBUTING.md) · [Fehler melden](https://github.com/mburgst/OBDetektiv/issues) · [Clean-Room-Grundsätze](docs/CLEAN-ROOM.md) · [Freigabekriterien](docs/RELEASE-GATES.md)

OBDetektiv steht unter der **[MIT-Lizenz](LICENSE)**. Für Abhängigkeiten und separat bezogene Treiber gelten deren eigene Lizenzen. OBDetektiv ist ein unabhängiges Projekt ohne Verbindung zu Audi oder GODIAG.

Das bevorzugte Windows-ZIP verwendet eine separat installierte .NET-Laufzeit. Lizenztexte und Herkunft der mitgelieferten Komponenten stehen im ZIP unter `licenses/`. Der [Vergleich der Varianten](docs/WINDOWS-RUNTIME-REVIEW.md) beschreibt die älteren Pakete mit eingebetteter Laufzeit.
