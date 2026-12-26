# Windows-Vorschau lokal vorbereiten

Der [geprüfte, unveröffentlichte Kandidat 0.9.27-preview.7](WINDOWS-PREVIEW-7-REVIEW.md) richtet sich an Interessierte, die OBDetektiv auf Windows 11 x64 offline ausprobieren möchten. Er ist der erste unter dem neuen Namen. Preview 6 hieß noch AutoDiag und enthält die Funktionen seit dem 20.12.2026 nicht. Die Anwendung zeigt die Basisversion 0.9.27. Der Dateiname und die Produktversion der EXE enthalten zusätzlich die Vorabkennung. Das Paket ist unsigniert. Es enthält keine GODIAG-Treiber und keine Aufzeichnungen aus einem Fahrzeug.

**Nur für lokale Tests.** Das bevorzugte ZIP ist frameworkabhängig. Es enthält drei Startprogramme sowie die benötigten Bibliotheken von OBDetektiv, Avalonia, SQLite und weiteren Abhängigkeiten. Die .NET-Laufzeiten bleiben außerhalb des ZIPs. [Prüfbericht zu Preview 6 mit offenen Punkten](WINDOWS-PREVIEW-6-REVIEW.md) und [Vergleich mit der vorherigen Variante](WINDOWS-RUNTIME-REVIEW.md).

## Für den ersten Start

Das ZIP vollständig entpacken und **OBDetektiv-Start.cmd** öffnen. Das Skript startet die beiden Hilfsprogramme mit `runtime-check` und vergleicht Prozessarchitektur und Laufzeitversion. Sind die x64-Voraussetzungen erfüllt, kann der Desktop auch ohne x86 starten. Dafür die Meldung per Tastendruck bestätigen. Später lässt sich **OBDetektiv.Desktop.exe** direkt öffnen. [START-HIER.txt](preview/START-HIER.txt) erklärt das Beispiel auf Deutsch und Englisch. Vorhandene lokale Daten zuvor sichern. Auch die portable Ausgabe verwendet das reguläre Datenverzeichnis unter `%LOCALAPPDATA%\OBDetektiv`.

| Aufgabe | Benötigte Windows-Laufzeit |
| --- | --- |
| Desktop, Offline-Beispiele, ELM327, 64-Bit-J2534 | .NET Runtime 10 x64 |
| 32-Bit-J2534, etwa der geprüfte GODIAG-Treiber | zusätzlich .NET Runtime 10 x86 |

