# AutoDiag @VERSION@ · Windows 11 x64

**Probiere die Tempomatdiagnose ohne Fahrzeug aus.** Bei einem sporadischen SET-Ausfall zeigt AutoDiag, wie sich zwei Zündzyklen unterscheiden und welche Prüfung als Nächstes sinnvoll ist.

AutoDiags eigener Code steht unter MIT. Für Teile der mitgelieferten Windows-Laufzeit gelten die [Microsoft-Bedingungen](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm). Die Dateizuordnung steht im ZIP unter `licenses/windows-native.json`.

### Download und Start

1. Lade unter **Assets** die Datei **`@ZIP@`** herunter (@SIZE@ MiB). Die „Source code“-Archive enthalten den Quellcode für Entwickler.
2. Wähle im Explorer **Alle extrahieren** und öffne **AutoDiag.Desktop.exe** im entpackten Ordner. Das Paket enthält die .NET-Laufzeit. Du brauchst weder eine Installation noch ein Konto.
3. Öffne **Signalvergleich** → **SET fällt im Motor aus** → **Vergleich simulieren**. In Zyklus B erkennt die Lenksäule den Tastendruck. Am Motor bleibt das Signal aus. Eine von zwölf simulierten Spuren weicht ab.

Diese Vorschau ist für den **Offline-Test** gedacht. Fahrzeugzugriffe sind experimentell. Die direkte Erfassung der Q5-Tempomat- und Bremssignale sowie die Abfrage von ABS und Lenksäule am Fahrzeug sind noch offen. Es sind keine Herstellertreiber enthalten. Lokale Daten unter `%LOCALAPPDATA%\AutoDiag` und Exporte sind unverschlüsselt. Sichere vorhandene Daten vor dem Test.

### Download prüfen

Das Paket ist nicht codesigniert. Du kannst den SHA-256-Wert im Downloadordner mit PowerShell berechnen und mit dem folgenden Wert oder der beigefügten `.sha256`-Datei vergleichen.

```powershell
Get-FileHash '.\@ZIP@' -Algorithm SHA256
```

`@HASH@`

### English quick start

Download **`@ZIP@`** under **Assets**, extract all files and open **AutoDiag.Desktop.exe**. This unsigned Windows 11 x64 preview includes .NET. Try the German-language offline example via **Signalvergleich** → **SET fällt im Motor aus** → **Vergleich simulieren**. Vehicle access remains experimental. No vendor drivers are bundled. Back up existing data and keep recordings private.

[Projekt und Lizenz](https://github.com/mburgst/AutoDiag) · [English guide](https://github.com/mburgst/AutoDiag/blob/main/README.en.md) · [Fehler melden / Report a bug](https://github.com/mburgst/AutoDiag/issues)
