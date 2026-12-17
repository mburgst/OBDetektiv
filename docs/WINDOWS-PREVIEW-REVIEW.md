# Windows-Prüfbericht · 0.9.27-preview.1

**Stand 17.12.2026 · Keine Freigabe empfohlen.** Die Offline-Funktionen laufen im frischen Windows-Gast. Vor der Weitergabe sind insbesondere die native SQLite-Bibliothek im x86-Paket und die mitgelieferte Grafikbibliothek zu klären. Der geprüfte Kandidat blieb unverändert.

| Merkmal | Wert |
| --- | --- |
| Anwendung | c5f16b5, Windows x64, selbstständig mit .NET 10.0.16 |
| Paket | `AutoDiag-0.9.27-preview.1-win-x64.zip` · 120.111.270 Bytes |
| SHA-256 | `4aa9e2bd00855cf9dceb37f34855d4ddba075aa22c750ac6857dc2b0ab3a8ab1` |
| Umfang | 643 Dateien, davon 625 Builddateien, 30 Komponenten auf Projekt- und Paketebene |
| Signierung | Keine Codesignatur von AutoDiag. Die NuGet-Signaturen betreffen nur die Zulieferpakete. |

## Windows-Sandbox

Frischer Gast über die [Windows-Sandbox-CLI](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-cli) mit deaktiviertem Netzwerk, virtueller GPU, Audio- und Videoeingabe, Drucker- und Zwischenablagenumleitung. Einziger eingebundener Ordner schreibgeschützt mit einer Kopie des ZIP. Die Gastprüfungen liefen im Kontext des angemeldeten Benutzers. Das ZIP wurde im Gast mit PowerShell und der Windows-ZIP-Bibliothek in einen Pfad mit Leerzeichen entpackt.

| Kontrolle | Tatsächlich beobachtet |
| --- | --- |
| Voraussetzung | Keine aktive Netzwerkschnittstelle außer Loopback, kein `dotnet.exe` im Suchpfad, kein .NET 10 unter den beiden Standardpfaden für Programme |
| Identität | SHA-256 im Gast gleich dem Sollwert, 643 Dateien nach dem Entpacken |
| Hilfsprogramme | x86 und x64 melden jeweils die erwartete Architektur, Version 0.9.27 und `read-only-development`. Jeweils `gra-cycle demo set` mit Quelle Simulation, 1 Abweichung und 11 Übereinstimmungen. Je eine temporäre SQLite-Datenbank mit synthetischem Profil angelegt |
| Desktop | `AutoDiag.Desktop.exe` zeigte das AutoDiag-Fenster und lud `coreclr.dll` aus dem Paket. Windows UI Automation wählte „Signalvergleich“ und betätigte „Vergleich simulieren“. Anzeige **SIMULATION**, 1 verschieden, 11 gleich, 0 lückenhaft, 0 gesperrt. Reguläres Schließen mit Exit 0 |

Die Sandbox wurde danach beendet und die leere Instanzliste bestätigt. Die privaten Gastskripte meldeten nach allen jeweiligen Bedingungen die vereinbarten Prüfkennungen 100, 200 und 300. Der erste Aufruf traf auf eine noch nicht verfügbare Windows-Anmeldung. Eine vorzeitige Workerprüfung brach wegen unvollständiger Entpackung vor dem Programmstart ab. Beide Prüfungen wurden nach Erreichen der jeweiligen Voraussetzung erfolgreich wiederholt. Kein Adapter, Treiberaufruf oder Fahrzeug. Die Prüfung umfasst weder das Verhalten einer aus dem Internet heruntergeladenen Datei unter SmartScreen noch alle Windows-Konfigurationen oder die manuelle Abnahme weiterer Bedienabläufe.

## Abgleich von Dateien und Lizenzen

Die Prüfung vergleicht die drei .deps.json-Dateien, die CycloneDX-Liste und die originalen .nupkg-Archive. Alle 604 externen Dateien ließen sich nach Dateiname und SHA-256 dem jeweils deklarierten Paket zuordnen. Weitere 21 Dateien sind eigene Bauausgaben der drei Programme, einschließlich der von .NET erzeugten Startdateien und Laufzeitkonfigurationen. Für diese 21 Dateien wurde kein unabhängiger bitidentischer Neubau nachgewiesen.

