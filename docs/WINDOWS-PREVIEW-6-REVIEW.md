# Windows 0.9.27-preview.6 · Prüfbericht vom 18.12.2026

**Lokaler, unsignierter Kandidat.** Der [Paketbau](WINDOWS-PREVIEW.md) verwendet jetzt standardmäßig die frameworkabhängige Variante. Keine Installation oder Änderung der Laufzeiten am Entwicklungsrechner. Keine Treiber geladen, keine Adapter- oder Fahrzeugzugriffe, kein Tag und keine Veröffentlichung.

## Identität und Umfang

- Release-Build aus `8457fd9` mit SDK 10.0.116, Desktop x64 und CLI x64/x86. Die Anwendung zeigt weiterhin die Basisversion 0.9.27.
- `AutoDiag-0.9.27-preview.6-win-x64.zip` mit 18.357.363 Bytes (17,5 MiB). Das ZIP von Preview 4 hatte 122.726.771 Bytes. Die Ersparnis beim Download von AutoDiag beträgt rund 85 Prozent. Separat benötigte Microsoft-Downloads kommen gegebenenfalls hinzu.
- SHA-256 `95ddf5876e9d443f5b70304c08c8695c8d139e4af89dc36555968841a88ef364`.
- 115 Dateien, 44.423.019 Bytes entpackt. Drei `runtimeconfig.json` verlangen ausschließlich `Microsoft.NETCore.App` ab 10.0.0 mit `LatestPatch`. Damit wird bei Standardkonfiguration der höchste verfügbare Patch der Reihe 10.0 gewählt. Der Teststand war 10.0.16. [Microsoft zur Laufzeitauswahl](https://learn.microsoft.com/en-us/dotnet/core/versions/selection).

## Start und Fehlerfälle

Der Starter prüft die Architektur und Version in den beiden tatsächlichen Hilfsprozessen. Die Hauptanwendung hat dieselbe Laufzeitanforderung wie das x64-Hilfsprogramm. Die Startprüfung erfasst keine Treiber- oder Gerätefunktion. Der direkte EXE-Start überspringt die Vorprüfung.

| Verfügbare Laufzeiten im frischen Windows-Gast | Ergebnis von `AutoDiag-Start.cmd --check` |
| --- | --- |
| Keine | 2, x64 erforderlich |
| Nur x86 | 2, x64 erforderlich |
| Nur x64 | 1, x86 optional |
| x64 und x86 | 0, beide verfügbar |
| x64 und x86-Suchpfad zeigt auf x64 | 1, x86 nicht nutzbar |

Auch auf dem Entwicklungsrechner war nur die x64-Laufzeit in Version 10 installiert. Für beide CLI-Tests wurde die x86-Laufzeit pro Prozess aus einem eigenen Verzeichnis bereitgestellt. Auf beiden Architekturen wurden falsche Architekturerwartungen abgewiesen.

In Preview 5 gab der interaktive Starter trotz erfolgreichem Desktopstart ohne x86 Code 1 zurück. Der korrigierte Starter setzt diesen Status vor dem Start zurück. Der nichtinteraktive Prüfbefehl meldet weiter die Einschränkung. Preview 5 bleibt zurückgestellt.

## Wiederholung im Gast

Frische Windows-Sandbox ohne Netzwerk, Zwischenablage, Audio- und Videoeingabe sowie Druckerfreigabe. Eingabeordner nur lesbar einbinden. Zuerst ZIP und [Microsoft-Archive](preview/runtime-evidence.json) gegen die festgehaltenen SHA-256- bzw. SHA-512-Werte prüfen. Das vollständige Programm und beide Laufzeiten in drei separate Gastordner entpacken. Keine systemweite Installation. Die Skripte nur im isolierten Gast mit geprüftem eigenem Build und interaktiver Anmeldung ausführen.

```powershell
$root = 'C:\AutoDiag Preview'
$x64 = 'C:\StandaloneRuntime\win-x64'
$x86 = 'C:\StandaloneRuntime\win-x86'
.\test-preview-runtimes.ps1 -PreviewFolder $root -RuntimeX64 $x64 -RuntimeX86 $x86
.\test-preview-desktop.ps1 -PreviewFolder $root -RuntimeX64 $x64
```

Die [Laufzeitprüfung](../tools/test-preview-runtimes.ps1) setzt Suchpfade nur für den Test. Die [Oberflächenprüfung](../tools/test-preview-desktop.ps1) bestätigt den Weitergang ohne x86, prüft die geladene x64-Laufzeit, führt das simulierte SET-Beispiel über Windows UI Automation aus und schließt das Fenster regulär. Die Sandbox ersetzt weder einen Test mit den Windows-Installationsprogrammen noch die manuelle Abnahme.

### Beobachtete Ergebnisse im Gast

Nach anfänglichen Fehlern vor Anmeldung und Entpacken wurden die Prüfungen im vorbereiteten Gast wiederholt. Beide Hilfsprogramme bestanden Status, simulierten SET-Vergleich und SQLite-Test. Bei der UI-Automatisierung blockierte zunächst die Erfassung der Konsolenausgabe. Ein weiterer Lauf überschritt die Wartezeit für ein Oberflächenelement. Der Test startet die Konsole nun separat und lässt den Ansichten vor dem nächsten Schritt Zeit zum Aufbau.

Zwei vollständige Durchläufe bestanden anschließend mit demselben ZIP, einmal mit dem bisherigen Testablauf und einmal mit dem neuen Skript. Nur die x64-Laufzeit war für den Desktop verfügbar. Der Starter meldete die optionale x86-Einschränkung und startete die Anwendung mit Code 0. Die Anzeige enthielt **SIMULATION**, eine abweichende und elf gleiche Spuren sowie null lückenhafte oder gesperrte Spuren. Das Fenster schloss regulär mit Code 0. Die Sandbox wurde beendet.

## Paketprüfung

Die [Befehle für den Paketabgleich](WINDOWS-PREVIEW.md) wurden für den oben genannten Hash ausgeführt.

- `validate-offline.ps1` auf dem zugrunde liegenden C#-Stand erfolgreich. 114 Schritte, 1.874 PASS-Zeilen, Build ohne Warnungen und Fehler. Danach nur Paket-, Test- und Dokumentationsänderungen. Beim Paketbau alle sechs Projekte einschließlich transitiver Abhängigkeiten geprüft. Keine von NuGet gemeldete neuere stabile Paketversion oder bekannte Schwachstelle.
- `check_preview.py --run-workers` prüfte Prüfsummendatei, lokalen GitHub-Text, entpackten Inhalt und 68 SHA-256-Werte der CycloneDX-Liste. Beide Hilfsprogramme lieferten den erwarteten Status und bestanden den SET-Vergleich samt separatem SQLite-Test. Ein zusätzlicher Negativtest wies in jeder der drei Konfigurationen fünf Abweichungen ab, darunter WindowsDesktop statt NETCore, eine eingebettete Laufzeit und eine andere Hauptversion.
- `audit_preview.py` ordnete 46 Dateien 26 Originalpaketen zu. Zusammen mit 22 lokalen Ausgaben einschließlich des Starters sind alle 68 Dateien erfasst. Neun Originalhinweise, 31 ergänzende Dateien, drei SQLite-Kennungen und die Herkunftsverzeichnisse wurden geprüft. Die Lizenz- und Hinweistexte der beiden App-Host-Vorlagen sind paarweise identisch.
- `audit_native.py` bestätigte die drei Startprogramme im Abschnittsvergleich mit beiden SDK-Vorlagen. Ausgenommen sind die beim Build angepassten Ressourcen und der vorgesehene DLL-Name. Sechs native Pfade für SQLite, ANGLE, HarfBuzz und Skia sowie zwölf Quellstichproben bestätigt. Die separaten Symbolpakete bleiben außerhalb des ZIPs.
- `review-preview-packages.ps1` prüfte die NuGet-Signaturen aller 26 Pakete mit lokalem Sperrlistenstand. Zusätzlich wurden die zwei Vorlagen separat mit `dotnet nuget verify` geprüft. Drei für die Paketnamen gemeldete Versionsbereiche ergaben keine Treffer. Stand der NuGet-Aktualisierungsseite 18.12.2026. Abfragen betrafen öffentliche Paketdaten. Das ZIP wurde nicht übertragen.
- `check_preview_privacy.py` prüfte 115 Dateien auf ausgewählte private Muster. Beide CLI-Architekturen bestanden die synthetischen Tests für Supportauskünfte, vier Zusammenfassungen, abgelehnte Freigabe privater Daten, Rohexport, Sicherung, Löschen und Wiederherstellung.

## Abgrenzung und offene Punkte

Keine Runtime-Pakete, `msquic.dll`, `coreclr.dll`, DiaSymReader oder native .NET-Kompressionsbibliothek im ZIP. Damit entfallen die sechs Dateiausnahmen aus [Preview 4](WINDOWS-NATIVE-REVIEW.md) in diesem Paket. Die drei Startprogramme und die nativen Grafik- und SQLite-Dateien bleiben enthalten. Der Hinweis auf RapidJSON für eine mögliche Einbettung in ANGLE bleibt vorsorglich erhalten. AutoDiag verwendet für sein eigenes JSON weiterhin System.Text.Json.

Die [Freigabeprüfungen](RELEASE-GATES.md) sind offen. Dazu gehören die unabhängige Prüfung eingebetteter Komponenten, die manuelle Abnahme, Datenschutz über die geprüften Fälle hinaus, Hardwarebelege und die ausdrückliche Freigabe. Der Test der Laufzeit ist kein Nachweis einer funktionierenden GD101-Verbindung.
