# Local Windows development package

**Hardware → Treiberdatei offline prüfen** zeigt für die passende GD101-V2.3-Datei den echten [Ladebefund vom 17.12.2026](Q5-DIAGNOSEWEGE.md) für zehn Exporte an. Dazu genügt der Pfad zur Datei. Die Dateiprüfung lädt keine DLL. Ein erfolgreicher Abgleich sagt nichts über eine aktuelle Adapterverbindung aus. **Steuergeräte → Gateway 19 überwacht simulieren** verwendet weiterhin erfundene Daten. Der konkrete Audi-Kanal bleibt ungeprüft.

**Steuergeräte → 19 · 03 · 16 simulieren** startet die [GD101-Erstidentifikation im Offline-Test](GRA-MODULBEFUNDE.md). **ID-Aufnahme öffnen …** akzeptiert die drei mitgelieferten gd101-id-Beispiele einzeln.

Unter **Fehlerspeicher → Tempomat** lassen sich [ABS und Lenksäulenelektronik offline auswerten](GRA-MODULBEFUNDE.md). Das Paket enthält ein synthetisches Beispiel.

Für den GD101 nach einer ELM-Probe den [privaten Einzelbefund](ELM327.md) vor dem Wechsel zu J2534 sichern. Ein gespeicherter Einzelbefund lässt sich jederzeit ohne angeschlossenen Adapter auswerten.

Das ZIP zuerst vollständig in einen neuen Ordner entpacken. Dann **OBDetektiv.Desktop.exe → Hardware → Worker vorab offline prüfen**. Bei einem vertrauenswürdigen Paket lässt sich für jeden Weg die Statusabfrage vorab testen. Der [GD101-Leitfaden](GD101-STANDTEST.md) erklärt die Ergebnisse und die CLI-Befehle.

Unter **Berichte → Q5 · Standprotokoll und Gegenprobe** zwei Starts simulieren oder einen einzelnen Standtest dokumentieren. [Digitales Standprotokoll](Q5-STANDPROTOKOLL.md).

[Standprotokoll für den Q5 ausdrucken](Q5-STANDPROTOKOLL.html). Unter **Berichte** lassen sich gespeicherte Spannungsreihen offline auswerten und als privates HTML-Blatt sichern.

Unter **Signalvergleich → Vergleich simulieren** zeigt der [Signalmonitor](GRA-ZYKLEN.md) zwei getrennte Zündzyklen mit Beispieldaten.

Für den ersten Test am Q5 siehe [GD101-Standtest](GD101-STANDTEST.md). Die Trockenübung unter **Hardware** benötigt weder Adapter noch Treiber.

Use **Hardware → ELM327 · GD101 über USB → Simulieren** for the [offline serial demonstration](ELM327.md). Only an explicitly confirmed adapter check opens a COM port. The serial worker uses Microsoft System.IO.Ports 10.0.0 (MIT).

OBDetektiv is a development prototype. No verified vehicle compatibility yet. `package-windows.ps1` builds and runs offline checks, then publishes self-contained Windows desktop and selectable worker runtimes to a fresh staging directory. It does not distribute GD101 drivers. Start `OBDetektiv.Desktop.exe` from that directory; workers are in `artifacts/probe-x86` and `artifacts/probe-x64` by default. ARM64 desktop/worker can be selected explicitly; a matching vendor driver is still required. No runtime is required separately for a successful self-contained package, but vendor drivers and applicable OS prerequisites are still needed. Build the package with .NET 10 SDK and PowerShell on Windows.

If the desktop executable has bundled workers, it prefers its own `artifacts` directory, including when started from inside the project checkout. The `status` command checks the portable executable's application version, process architecture and message structure size offline. Adapter/driver ABI verification remains a separate hardware gate.

The archive is for private development/testing only. Do not redistribute until license notices for runtime/native/transitive packages, dependency security, provenance, privacy and verified hardware scope have been reviewed. The NuGet inventory is not a complete SBOM and does not include every OS/native/runtime component. There is no installer or automatic public GitHub release. See FIRST-HARDWARE-TEST.md before any native operation.
