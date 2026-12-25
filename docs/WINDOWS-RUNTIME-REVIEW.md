# Windows-Laufzeit · Lizenz und Herkunft · 17.12.2026

**Ergebnis für das ungeänderte [Preview-4-ZIP](WINDOWS-NATIVE-REVIEW.md).** Die Microsoft-Bedingungen erlauben grundsätzlich die Weitergabe von Objektcode als Bestandteil einer eigenen Anwendung. Für den vorgesehenen öffentlichen ZIP-Download ist die Erfüllung der Bedingungen bisher nicht nachgewiesen. AutoDiags eigener Quellcode bleibt MIT. Keine Veröffentlichung und keine Annahme von Vertragsbedingungen im Namen anderer.

## Was AutoDiag selbst braucht

| Komponente | Aufgabe | Relevanz für AutoDiag |
|---|---|---|
| System.Text.Json | Eigene JSON-Dateien, Sitzungen, Berichte und CLI | Wird bereits verwendet, zum Beispiel in [Diagnostics.cs](../src/OBDetektiv.Core/Diagnostics.cs) und [ElmEvidence.cs](../src/OBDetektiv.Core/ElmEvidence.cs). Keine direkte RapidJSON-Abhängigkeit im C#-Code. |
| RapidJSON | Nativer .NET-Host, unter anderem Startkonfiguration und Abhängigkeitslisten | Die Dateien für `hostfxr.dll` und `hostpolicy.dll` enthalten Prüfsummen der eingebauten Header. Das geschieht auf einer anderen Ebene als die Verarbeitung der Diagnosedaten in C#. Ein Austausch des C#-Serialisierers würde den Host nicht ändern. |
| MsQuic | [QUIC-Transport, etwa für HTTP/3](https://learn.microsoft.com/en-us/dotnet/fundamentals/networking/quic/quic-overview) | Microsoft liefert die Bibliothek in der Windows-Laufzeit mit. Kein Aufruf von QUIC oder HTTP/3 in der geprüften AutoDiag-Anwendung. Das Vorhandensein der DLL belegt keine Netzwerkverbindung. |
| zlib-ng und zlib | Datenkompression in der .NET-Laufzeit und separat im Grafikpaket | `System.IO.Compression.Native.dll` enthält zlib-ng. SkiaSharp hat eine eigene zlib 1.4, unter anderem relevant für [PNG-Kompression](https://www.w3.org/TR/png-3/). Kein direkter zlib-Aufruf im eigenen C#-Code. ZIP-Erstellung bei der Paketpflege läuft separat über Python. |

Beim GD101 nutzt [ELM327](../src/OBDetektiv.Cli/ElmWindows.cs) den seriellen Port über System.IO.Ports. Der [J2534-Weg](../src/OBDetektiv.J2534/Drivers.cs) benötigt die passende native Herstellerbibliothek im richtigen Prozess. Keiner dieser Diagnosewege verlangt QUIC oder RapidJSON als Adapterprotokoll. Weitere native Komponenten der Anwendung bleiben relevant, etwa SQLite, Grafik und Textdarstellung. Die Prüfung umfasst keine Herstellerinterna.

## Welche Bedingungen gelten für die Weitergabe?

[Microsofts Zuordnung für Windows](https://github.com/dotnet/core/blob/3e3ae8f925f839e60c74295b871de8b95b5b5baf/license-information-windows.md) nennt `coreclr.dll` und die nativen DiaSymReader. Im ZIP gibt es jeweils drei Kopien. Die [allgemeine Übersicht](https://github.com/dotnet/core/blob/3e3ae8f925f839e60c74295b871de8b95b5b5baf/license-information.md) umfasst Runtime-Pakete und eigenständig ausgelieferte Anwendungen. Die beiden Runtime-NuGet-Archive deklarieren hingegen MIT. Diese Angabe genügt nicht, um die ausdrücklich benannten Ausnahmen auszuschließen.

**Abgleich der Vertragsfassungen.** Die [offiziellen Laufzeitarchive](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json) für Windows x64 und x86 in Version 10.0.16 haben denselben [Lizenztext](preview/upstream/DotNet-Windows-10.0.16.txt). Er stimmt nach Normalisierung des Leerraums mit der [Fassung im konkreten Microsoft-Quellstand](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/runtime/src/installer/pkg/LICENSE-MSFT.TXT) überein. Alle 560 verglichenen Laufzeitdateien im ZIP sind bytegleich mit den Microsoft-Dateien. Der Bezug der Dateien über NuGet bleibt davon unberührt. Es lässt sich daraus keine rechtliche Rangfolge der Fassungen ableiten.

Die [Webfassung der .NET Library License](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm), die Lizenz der Windows-Archive und die [DiaSymReader-Bedingungen](preview/upstream/DiaSymReader-Native.txt) unterscheiden sich im Wortlaut. Für die Planung sind folgende gemeinsame und zusätzliche Punkte aus Abschnitt 3 zu beachten.

| Thema | Konsequenz für ein öffentliches ZIP mit Laufzeit |
|---|---|
| Zulässige Form | Objektcode zusammen mit der eigenen Anwendung. Keine eigenständige Weitergabe der Laufzeit als Bestandteil unseres Angebots. Die Archivfassung verlangt eine wesentliche eigene Hauptfunktion. Die Diagnoseanwendung bringt diese Funktion nach technischer Einschätzung mit. |
| Empfänger | Externe Endnutzer und Weiterverteiler müssen Schutzbedingungen zustimmen, die Microsofts Anforderungen mindestens entsprechen. Die bisherige Beschreibung, die MIT-Datei und bloßes Beilegen von Lizenztexten dokumentieren keine solche Zustimmung. Ein bestimmter Klickdialog ist im geprüften Abschnitt nicht vorgeschrieben. |
| Eigene Rechtehinweise | Die Archivfassung verlangt einen gültigen eigenen Urheberhinweis am Programm. Der vorhandene [MIT-Text](../LICENSE) nennt die Mitwirkenden. Rechteinhaber, Gültigkeit und sichtbare Platzierung vor Auslieferung prüfen. Microsofts Urheber-, Marken- und Patenthinweise erhalten. |
| Freistellung | Die Weitergabe ist mit Verteidigungs- und Freistellungspflichten gegenüber Microsoft verbunden. Die Webfassung enthält eine Einschränkung für Ansprüche ausschließlich wegen unveränderten Microsoft-Codes. Die verglichene Windows-Archivfassung enthält diese Einschränkung in Absatz 3.a.ii nicht. Für die Freigabe keine engere Haftung unterstellen. |
| Marken und Quellcode | Keine Microsoft-Marke im Anwendungsnamen oder Anschein einer Empfehlung. Keine Weitergabe unter unvereinbaren Quellcodepflichten. Die MIT-Rechte am eigenen Code bleiben separat. Die Archivfassung schließt zusätzlich schädliche, irreführende oder rechtswidrige Anwendungen aus. |
| Daten | Bei Nutzung von Erfassungsfunktionen die einschlägigen Informationspflichten einschließlich [Microsoft-Datenschutzhinweisen](https://privacy.microsoft.com/privacystatement) prüfen. Windows-Fehlerberichte separat berücksichtigen. Keine Aussage über die Einstellungen eines konkreten Nutzers. |

**Empfehlung.** Wenn ein direkter GitHub-Download ohne zusätzliches Zustimmungsverfahren gewünscht ist, die [frameworkabhängige Variante](https://learn.microsoft.com/en-us/dotnet/core/deploying/) als eigenen Kandidaten prüfen. Dabei werden die Laufzeiten separat von Microsoft bezogen. Dadurch entfällt die eigene Weitergabe der sechs benannten Dateien. Die übrigen Lizenzen und die SDK-Startprogramme bleiben zu prüfen. Soll der Download auch ohne bereits installierte .NET-Laufzeit sofort starten, vorab die einschlägige Fassung, Empfängervereinbarung und Freistellung für den konkreten Vertriebsweg fachkundig klären. Keine der beiden Varianten wurde zur Veröffentlichung freigegeben.

## Technische Herkunft

Die [festgehaltenen Daten](preview/runtime-evidence.json) enthalten die SHA-512-Werte der Windows-Archive sowie SHA-256, GUID und Alter der passenden Symboldateien. Für die drei Anwendungsordner ergeben sich 187 + 187 + 186 übereinstimmende Dateien. Die Symbole stammen vom [öffentlichen Microsoft-Symbolserver](https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/microsoft-public-symbols). Umsetzungen wurden weder dekompiliert noch in AutoDiag übernommen.

| Abgleich | Ergebnis |
|---|---|
| RapidJSON | Alle 26 im .NET-Quellbaum enthaltenen Header stimmen als Git-Dateiobjekte mit [24b5e7a8](https://github.com/Tencent/rapidjson/tree/24b5e7a8b27f42fa16b96fc70aade9106cf7102f/include/rapidjson) aus der [Versionsdatei](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/runtime/src/native/external/rapidjson-version.txt) überein. Die README-Revision passt zu 21, das Komponentenmanifest zu keinem dieser 26 Header. Beide Architekturen und beide Hosts referenzieren dieselben 25 Header mit passenden SHA-256-Werten nach Umstellung auf CRLF. Kein entsprechender Eintrag für `istreamwrapper.h`. Die optionale ANGLE-Abhängigkeit ist davon getrennt. |
| zlib-ng | Alle 208 im Laufzeitbaum enthaltenen Dateien stimmen mit [42543906](https://github.com/zlib-ng/zlib-ng/tree/425439062b114a0f6cf625022c41d929c7e879f9) aus der [Versionsdatei 2.2.5](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/runtime/src/native/external/zlib-ng-version.txt) überein. Der alternative Stand aus dem [Komponentenmanifest](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/runtime/src/native/external/cgmanifest.json) passt zu 122 von 208. Die PDBs bestätigen 76 von 76 Einträgen für x64 und 80 von 80 für x86 ohne Änderung der Zeilenenden. |
| MsQuic | Beide PDBs enthalten dieselbe Buildkennung `2cae8a93f0b868857718bdcc00d6e47a336e7f02` wie die zugehörigen DLLs. Ein öffentlicher Commit dazu ist unbestätigt. Von je 118 SHA-256-Werten für Dateien unter `src/` passen nach Anpassung der Zeilenenden 99 zu v2.5.11, 107 zu [v2.5.12](https://github.com/microsoft/msquic/releases/tag/v2.5.12), 102 zu v2.5.13 und 83 zu v2.5.14. Keiner ist ein exakter Treffer. Dazu stimmen je 18 Header mit [XDP f23b1fb4](https://github.com/microsoft/xdp-for-windows/tree/f23b1fb4d492d9c20bcd7767bba2278f94355df8) überein. Fünf generierte Builddateien pro Architektur sind kein Teil dieses Vergleichs. |

Der Lizenztext des XDP-Stands ist bytegleich mit der bereits für die HarfBuzz-Daten mitgeführten Microsoft-MIT-Datei. Die Zuordnung zu XDP fehlt im ursprünglichen Paketverzeichnis und ist bei einem neuen eigenständigen Paket zusätzlich auszuweisen.

Die Git-Dateiobjekte und die PDB-Prüfsummen stützen die Versionsdateien für RapidJSON und zlib-ng unabhängig voneinander. Sie beweisen keine eindeutige Git-Historie oder reproduzierbare Kompilierung der Microsoft-Binärdateien. Bei MsQuic sind die Herkunft der Binärdateien und ihre Zuordnung zu den Windows-Laufzeiten bestätigt. Für den exakten Quellstand fehlen ein öffentlicher Buildnachweis oder eine entsprechende Bestätigung von Microsoft. Aus den Unterschieden folgt keine Aussage über Schwachstellen oder eingespielte Korrekturen.

## Vergleich ohne mitgelieferte Laufzeit

Lokaler Versuch aus dem archivierten Buildstand `ee9fdfdc44fcd22b4e72c03082434d7eafd31271` mit denselben drei Release-Publishes wie bei Preview 4, jeweils mit `--self-contained false`. Restore über den vorgefüllten Cache mit leerem lokalem Feed. Die zwei bekannten Grafik-PDBs sowie deren Einträge in der ausgelieferten Kopie der deps.json wurden wie beim regulären Paketbau ausgelassen. Keine DLL wurde manuell entfernt. Fremddateien im Vergleichsordner wurden gegen Preview 4 abgeglichen.

| Eigenschaft | Preview 4 | Frameworkabhängiger Versuch |
|---|---:|---:|
| Programmdateien ohne Lizenz- und Begleitdokumente | 627 | 67 |
| Programmdateien entpackt | 279.298.363 Bytes | 43.828.511 Bytes |
| Kopien von coreclr und DiaSymReader im Programmordner | 6 | 0 |
| Mitgelieferte hostfxr, hostpolicy, MsQuic und .NET-Kompressionsbibliothek | ja | nein |

Die separate Runtime wird weiterhin benötigt. Das [Desktop-Programm bevorzugt für ELM327 den x64-Helfer](../src/OBDetektiv.Desktop/WorkerStartupWorkbench.cs). Ein 32-Bit-J2534-Treiber erfordert den passenden x86-Helfer. Für diesen Versuch standen beide Laufzeiten im Gast separat bereit.

Frische Windows-Sandbox ohne Netzwerk, ohne vorinstalliertes .NET 10 in den geprüften Standardverzeichnissen. Beide offiziellen Runtime-ZIPs und das reine Testarchiv nach SHA-512-Abgleich getrennt entpackt. Laufzeitordner nur über `DOTNET_ROOT_X64` und `DOTNET_ROOT_X86` für die Prüfprozesse zugeordnet. Die Gastprüfung bestätigte Vorbereitung (100), CLI-Status, simulierten SET-Vergleich und temporäre SQLite-Profile für beide Architekturen (200) sowie Avalonia-Signalvergleich mit einer abweichenden und elf gleichen Spuren und regulärem Schließen (300). Die UI lud coreclr aus dem separaten x64-Ordner. Am Messpunkt nach dem Vergleich war msquic.dll nicht in der Modulliste des UI-Prozesses. Das ist eine Momentaufnahme. Kein Test sämtlicher Ausführungspfade, kein Netzwerkmonitoring, keine reale Adapterkommunikation.

Der Vergleichsordner ist ein interner Funktionsversuch ohne Auslieferungsdokumente. Er ist kein Release. Der normale Build bleibt unverändert. Die vorherige Aussage zur offenen Versionszuordnung in `licenses/windows-native.json` im unveränderten Preview-4-ZIP wird durch diesen Bericht ergänzt.

## Nachprüfung

Mit Python 3.11 oder neuer und LLVM im Suchpfad. `$zip` und `$expected` wie in der [Paketprüfung](WINDOWS-PREVIEW.md) setzen. Der Online-Lauf lädt die per SHA-512 referenzierten öffentlichen Windows-Archive und Symboldateien in den privaten Cache, soweit sie fehlen. Er vergleicht Quellarchive im Speicher und Git-Dateiobjekte per öffentlicher GitHub-API. Keine Anwendung, Quellimplementierung oder Fahrzeugdatei wird hochgeladen. Die Prüfroutine führt weder DLLs noch heruntergeladene Quellen aus.

```powershell
$cache = Join-Path $env:LOCALAPPDATA 'AutoDiag/runtime-origin-10.0.16'
py -3 -B tools/audit_runtime_origin.py $zip $expected $cache --online
if ($LASTEXITCODE) { throw 'Online-Abgleich fehlgeschlagen' }
py -3 -B tools/audit_runtime_origin.py $zip $expected $cache
```

Der lokale Lauf prüft die Archive, die Lizenz, die Dateien und die Symbolzuordnungen einschließlich der Anzahl relevanter Quelldateien. Er wiederholt keinen Internetvergleich. Die erwarteten Abweichungen der MsQuic-Tags werden explizit ausgegeben. Ein erfolgreicher Lauf ist keine Bestätigung eines exakten MsQuic-Tags.
