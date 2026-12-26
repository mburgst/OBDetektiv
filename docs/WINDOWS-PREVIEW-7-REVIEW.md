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

## Bis zur Veröffentlichung offen

Das ZIP ist unsigniert. Die manuelle Windows-Abnahme, unabhängige Prüfung von Lizenzen, Herkunft, nativen Unterkomponenten und Datenschutz sowie eine ausdrückliche Veröffentlichungsfreigabe stehen aus. Die Prüfungen decken weder die Kommunikation mit einem GD101 noch die Diagnose am Q5 ab. Siehe [Freigabekriterien](RELEASE-GATES.md).
