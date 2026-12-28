# Windows-Vorschau 7 · Prüfstand vom 26. Dezember 2026

**Unveröffentlicht.** Der [Paketlauf](https://github.com/mburgst/OBDetektiv/actions/runs/51817409205) baute die erste OBDetektiv-Vorschau für Windows 11 x64 aus [d1eeead](https://github.com/mburgst/OBDetektiv/commit/d1eeead38b1c434862c8d8ab6419841e31de280e). Das ZIP benötigt eine separat installierte .NET-10-Laufzeit. Der Entwurf enthält die zweisprachige Startanleitung, die Versionsnummer, das ZIP und die separate SHA-256-Datei.

## Erneute Prüfung des vorhandenen Pakets

| Prüfung | Beobachtung |
| --- | --- |
| Identität | Die Prüfsumme über das heruntergeladene ZIP stimmt mit dem Asset-Digest, der Prüfsummendatei und dem Entwurf überein. |
| Inhalt | 115 Einträge mit der entpackten Kopie verglichen, 68 Hashwerte im Komponentenverzeichnis geprüft. |
| Herkunft | 26 NuGet-Pakete, 46 zugeordnete Dateien, 22 Build-Ausgaben und 31 ergänzende Lizenzdateien im automatischen Abgleich. Der Paketcheck fand keine Treffer im abgefragten Hinweisbestand. |
| Native Komponenten | Drei App-Hosts mit Vorlagen verglichen. Prüfung der sechs erfassten nativen Pfade, ANGLE und ausgewählter Objektverweise für Skia und HarfBuzz bestanden. |
| Start und Daten | Mit installierter .NET Runtime 10.0.16 unter x64 und x86 liefen Startprüfung, CLI-Status, SET-Simulation und SQLite-Test. Die Datenschutzprüfungen einschließlich Export, Ablehnung, Sicherung und Wiederherstellung bestanden für beide Architekturen mit synthetischen Daten. |

Die [Prüfbefehle](WINDOWS-PREVIEW.md) stehen bei der Paketpflege. Bei einem neuen Build sind die Ergebnisse erneut zu ermitteln. Die Prüfsummendatei ersetzt keine Codesignatur.

## Isolierte Windows-Prüfung genau dieses ZIPs

Am 26. Dezember 2026 wurde das unveränderte ZIP mit SHA-256 `889f36d534f6894a7005c291711bd0bcef5689c26c872ba630245cddb2bf76e2` in zwei frischen Windows-Sandbox-Umgebungen geprüft. Beide Gäste hatten kein Netzwerk und zu Beginn keine .NET-Installation. Die zugeordneten Eingabedateien waren schreibgeschützt. Die Laufzeitdateien wurden vor der Verwendung gegen die SHA-512-Werte der .NET-10.0.16-Distributionen geprüft.

| Gast | Automatisch beobachtetes Ergebnis |
| --- | --- |
| Installierte Laufzeiten | Nach Installation der x64- und x86-Laufzeit im Gast bestand [der Desktoptest](../tools/test-preview-desktop.ps1) mit `-Installed -TestHistory`. Der Starter verwendete die installierte Laufzeit. Der simulierte SET-Vergleich meldete eine abweichende und elf gleiche Spuren. Die synthetische Wartungsnotiz war in Original, Backup und Wiederherstellung lesbar. Die Sicherung blieb bytegleich. Das Fenster schloss mit Exitcode 0. |
| Getrennte Laufzeitverzeichnisse | [Der Starttest](../tools/test-preview-runtimes.ps1) ergab den erwarteten Fehlercode 2 ohne Laufzeit sowie mit x86 allein. Mit x64 allein oder falsch zugeordnetem x86-Verzeichnis ergab er 1, mit beiden passenden Laufzeiten 0. Die reine Startprüfung öffnete kein Diagnosefenster. |

Die automatisierten Tests decken einen Teil des [Windows-Klicktests](WINDOWS-KLICKTEST.md) ab. Die visuelle Beurteilung von Größenänderungen, DPI-Skalierung und Bedienung bleibt offen. Der neuere lokale Entwicklungsstand und seine Korrekturen sind nicht Teil dieses Pakets.

## Dateiinventar und Herkunft

[Das zusätzliche CycloneDX-Inventar](../tools/distribution_sbom.py) wurde lokal außerhalb des ZIPs erstellt. Es enthält 115 Dateien mit SHA-256, einschließlich Lizenztexten und eingebettetem Inventar, sowie 31 Bibliothekseinträge. Alle 46 ausgelieferten Paketdateien sind mit ihren NuGet-Komponenten verknüpft. Die sechs nativen Pfade und drei App-Hosts sind gekennzeichnet. Die JSON-Struktur wurde mit der [CycloneDX-1.6-Schemaversion](https://github.com/CycloneDX/specification/tree/1.6/schema) geprüft. Das Inventar ist keine Freigabe. Die Zusammensetzung ist wegen nicht abschließend belegter statisch eingebundener Bibliotheken als unvollständig markiert.

Die signierte Paketdatei `SQLitePCLRaw.bundle_e_sqlite3/3.0.5` enthält Metadaten und eine README. Ihr Manifest nennt das Repository, aber keinen Commit. Der [Upstream-Tag v3.0.5](https://github.com/ericsink/SQLitePCL.raw/releases/tag/v3.0.5) zeigt auf `ed046114d5a30534e13294d94d78eb73de896ad4`. Das getrennte Konfigurationspaket derselben Version nennt `96043b8cff323f21919df86a431c136655d81b4a`. Keiner dieser Werte ist als Bau-Commit des Bundles nachgewiesen. Das Inventar behält diesen Punkt als offen bei. Die SQLite-Quelldateikennung wurde dagegen in allen drei ausgelieferten SQLite-Binärdateien abgeglichen.

## Bis zur Veröffentlichung offen

Das ZIP ist unsigniert. Die manuelle Windows-Abnahme, unabhängige Prüfung von Lizenzen, Herkunft, nativen Unterkomponenten und Datenschutz sowie eine ausdrückliche Veröffentlichungsfreigabe stehen aus. Die Prüfungen decken weder die Kommunikation mit einem GD101 noch die Diagnose am Q5 ab. Siehe [Freigabekriterien](RELEASE-GATES.md).