Den jeweils aktuellen 10.0.x-Patch der [.NET Runtime für Windows](https://dotnet.microsoft.com/download/dotnet/10.0) installieren. Die drei Programme verlangen `Microsoft.NETCore.App`. Ein vorhandenes SDK oder die Desktop Runtime kann diese Komponente bereits bereitstellen. Die [Microsoft-Hinweise zum Programmstart](https://learn.microsoft.com/de-de/dotnet/core/runtime-discovery/troubleshoot-app-launch) erklären Architektur und Suchpfade. OBDetektiv lädt nichts herunter.

Für eine reine Prüfung in der Konsole `.\OBDetektiv-Start.cmd --check` ausführen. Code 0 bedeutet beide Architekturen verfügbar, 1 bedeutet nur x64 verfügbar und 2 bedeutet x64 oder Programmdateien fehlen bzw. starten nicht. Fehlschläge können auch durch falsche Suchpfade oder unvollständiges Entpacken entstehen. Die Prüfung bestätigt weder einen installierten Treiber noch eine Verbindung zum Fahrzeug.

## Mit GitHub Actions bauen

Der Workflow [Windows preview package](../.github/workflows/windows-preview.yml) baut das ZIP auf einem frischen Windows-Rechner von GitHub und führt die unten beschriebenen Prüfungen aus. Dazu gehören beide Hilfsprogramme, die Datenschutztests und der Start der Oberfläche mit dem simulierten SET-Beispiel. Bei jedem Pull Request läuft er mit Leserechten und der Prüfnummer 999. Das ZIP wird dabei nicht gespeichert, weil Workflow-Artefakte eines öffentlichen Repositorys für alle abrufbar wären.

Nur nach Freigabe auf dem Branch `main` unter **Actions → Windows preview package → Run workflow** eine noch unbenutzte Vorschaunummer eintragen und **Create a draft release** wählen. Der Entwurf mit ZIP, Prüfsumme und Beschreibung ist für Besucher unsichtbar. Erst **Publish release** auf der Release-Seite veröffentlicht ihn und legt den Tag an. Nur der manuell gewählte Entwurfsjob erhält Schreibrechte. Das Veröffentlichen braucht eine eigene Freigabe. Der Entwurf für Preview 7 liegt bereits vor.

## Für die Paketpflege

Windows 11 x64, PowerShell 7, Git, .NET 10 SDK und Python ab 3.11 verwenden. Die Paketpflege benötigt die zum Build gehörenden NuGet-Pakete und den unveränderten [Apache-2.0-Lizenztext](https://www.apache.org/licenses/LICENSE-2.0.txt) für SQLitePCLRaw. Ein frischer Checkout des geprüften Stands vermeidet lokale Build-Einflüsse. Die folgenden Schritte einzeln ausführen und bei jedem Fehler anhalten.

Für OBDetektiv gelten die neuesten stabilen, gelisteten NuGet-Versionen einschließlich indirekter Abhängigkeiten. [Directory.Packages.props](../Directory.Packages.props) hält die geprüften Versionen fest. Die [Aktualitätsprüfung](../tools/check-nuget.ps1) läuft beim Windows-Paketbau und im Windows-CI-Job. Sie benötigt Zugriff auf nuget.org. Lokal lässt sie sich separat mit `pwsh -NoProfile -File tools/check-nuget.ps1` starten. Ein neuer Paketstand oder eine gemeldete Schwachstelle stoppt die Paketvorbereitung. Dann die zentrale Datei aktualisieren und die Abhängigkeiten samt Lizenzhinweisen und nativen Komponenten erneut prüfen. Für externe Testprojekte außerhalb des Repositorys dieselben zentralen Versionen einbinden und den tatsächlichen Abhängigkeitsbaum vergleichen.

```powershell
dotnet --info
pwsh -NoProfile -File .\validate-offline.ps1
dotnet package list --project OBDetektiv.slnx --vulnerable --include-transitive --no-restore
pwsh -NoProfile -File .\build-windows-preview.ps1 -Preview 7
```

Den ausgegebenen Staging-Pfad als `$work` einsetzen. Das [Herkunftsverzeichnis](preview/sources.json) muss exakt zum NuGet-Paketstand passen. Bei Änderungen zuerst Signaturen prüfen, Paketquellen und Revisionsangaben aus den Originalarchiven abgleichen, die betroffenen Lizenztexte unter `docs/preview/upstream/` bytegenau prüfen und das Verzeichnis nach fachlicher Prüfung aktualisieren. Die Originaldateien sind durch eigene Git-Attribute vor Zeilenende-Konvertierung geschützt. Der Apache-Lizenztext wird durch seinen fest hinterlegten SHA-256-Wert geprüft. Ein bereits vorhandener Kandidatenordner wird nicht überschrieben.

```powershell
$work = Read-Host 'Staging-Pfad'
$apache = Join-Path $work 'Apache-2.0.txt'
Invoke-WebRequest https://www.apache.org/licenses/LICENSE-2.0.txt -OutFile $apache
$references = Read-Host 'Ordner für die beiden App-Host-Pakete'
foreach ($arch in 'x64','x86') {
    $id = "microsoft.netcore.app.host.win-$arch"
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$id/10.0.16/$id.10.0.16.nupkg" -OutFile "$references/host-$arch.nupkg"
}
dotnet nuget verify "$references/host-x64.nupkg" "$references/host-x86.nupkg" --all
py -3 -B tools/pack_preview.py $work $apache --host-packages $references
```

Die [Paketregeln](../tools/preview_framework.py) leiten das Inventar aus dem geprüften Bestand ab und entfernen die beiden vollständigen Runtime-Pakete mit ihren spezifischen Lizenzhinweisen. Die Originalhinweise beider SDK-Vorlagen werden gesondert abgeglichen. Die Hilfsprogramme liegen unter `artifacts/probe-x86` und `artifacts/probe-x64` im ZIP. Der Paketbau gleicht die Dateien mit den drei .deps.json-Dateien ab, prüft Host-Architektur und Version und sucht nach dem lokalen Projekt- und Profilpfad. Er ergänzt die MIT-Lizenz, Hinweise aus den NuGet-Paketen sowie eine CycloneDX-Komponentenliste mit SHA-256-Werten der Builddateien. Er entpackt das Archiv erneut und vergleicht alle Dateiinhalte.

## Paket unabhängig nachprüfen

Nur für den eigenen geprüften Build den SHA-256-Wert aus der Bauausgabe verwenden und die Hilfsprogramme starten. Ohne `--run-workers` prüft das Skript ausschließlich Dateien. Der zusätzliche Lauf entpackt das ZIP in einen temporären Ordner und prüft beide Prozessorarchitekturen mit Status, simuliertem SET-Vergleich und einer eigenen SQLite-Testdatenbank.

```powershell
$name = 'OBDetektiv-0.9.27-preview.7-win-x64'
$zip = ".\artifacts\$name\$name.zip"
$expected = Read-Host 'SHA-256 aus der geprüften Bauausgabe'
py -3 tools/check_preview.py $zip $expected --run-workers
```

### Herkunft, Lizenzdateien und bekannte Paketwarnungen

Für den Abgleich die ursprünglichen NuGet-Archive aus dem Paketcache des Builds verwenden. Die Python-Prüfung arbeitet lokal. Das PowerShell-Skript prüft die NuGet-Signaturen mit lokalem Sperrlistenstand und lädt die öffentlichen [NuGet-Sicherheitshinweise](https://learn.microsoft.com/en-us/nuget/api/vulnerability-info) für den Versionsvergleich. Dafür braucht es das beim Build verwendete .NET SDK und Internetzugang. Das ZIP wird nicht hochgeladen.

```powershell
py -3 -B tools/audit_preview.py $zip $expected
py -3 -B tools/audit_native.py $zip $expected --host-packages $references
py -3 -B tools/check_preview_privacy.py $zip $expected
pwsh -NoProfile -File tools/review-preview-packages.ps1 -Archive $zip -ExpectedSha256 $expected
```

Die native Prüfung benötigt LLVM und beide unveränderten App-Host-Vorlagen. Die ältere Prüfung von DiaSymReader betrifft nur Preview 4. Die genauen Windows-Dateien, Architekturzuordnungen und zwölf Quellstichproben stehen in [windows-native.json](preview/windows-native.json). Bei einem Update können auch eingebettete Lizenzen und Dateiausnahmen wechseln.

Der Datenschutztest führt beide Hilfsprogramme aus. Er prüft das Archiv auf ausgewählte private Muster und testet Supportdateien, Rohdatenexport, Sicherung vor dem Löschen und Wiederherstellung mit synthetischen Testdaten. Nur für den eigenen geprüften Build ausführen. [Daten und Sicherungen](BACKUP-AND-PRIVACY.md) bleiben privat.

Im isolierten Windows-Gast zuerst das [Prüfskript für die Laufzeiten](../tools/test-preview-runtimes.ps1) wie im [Prüfbericht](WINDOWS-PREVIEW-6-REVIEW.md) ausführen. Anschließend den Start ohne x86, das SET-Beispiel und den regulären Programmabschluss testen. Erwartet werden eine abweichende und elf gleiche Spuren mit Kennzeichnung **SIMULATION**. Mit beiden Laufzeiten müssen auch beide Hilfsprogramme den Offline-Status liefern.

Der [Prüfbericht zu 0.9.27-preview.1](WINDOWS-PREVIEW-REVIEW.md) gilt nur für das ältere ZIP. Dieses wegen der damaligen SQLite- und libpng-Befunde zurückhalten. Preview 2 wegen unvollständiger Urheberangaben zurückhalten. Auch [Preview 3](WINDOWS-PREVIEW-3-REVIEW.md) bleibt zurückgestellt. Dort fehlen einzelne native Hinweise und die Ausnahmen für die Windows-Laufzeit. Für Preview 4 gelten der [native Prüfbericht](WINDOWS-NATIVE-REVIEW.md) und die [aktuellen Testergebnisse](CODEX-STATUS.md).

## Übergabe für GitHub

- Geplanter Tag `v0.9.27-preview.7`, Kennzeichnung **Pre-release**. Keine Markierung als stabile oder neueste Version.
- Der lokale Ordner `artifacts/OBDetektiv-0.9.27-preview.7-win-x64/` enthält ZIP, `.zip.sha256`, `release-draft.md` als Beschreibung und `unpacked/` zur Prüfung. Nur ZIP und Prüfsummendatei als Assets vorsehen. Der [Entwurf](preview/github.md) erhält beim Paketbau Dateiname, Größe und Prüfsumme.
- Die Zuordnung von Commit, Binärdateien und geplantem Tag vor Freigabe prüfen. Bei einem neuen Build Prüfsumme, Text und Tests erneuern. Keine privaten Prüfprotokolle, Staging-Ordner oder [Entwicklungspakete](LOCAL-PACKAGE.md) verteilen.
- Der Komponentenabgleich erfasst auch native Dateien, kann aber eingebettete Bibliotheken und deren Lizenzpflichten nicht vollständig beurteilen. Alle [Release-Gates](RELEASE-GATES.md) separat prüfen. Prüfsummen ersetzen keine Codesignatur.
- Die Skripte für Paketbau und Prüfung erzeugen keine Tags, Uploads oder GitHub-Entwürfe. Nur der von Hand gestartete Workflow mit gewählter Option legt einen Entwurf an. Dafür und für die Veröffentlichung ist eine ausdrückliche Freigabe des Eigentümers erforderlich.
