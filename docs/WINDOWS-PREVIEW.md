# Windows-Vorschau lokal vorbereiten

Der Kandidat **0.9.27-preview.4** richtet sich an Interessierte, die den Signalvergleich auf Windows 11 x64 offline ausprobieren möchten. Die Anwendung zeigt die Basisversion 0.9.27. Der Dateiname und die Produktversion der EXE enthalten zusätzlich die Vorabkennung. Das Paket ist unsigniert. Es enthält keine GODIAG-Treiber und keine Aufzeichnungen aus einem Fahrzeug.

**Nur für lokale Tests.** Die Windows-Laufzeit enthält sechs Dateikopien unter der .NET Library License. Vor einer Weitergabe ist die Anwendung der Microsoft-Bedingungen zu klären. Der [native Prüfbericht](WINDOWS-NATIVE-REVIEW.md) nennt die betroffenen Dateien und die verwendeten Belege.

## Für den ersten Start

Der [Vergleich der Auslieferungsvarianten](WINDOWS-RUNTIME-REVIEW.md) beschreibt die Microsoft-Bedingungen und den intern getesteten Aufbau mit getrennten Laufzeiten. Der folgende Ablauf gilt für das eigenständige ZIP mit mitgelieferter Laufzeit.

Das ZIP vollständig entpacken und im entpackten Ordner **AutoDiag.Desktop.exe** öffnen. [START-HIER.txt](preview/START-HIER.txt) erklärt das Beispiel auf Deutsch und Englisch. Vorhandene lokale Daten zuvor sichern. Auch die portable Ausgabe verwendet das reguläre Datenverzeichnis unter `%LOCALAPPDATA%\AutoDiag`.

## Für die Paketpflege