| Pakete | Prüfung |
| --- | --- |
| 20 × MIT | Avalonia-Pakete außer ANGLE, HarfBuzzSharp, SkiaSharp, MicroCom.Runtime, Microsoft.Data.Sqlite, .NET-Laufzeiten beider Architekturen, System.IO.Ports und Tmds.DBus.Protocol. Paketbezogene Rechtehinweise und MIT-Text vorhanden |
| 4 × Apache-2.0 | SQLitePCLRaw-Pakete mit Rechtehinweisen und geprüftem [Apache-Lizenztext](https://www.apache.org/licenses/LICENSE-2.0.txt). Der [SQLite-Kern](https://www.sqlite.org/copyright.html) wird vom Projekt als Public Domain ausgewiesen |
| 1 × eigene Lizenzdatei | Avalonia.Angle.Windows.Natives. Die ANGLE-Datei mit den drei BSD-Bedingungen liegt unverändert bei |

Alle 13 gefundenen Lizenz- und Hinweisdateien der NuGet-Archive sind im ZIP bytegleich und im Hinweisverzeichnis aufgeführt. Die MIT-Lizenz für AutoDiag ist separat vorhanden. Die Liste der NuGet-Pakete erfasst statisch eingebundene Teilbibliotheken noch nicht als eigenständige Komponenten. Die Übernahme vorhandener Hinweise ersetzt keine unabhängige Prüfung ihrer Vollständigkeit, insbesondere bei ANGLE, Skia und den .NET-Runtimes. Auch die Prüfung der Herkunft eigener Inhalte über die gesamte Historie bleibt offen.

## Prüfung der NuGet-Sicherheitsmeldungen

[dotnet nuget verify --all](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-nuget-verify) hat für alle 25 Paketarchive die Signaturen erfolgreich geprüft. Die Sperrlistenprüfung verwendete den lokalen Cache ohne Online-Aktualisierung. Das ist keine frische Online-Bestätigung des Zertifikatstatus. Die Abfrage der Solution mit `dotnet package list --vulnerable --include-transitive` meldete keine Treffer.

Der zusätzliche Abgleich verwendete die [NuGet-Advisory-Daten](https://learn.microsoft.com/en-us/nuget/api/vulnerability-info) mit Basisstand vom 12.12.2026 und Aktualisierungsstand vom 17.12.2026 um 11:31 UTC. Für die IDs der 25 tatsächlich ausgelieferten Fremdpakete einschließlich der Laufzeitpakete wurden 284 gemeldete Versionsbereiche ausgewertet. Keine der 25 konkreten Versionen lag in einem dieser Bereiche. Das Ergebnis gilt für den abgefragten Datenbestand und die Paketebene.

[Wiederholung der Prüfungen](WINDOWS-PREVIEW.md#herkunft-lizenzdateien-und-bekannte-paketwarnungen) mit `tools/audit_preview.py` und `tools/review-preview-packages.ps1`. Das erste Werkzeug vergleicht den erwarteten ZIP-Hash, Archivdateien, Build-Manifeste, Paketinhalt und Hinweise. Das zweite prüft die Paket-Signaturen und vergleicht lokal mit den öffentlichen Sicherheitshinweisen. Keines der Werkzeuge übermittelt das Paket an Dritte.

## Datenschutz und Grenzen

Alle 643 entpackten Dateien wurden auf typische Windows-Profil- und Projektpfade, private PEM-Schlüssel, ausgewählte Tokenmuster, ausgewählte Audi-/VW-FIN-Präfixe und SQLite-Datenbankköpfe geprüft. Keine Treffer im Inhalt. Sechs auffällige Dateinamen erwiesen sich als die drei Kopien von Microsoft.Data.Sqlite.dll und SQLitePCLRaw.batteries_v2.dll. Keine aufgefundenen Herstellertreiber, privaten Datenbanken, Debugdateien oder Diagnoseprotokolle. Diese Stichwort- und Musterprüfung kann unbekannte Formate und sensible Daten in Exporten nicht ausschließen.

## Sicherheitsbefunde

1. **SQLite x86 vor Verteilung korrigieren.** Alle drei e_sqlite3.dll enthalten die SQLite-Kennung 3.54.0 vom 09.10.2026 mit Source-ID `be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`. Die PE-Kennung des x86-Hilfsprogramms für diese Bibliothek ist 0x014C. Laut [SQLite 3.54.1](https://www.sqlite.org/releaselog/3_54_1.html) wurde ein möglicher Heap-Pufferüberlauf auf 32-Bit-Builds behoben. Die beiden x64-Kopien sind von diesem konkreten Fehler ausgenommen. Eine Auslösung in AutoDiag wurde weder versucht noch nachgewiesen. Für den Nachfolger eine korrigierte, lizenzgeprüfte Paketkombination auswählen und den tatsächlich eingebundenen SQLite-Stand auf beiden Architekturen kontrollieren. Danach insbesondere Datenbankmigration, Backup und Wiederherstellung testen.
2. **SkiaSharp.NativeAssets.Win32 2.88.9 prüfen und aktualisieren.** Die native libSkiaSharp.dll enthält libpng-Diagnosetexte und die Versionszeichenfolge 1.6.40. Diese liegt im Bereich eines [libpng-Sicherheitshinweises](https://github.com/pnggroup/libpng/security/advisories/GHSA-7wv6-48j4-hj3g). Auch das [SkiaSharp-Projekt](https://github.com/mono/SkiaSharp/issues/3426) dokumentiert den Aktualisierungsbedarf. Die Zeichenfolge belegt weder die einkompilierten Funktionen noch den Patchstand. Im geprüften Desktopcode wurde die eingebettete AutoDiag-Grafik gefunden, kein direkter Import beliebiger Nutzer-PNGs. Die Erreichbarkeit über Framework-Funktionen bleibt offen. Kompatible Avalonia-/SkiaSharp-Versionen mit belegtem nativem Patchstand prüfen und die Oberfläche erneut testen.
3. **Weitere native Abhängigkeiten.** libHarfBuzzSharp.dll enthält die Versionszeichenfolge 8.3.1. Der [HarfBuzz-Hinweis](https://github.com/harfbuzz/harfbuzz/security/advisories/GHSA-f6q6-4vjq-m6j7) nennt keinen betroffenen Versionsbereich. av_libglesv2.dll meldet ANGLE 2.1.25606 mit Commit-Präfix cb8b4e1307a9. Diese Hinweise allein ermöglichen keine Entwarnung. Eingebettete Bibliotheken, konkrete Buildoptionen und Sicherheitskorrekturen mit den jeweiligen Lieferanteninformationen abgleichen.

## Kandidaten für den nächsten Build

Es wurden nur öffentliche Paketmetadaten und Dateien geprüft. Keines dieser Pakete wurde in das Projekt eingebunden oder als Teil von AutoDiag ausgeführt.

- **Datenbank.** Das NuGet-Manifest von [SQLitePCLRaw.bundle_e_sqlite3 3.0.5](https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlite3/3.0.5) verweist auf SQLitePCLRaw.config.e_sqlite3 und SQLite ab 3.53.4. Für den Umstieg den aufgelösten Stand explizit kontrollieren. Die Pakete [SQLite 3.55.0](https://www.nuget.org/packages/SQLite/3.55.0) und [SourceGear.sqlite3 3.55.0](https://www.nuget.org/packages/SourceGear.sqlite3/3.55.0) enthalten bytegleiche e_sqlite3.dll für win-x86 und win-x64 sowie dieselbe LICENSE.txt mit Public-Domain-Hinweis. Die Bibliotheken enthalten die Kennung 3.55.0 vom 07.12.2026. Nur eine passende Lieferkette wählen. Vor einer Umstellung die Kompatibilität mit Microsoft.Data.Sqlite und die Behandlung der neuen Paketlizenzdatei im Paketbau prüfen.
- **Oberfläche.** Auch [Avalonia.Skia 11.3.24](https://www.nuget.org/packages/Avalonia.Skia/11.3.24) nennt SkiaSharp 2.88.9 als Mindestversion. Ein einzelnes Avalonia-Patchupdate garantiert daher keine Lösung. [Avalonia.Skia 12.2.2](https://www.nuget.org/packages/Avalonia.Skia/12.2.2) nennt SkiaSharp 3.119.4. Die x64- und x86-Dateien aus [SkiaSharp.NativeAssets.Win32 3.119.4](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Win32/3.119.4) enthalten die Zeichenfolge 1.6.58. Das ist ein Anhaltspunkt für einen Vergleichsbuild. Vor der Entscheidung die tatsächlichen nativen Versionen und weiteren Meldungen prüfen. Die Kompatibilität von Avalonia 12 mit AutoDiag ist offen.

### Nachprüfung der Grafikabhängigkeit am 17.12.2026

Für Windows x64 nennt [Avalonia.Skia 12.2.2](https://www.nuget.org/packages/Avalonia.Skia/12.2.2) SkiaSharp ab 3.119.4. Bei dieser Mindestversion liegt der gefundene libpng-Stand 1.6.58 oberhalb der [Korrektur in 1.6.51](https://github.com/pnggroup/libpng/security/advisories/GHSA-7wv6-48j4-hj3g). Ein anderer Hinweis, [CVE-2026-46675](https://github.com/pnggroup/libpng/security/advisories/GHSA-qvg3-h654-xq3j), reicht jedoch bis einschließlich 1.6.58. Die Korrektur ist in 1.6.59 enthalten. Der Hersteller grenzt die betroffenen Leseverfahren ein. Weder der Versionshinweis allein noch das Paketmanifest belegen eine Betroffenheit von AutoDiag. Für den nächsten Build die tatsächlich aufgelöste native Bibliothek und die relevanten Lesewege prüfen.

Die aktuelle [.NET-10-Laufzeit 10.0.16](https://dotnet.microsoft.com/en-us/platform/support/policy) ist bereits im Kandidaten enthalten. In den Win-x64- und Win-x86-Laufzeitpaketen wurde in den DLL- und EXE-Dateinamen und -Inhalten keine ASCII-Kennung für libpng gefunden. Der konkrete Fund liegt in libSkiaSharp.dll. Das Aktualisieren der .NET-Laufzeit allein ändert diese Paketabhängigkeit nicht.

Das ZIP wurde weder signiert noch veröffentlicht. Für einen geänderten Build sind Hash, Inventar, Gastprüfung und [Freigabekriterien](RELEASE-GATES.md) erneut zu prüfen.
