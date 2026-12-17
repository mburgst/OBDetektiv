# Native Bibliotheken der Windows-Vorschau · 17.12.2026

**Nachtrag** · Der [Laufzeitabgleich](WINDOWS-RUNTIME-REVIEW.md) konkretisiert die Weitergabebedingungen, belegt die übernommenen RapidJSON- und zlib-ng-Dateien und grenzt MsQuic anhand der Microsoft-Symbole ein. Die folgenden Befunde beschreiben den ursprünglichen Stand von Preview 4.

**Keine Freigabe zur Weitergabe.** Die Ergebnisse ergänzen den [Prüfbericht zu Preview 3](WINDOWS-PREVIEW-3-REVIEW.md). Sie betreffen die Windows-Pakete mit .NET 10.0.16, Avalonia 12.2.2, SkiaSharp 4.159.0, HarfBuzzSharp 15.0.0.100 und SQLite 3.55.0. Der eigene AutoDiag-Code bleibt MIT-lizenziert. Es gab keinen Zugriff auf Fahrzeug, Adapter oder Treiber.

| Prüfobjekt | Befund |
|---|---|
| Archiv | `AutoDiag-0.9.27-preview.4-win-x64.zip` mit 122.726.771 Bytes aus `ee9fdfdc44fcd22b4e72c03082434d7eafd31271` |
| SHA-256 | `378c518903ea4f216c6a5ced4c0dcbb239266b7be9e73ee6d8f5079fbcc82b8f` |
| Gegenüber Preview 3 | 13 zusätzliche Dateien, keine entfernt. Zwölf neue Originaltexte und ein natives Verzeichnis. Alle 606 ausgelieferten Fremddateien unverändert. |
| Prüfungen | 678 ZIP-Einträge, 627 Nutzdateihashes, 28 NuGet-Archive, 13 Paket-Hinweisdateien, 31 ergänzende Originaldateien und drei SQLite-Kennungen geprüft. 283 Versionsbereiche der NuGet-Hinweise ohne Treffer. Kein vollständiger Abgleich statisch eingebetteter Komponenten mit Sicherheitsmeldungen. |
| Gegenproben | Prüfer wies Änderungen am skcms- und xxHash-Text, eine veränderte coreclr.dll und eine fehlende CycloneDX-Ausnahme ab. Zwei synthetische Regressionstests decken PDB-Zuordnung und Abschnittszählung ab. |

## Windows-Laufzeit und Weitergabe