Windows 11 x64, PowerShell 7, Git, .NET 10 SDK und Python ab 3.11 verwenden. Die Paketpflege benötigt die zum Build gehörenden NuGet-Pakete und den unveränderten [Apache-2.0-Lizenztext](https://www.apache.org/licenses/LICENSE-2.0.txt) für SQLitePCLRaw. Ein frischer Checkout des geprüften Stands vermeidet lokale Build-Einflüsse. Die folgenden Schritte einzeln ausführen und bei jedem Fehler anhalten.

Für AutoDiag gelten die neuesten stabilen, gelisteten NuGet-Versionen einschließlich indirekter Abhängigkeiten. [Directory.Packages.props](../Directory.Packages.props) hält die geprüften Versionen fest. Die [Aktualitätsprüfung](../tools/check-nuget.ps1) läuft beim Windows-Paketbau und im Windows-CI-Job. Sie benötigt Zugriff auf nuget.org. Lokal lässt sie sich separat mit `pwsh -NoProfile -File tools/check-nuget.ps1` starten. Ein neuer Paketstand oder eine gemeldete Schwachstelle stoppt die Paketvorbereitung. Dann die zentrale Datei aktualisieren und die Abhängigkeiten samt Lizenzhinweisen und nativen Komponenten erneut prüfen. Für externe Testprojekte außerhalb des Repositorys dieselben zentralen Versionen einbinden und den tatsächlichen Abhängigkeitsbaum vergleichen.

```powershell
dotnet --info
pwsh -NoProfile -File .\validate-offline.ps1
dotnet package list --project AutoDiag.slnx --vulnerable --include-transitive --no-restore
pwsh -NoProfile -File .\build-windows-preview.ps1 -Preview 4
```

Den ausgegebenen Staging-Pfad als `$work` einsetzen. Das [Herkunftsverzeichnis](preview/sources.json) muss exakt zum NuGet-Paketstand passen. Bei Änderungen zuerst Signaturen prüfen, Paketquellen und Revisionsangaben aus den Originalarchiven abgleichen, die betroffenen Lizenztexte unter `docs/preview/upstream/` bytegenau prüfen und das Verzeichnis nach fachlicher Prüfung aktualisieren. Die Originaldateien sind durch eigene Git-Attribute vor Zeilenende-Konvertierung geschützt. Der Apache-Lizenztext wird durch seinen fest hinterlegten SHA-256-Wert geprüft. Ein bereits vorhandener Kandidatenordner wird nicht überschrieben.

```powershell
$work = Read-Host 'Staging-Pfad'
$apache = Join-Path $work 'Apache-2.0.txt'
Invoke-WebRequest https://www.apache.org/licenses/LICENSE-2.0.txt -OutFile $apache
py -3 tools/pack_preview.py $work $apache
```

Die drei selbstständigen Anwendungen bringen ihre Laufzeiten mit. Die Hilfsprogramme liegen unter `artifacts/probe-x86` und `artifacts/probe-x64` im ZIP. Der Paketbau gleicht die Dateien mit den drei .deps.json-Dateien ab, prüft Host-Architektur und Version und sucht nach dem lokalen Projekt- und Profilpfad. Er ergänzt die MIT-Lizenz, Hinweise aus den NuGet-Paketen sowie eine CycloneDX-Komponentenliste mit SHA-256-Werten der Builddateien. Er entpackt das Archiv erneut und vergleicht alle Dateiinhalte.

## Paket unabhängig nachprüfen

Nur für den eigenen geprüften Build den SHA-256-Wert aus der Bauausgabe verwenden und die Hilfsprogramme starten. Ohne `--run-workers` prüft das Skript ausschließlich Dateien. Der zusätzliche Lauf entpackt das ZIP in einen temporären Ordner und prüft beide Prozessorarchitekturen mit Status, simuliertem SET-Vergleich und einer eigenen SQLite-Testdatenbank.

```powershell
$name = 'AutoDiag-0.9.27-preview.4-win-x64'
$zip = ".\artifacts\$name\$name.zip"
$expected = Read-Host 'SHA-256 aus der geprüften Bauausgabe'
py -3 tools/check_preview.py $zip $expected --run-workers
```

### Herkunft, Lizenzdateien und bekannte Paketwarnungen

Für den Abgleich die ursprünglichen NuGet-Archive aus dem Paketcache des Builds verwenden. Die Python-Prüfung arbeitet lokal. Das PowerShell-Skript prüft die NuGet-Signaturen mit lokalem Sperrlistenstand und lädt die öffentlichen [NuGet-Sicherheitshinweise](https://learn.microsoft.com/en-us/nuget/api/vulnerability-info) für den Versionsvergleich. Dafür braucht es das beim Build verwendete .NET SDK und Internetzugang. Das ZIP wird nicht hochgeladen.

```powershell
py -3 -B tools/audit_preview.py $zip $expected
py -3 -B tools/check_preview_privacy.py $zip $expected
pwsh -NoProfile -File tools/review-preview-packages.ps1 -Archive $zip -ExpectedSha256 $expected
```

Zusätzlich die [native Prüfung mit LLVM](WINDOWS-NATIVE-REVIEW.md#wiederholung-ohne-internet) durchführen. Die genauen Windows-Dateien, Architekturzuordnungen und zwölf Quellstichproben stehen in [windows-native.json](preview/windows-native.json). Bei einem Update können auch eingebettete Lizenzen und Dateiausnahmen wechseln.

Der Datenschutztest führt beide Hilfsprogramme aus. Er prüft das Archiv auf ausgewählte private Muster und testet Supportdateien, Rohdatenexport, Sicherung vor dem Löschen und Wiederherstellung mit synthetischen Testdaten. Nur für den eigenen geprüften Build ausführen. [Daten und Sicherungen](BACKUP-AND-PRIVACY.md) bleiben privat.

In einem frischen Windows-Gast ohne Adapter, Treiber und separat installierte .NET-10-Laufzeit das ZIP prüfen, entpacken, **AutoDiag.Desktop.exe** starten und das SET-Beispiel sowie den regulären Programmabschluss testen. Erwartet werden eine abweichende und elf gleiche Spuren mit Kennzeichnung **SIMULATION**. Beide Hilfsprogramme müssen auch dort den Offline-Status liefern.

Der [Prüfbericht zu 0.9.27-preview.1](WINDOWS-PREVIEW-REVIEW.md) gilt nur für das ältere ZIP. Dieses wegen der damaligen SQLite- und libpng-Befunde zurückhalten. Preview 2 wegen unvollständiger Urheberangaben zurückhalten. Auch [Preview 3](WINDOWS-PREVIEW-3-REVIEW.md) bleibt zurückgestellt. Dort fehlen einzelne native Hinweise und die Ausnahmen für die Windows-Laufzeit. Für Preview 4 gelten der [native Prüfbericht](WINDOWS-NATIVE-REVIEW.md) und die [aktuellen Testergebnisse](CODEX-STATUS.md).

## Übergabe für GitHub

- Geplanter Tag `v0.9.27-preview.4`, Kennzeichnung **Pre-release**. Keine Markierung als stabile oder neueste Version.
- Der lokale Ordner `artifacts/AutoDiag-0.9.27-preview.4-win-x64/` enthält ZIP, `.zip.sha256`, `release-draft.md` als Beschreibung und `unpacked/` zur Prüfung. Nur ZIP und Prüfsummendatei als Assets vorsehen. Der [Entwurf](preview/github.md) erhält beim Paketbau Dateiname, Größe und Prüfsumme.
- Die Zuordnung von Commit, Binärdateien und geplantem Tag vor Freigabe prüfen. Bei einem neuen Build Prüfsumme, Text und Tests erneuern. Keine privaten Prüfprotokolle, Staging-Ordner oder [Entwicklungspakete](LOCAL-PACKAGE.md) verteilen.
- Der Komponentenabgleich erfasst auch native Dateien, kann aber eingebettete Bibliotheken und deren Lizenzpflichten nicht vollständig beurteilen. Alle [Release-Gates](RELEASE-GATES.md) separat prüfen. Prüfsummen ersetzen keine Codesignatur.
- Weder Paketbau noch Prüfung erzeugen Tags, Uploads oder GitHub-Entwürfe. Dafür ist eine ausdrückliche Freigabe des Eigentümers erforderlich.
