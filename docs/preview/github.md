# OBDetektiv @VERSION@ · Windows 11 x64

**Probiere die Fahrzeugdiagnose ohne Auto aus.** OBDetektiv erklärt Fehlercodes in Klartext, wertet Messwerte aus und nennt den nächsten Prüfschritt. Fehlerspeicher, Live-Daten, Thermostat, Batterie und Tempomat haben je ein simuliertes Beispiel.

OBDetektiv steht unter MIT. Das ZIP enthält Lizenzhinweise für die mitgelieferten Komponenten. Die .NET-Laufzeit wird separat installiert.

### Download und Start

1. Lade unter **Assets** die Datei **`@ZIP@`** herunter (@SIZE@ MiB). Die „Source code“-Archive enthalten den Quellcode für Entwickler.
2. Wähle im Explorer **Alle extrahieren** und öffne **OBDetektiv-Start.cmd**. Die Startprüfung läuft lokal. Für Desktop und ELM327 genügt die [.NET Runtime 10 für Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0). Installiere bei Bedarf den aktuellen 10.0.x-Patch. Nur für 32-Bit-J2534-Treiber brauchst du zusätzlich x86. Ohne x86 gelangst du per Tastendruck zum Desktop.
3. Öffne **Fehlerspeicher** und klicke auf **Beispiel ohne Auto**. Du siehst vier simulierte Codes, sortiert nach Dringlichkeit.
4. Öffne **Tempomat** → **Signalmonitor und Zündzyklen** → **SET fällt im Motor aus** → **Vergleich simulieren**. In Zyklus B erkennt die Lenksäule den Tastendruck. Am Motor bleibt das Signal aus. Eine von zwölf simulierten Spuren weicht ab.

Diese Vorschau ist für den **Offline-Test** gedacht. Fahrzeugzugriffe sind experimentell. Die direkte Erfassung der Q5-Tempomat- und Bremssignale sowie die Abfrage von ABS und Lenksäule am Fahrzeug sind noch offen. Es sind keine Herstellertreiber enthalten. Lokale Daten unter `%LOCALAPPDATA%\OBDetektiv` und Exporte sind unverschlüsselt. Sichere vorhandene Daten vor dem Test.

### Download prüfen

Das Paket ist nicht codesigniert. Du kannst den SHA-256-Wert im Downloadordner mit PowerShell berechnen und mit dem folgenden Wert oder der beigefügten `.sha256`-Datei vergleichen.

```powershell
Get-FileHash '.\@ZIP@' -Algorithm SHA256
```

`@HASH@`

### English quick start

Download **`@ZIP@`** under **Assets**, extract all files and run **OBDetektiv-Start.cmd**. This unsigned preview requires the [.NET 10 Runtime for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0). Only 32-bit J2534 drivers also need the x86 runtime. Press any key to continue without x86. Try the German-language offline examples via **Fehlerspeicher** → **Beispiel ohne Auto** and **Tempomat** → **Signalmonitor und Zündzyklen** → **SET fällt im Motor aus** → **Vergleich simulieren**. Vehicle access remains experimental. No vendor drivers are bundled. Back up existing data and keep recordings private.

[Projekt und Lizenz](https://github.com/mburgst/OBDetektiv) · [English guide](https://github.com/mburgst/OBDetektiv/blob/main/README.en.md) · [Fehler melden / Report a bug](https://github.com/mburgst/OBDetektiv/issues)