Beide NuGet-Runtime-Pakete deklarieren MIT und enthalten einen MIT-Text. [Microsofts Windows-Dateiliste](https://github.com/dotnet/core/blob/3e3ae8f925f839e60c74295b871de8b95b5b5baf/license-information-windows.md) nennt für einzelne Dateien abweichende Bedingungen. Auch das [Lizenzmodell des konkreten Laufzeitstands](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/runtime/docs/project/licensing-assets.md) bezieht Windows-Runtime-Pakete ein. Die bisherige Zählung „22 MIT“ beschreibt ausschließlich Paketmetadaten.

| Datei | Fundorte | Befund |
|---|---|---|
| `coreclr.dll` | Desktop, Hilfsprogramme x64 und x86 | .NET Library License laut Windows-Dateiliste. Microsoft nennt zusätzliche Laufzeitangaben in Windows-Fehlerberichten bei Abstürzen. |
| `Microsoft.DiaSymReader.Native.amd64.dll` | Desktop und Hilfsprogramm x64 | .NET Library License. Beide Kopien stimmen mit dem Originalpaket überein. |
| `Microsoft.DiaSymReader.Native.x86.dll` | Hilfsprogramm x86 | .NET Library License. Bytegleich mit dem Originalpaket für diese Architektur. |

Die sechs Pfade erhalten eigene Dateilizenzen in CycloneDX sowie Hinweise in `START-HIER.txt` und `THIRD-PARTY-NOTICES.txt`. Das separat aus dem öffentlichen Microsoft-Feed bezogene [DiaSymReader-Paket](https://pkgs.dev.azure.com/dnceng/public/_packaging/dotnet10/nuget/v3/flat2/microsoft.diasymreader.native/18.9.1-beta1.26515.1/microsoft.diasymreader.native.18.9.1-beta1.26515.1.nupkg) entspricht der Version aus [Versions.props](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/runtime/eng/Versions.props). Microsoft-Autorensignatur mit lokalem Sperrlistenstand geprüft. Es dient allein als Vergleichsquelle. Der darin enthaltene Lizenztext gilt als Originalbeleg für dieses Paket. Für die Laufzeit ist die gesondert verlinkte Fassung zu prüfen.

**Offene Entscheidung vor jeder Veröffentlichung.** Abschnitt 3 der [.NET Library License](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm) behandelt unter anderem die Weitergabe als Teil einer Anwendung, den Schutz durch Vereinbarungen mit Weiterverteilern und externen Endnutzern sowie Freistellungspflichten. Das Beilegen von Hinweisen allein belegt keine Erfüllung dieser Bedingungen. Vor einer öffentlichen selbstständigen Ausgabe die konkrete Lizenzgrundlage und das Verfahren für die Weitergabe unabhängig klären. Keine zusätzliche Lizenz für den eigenen Quellcode, keine fingierte Zustimmung. Alternativ kann eine separat zu prüfende Ausgabe mit lokal vorausgesetzter .NET-Laufzeit die betroffenen Laufzeitdateien aus dem ZIP heraushalten. Das würde eine installierte Laufzeit für beide Architekturen erfordern. Aus dem aktuellen Paket wurden keine für den Betrieb benötigten DLLs entfernt.

Windows-Fehlerberichterstattung ist eine Betriebssystemfunktion. Die Information von Microsoft begründet keine Aussage darüber, ob auf einem bestimmten Rechner Daten versandt wurden. Bei der Datenschutzabnahme auch Fehlerberichte, Speicherabbilder und deren Ablage prüfen. Keine Abstürze absichtlich ausgelöst.

## Umfang und Belegstärke

Das [native Verzeichnis](preview/windows-native.json) erfasst die 50 Einträge der Kategorie `native` aus den drei ausgelieferten Laufzeitmanifesten. Sie verteilen sich auf 34 Kombinationen aus Paket, Architektur und Dateiname. SHA-256 bindet die Ergebnisse an diese Dateien. Eigene EXE-Startprogramme werden zusätzlich verglichen. Eine unveränderte DLL belegt noch nicht die Herkunft aller darin einkompilierten Unterkomponenten.

| Bibliothek | Befund | Abgrenzung |
|---|---|---|
| SkiaSharp | 214 Objektdateien aus neun gezielt geprüften Gruppen mit nichtleerem Codebeitrag. libjpeg-turbo 87, libwebp 87, libpng 17, zlib 10, SPIRV-Cross 6, skcms 4, D3D12MemoryAllocator 1, Wuffs 1, Expat 1 | VulkanMemoryAllocator über eine Headerdatei belegt. Kein eigener Objektbeleg für FreeType oder Brotli in dieser Skia-DLL. Keine Aussage über andere Plattformen. |
| HarfBuzzSharp | Ein Sammelobjekt für HarfBuzz mit Codebeitrag. Zwei Quellen über SHA-256 der Debug-Daten bestätigt. Zusätzliche Lizenzdatei für mögliche Eingaben aus `src/ms-use` berücksichtigt. | Die Verwendung jeder einzelnen Eingabetabelle ist offen. |
| Avalonia ANGLE | DLL enthält `1c89805903c1` passend zum Paketcommit, Pfadfragmente von libc++ und Abseil sowie ASTC-Encoder-Statusnamen. Der Build für x64 erzeugt die umbenannte GLES-DLL. Die gemeinsame Bibliothek nennt xxHash und Abseil als Abhängigkeiten. | Eigener ANGLE-Fork. Das SkiaSharp-Manifest ist keine Versionsquelle für diese DLL. RapidJSON und JsonCpp vorsorglich berücksichtigt. Der Workflow deaktiviert unter anderem Vulkan, SwiftShader, D3D9 und OpenGL als Backends. Einzelne API-Namen beweisen keine aktive Implementierung. |
| .NET-Kompression | Alle drei Kopien exportieren Brotli-Decoder, -Encoder und CRC32. zlib-ng 2.2.5 ist im Binärbild gekennzeichnet. Die Versionsdatei nennt Brotli 1.1.1 mit Patch. Beide Lizenztexte im Runtime-Hinweis nach Abgleich von Leerraum vorhanden. | Die zlib-ng-Revision aus der Versionsdatei weicht vom Komponentenmanifest ab. Auch RapidJSON ist dort abweichend referenziert. Keine exakte Versionszusage allein aus dem Manifest. |
| MsQuic | Die drei DLLs stimmen mit den Runtime-Paketen überein. Windows-Binärstand 2.5.12. Der Laufzeitstand verweist auf ein Schannel-Paket, Importtabelle und Runtime-Hinweis sind damit vereinbar. | Der eingebettete 40-stellige Wert ließ sich nicht als öffentlicher Commit bestätigen. Der öffentliche Release-Tag genügt nicht für diese Zuordnung. Kein belegter OpenSSL-Einbau allein aus plattformübergreifenden Hinweisen. |
| SQLite | Drei DLLs, zwei Architekturen. Paketabgleich und [offizielle Quellkennung](https://sqlite.org/releaselog/3_55_0.html). | Kompilierhinweise aus dem Paket enthalten keine vollständige Toolchain-Beschreibung. Der fehlende Commit des separaten SQLitePCLRaw-Bündels bleibt offen. |

### Belegkette

1. Originalpakete anhand der [NuGet-Hashliste](preview/sources.json) und Signaturen prüfen. Die PDB-Dateien verbleiben außerhalb des Endpakets. Der Offline-Prüfer vergleicht SHA-256 der PDBs und jeweils GUID und Alter mit dem CodeView-Eintrag der konkreten DLL. Mit [LLVM pdbutil](https://llvm.org/docs/CommandGuide/llvm-pdbutil.html) wurden Modulnamen, Dateiprüfsummen und die vollständige Tabelle der Abschnittsbeiträge ausgewertet. Nur positive Beiträge zu `.text` zählen. Keine Dekompilierung.
2. [SkiaSharp](https://github.com/mono/SkiaSharp/tree/ba5e49b756852a9038d9cec881b4f02f90a954f9/externals) verweist auf das [Skia-Unterprojekt](https://github.com/mono/skia/blob/b2cfee470d3dd16c94fdc84e68184795aead852e/DEPS). Zwölf Stichproben an den dort festgelegten Revisionen wurden einmalig im Arbeitsspeicher gehasht. Eine stimmte direkt, elf nach Umstellung auf CRLF. Zehn PDB-Einträge verwenden MD5, zwei SHA-256. MD5 dient nur dem Vergleich mit den vorhandenen Builddaten. Die SHA-256-Werte der unveränderten Quelldateien stehen separat im Verzeichnis. Ein Offline-Lauf prüft die bereits festgehaltenen PDB-Belege und lädt keine Quellen nach.
3. Zusätzliche Originalhinweise unter anderem für [skcms](https://github.com/mono/skia/blob/b2cfee470d3dd16c94fdc84e68184795aead852e/modules/skcms/LICENSE), [xxHash](https://github.com/AvaloniaUI/angle/blob/1c89805903c1482166356d3b950d474973180e61/src/common/third_party/xxhash/LICENSE) und [libc++ einschließlich der LLVM-Ausnahmen](https://chromium.googlesource.com/external/github.com/llvm/llvm-project/libcxx/+/cb9c06560a6821f4d8272805df1bb4eb39ba9a2c/LICENSE.TXT). 15 Quellzuordnungen ergeben zwölf neue Texte. Bytegleiche Texte werden nur einmal beigelegt. Die [ANGLE-Buildkonfiguration](https://github.com/AvaloniaUI/angle/blob/1c89805903c1482166356d3b950d474973180e61/.github/workflows/build.yml) und die [Buildziele](https://github.com/AvaloniaUI/angle/blob/1c89805903c1482166356d3b950d474973180e61/BUILD.gn) belegen Abhängigkeiten mit unterschiedlicher Sicherheit.
4. Abgleich der [Versionsdateien und des Komponentenmanifests](https://github.com/dotnet/dotnet/tree/70751fcf866e05a69b085a8d9e233b5da81aef80/src/runtime/src/native/external) mit den [Runtime-Hinweisen](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/runtime/THIRD-PARTY-NOTICES.TXT). Beide im Paket enthaltenen Kopien entsprechen nach Normalisierung der Leerzeichen und Zeilenenden dem Upstream-Text. Bei zlib-ng sind die Lizenztexte zu beiden abweichenden Revisionen bytegleich.
5. Microsofts signierte Vorlagen für [x64](https://www.nuget.org/packages/Microsoft.NETCore.App.Host.win-x64/10.0.16) und [x86](https://www.nuget.org/packages/Microsoft.NETCore.App.Host.win-x86/10.0.16) tragen die Laufzeitrevision. Der Prüfer vergleicht die nutzbaren Abschnittsinhalte der drei Startprogramme nach Einsetzen des erwarteten verwalteten DLL-Namens. PE-Kopf, Padding und die hinzugefügten Anwendungsressourcen sind von diesem Teilvergleich ausgenommen. Den Hash der gesamten erzeugten EXE prüft der Paketabgleich.

### Wiederholung ohne Internet

Zusätzlich zu den [Paketprüfungen](WINDOWS-PREVIEW.md) werden LLVM mit `llvm-readobj` und `llvm-pdbutil` im Suchpfad, der geprüfte Paketcache und drei separat bereitgestellte Originalpakete benötigt. Getestet mit LLVM 15.0.6. Die Archivnamen für den Vergleich sind lokal frei gewählt, die Hashes sind festgelegt.

```powershell
$references = Read-Host 'Ordner mit den drei Vergleichspaketen'
$dia = Join-Path $references 'dia-dotnet10.nupkg'
$previous = $env:NUGET_CERT_REVOCATION_MODE
try {
    $env:NUGET_CERT_REVOCATION_MODE = 'offline'
    dotnet nuget verify $dia "$references/host-x64.nupkg" "$references/host-x86.nupkg" --all
    if ($LASTEXITCODE) { throw 'Signaturprüfung fehlgeschlagen' }
} finally {
    $env:NUGET_CERT_REVOCATION_MODE = $previous
}
py -3 -B tools/test_audit_native.py
if ($LASTEXITCODE) { throw 'Kontrolltests fehlgeschlagen' }
py -3 -B tools/audit_native.py $zip $expected $dia --host-packages $references
```

Die Hashprüfung ist keine Vertrauensentscheidung über eine neue Paketversion. Bei jeder Änderung der Quellen, Architekturen oder Pakete die Nachweise erneut erheben. Noch offen sind insbesondere die unabhängige Lizenzbewertung, die vollständige Zuordnung statischer Laufzeit- und Compilerbestandteile, MsQuic, die Versionsabweichungen, weitere Unterlizenzen sowie die Sicherheitsbewertung exakt dieser Binärstände. Das Inventar ist keine abschließende Rechtsprüfung.
