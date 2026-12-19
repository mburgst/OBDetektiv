# OBDetektiv 0.9.25 — Validierungsstatus

Basis: OBDetektiv-v0.9.24.zip (SHA-256 ec8a5202693188b31be0a5bb0cadc310847559af18bbb7176bd4d969e71ad8ea; entspricht der vorherigen Prüfsumme). Änderungen am Quellcode, nicht kompiliertes Release.

## Ausgeführt

- `tools/verify_source.py`: 10 XML/XAML/Projektdateien geparst, 11 Projektreferenzen geprüft, 19 Seiten, 110 Command-Referenzen, 31 Click-Handler, 17 JSON-Beispieldateien und 285 benannte Typen statisch geprüft.
- `check_history_schema.py`, `check_backup_sqlite.py`: unabhängige Python-SQLite-Prüfungen bestanden.
- `check_correlation_reference.py` (1000), `check_sampling_reference.py` (100000), `check_workflow_reference.py` (64): unabhängige Referenzprüfungen bestanden, keine Ausführung der C#-Implementierung.
- `check_recorder_trigger_reference.py`: Beispielaufnahme ergibt Schwellenübertritte bei Index 2 und 7, Fenster [0,4] und [5,9]; virtuelle Tickfolge ergibt rpm, voltage, rpm mit vier ausgelassenen Slots bei letzter Auswahl. Unabhängige Python-Referenz, keine C#-Ausführung.
- GitHub-Workflow als YAML geparst. MIT-Lizenz und alle 14 bisherigen Dateien unter src/OBDetektiv.J2534 bytegenau mit 0.9.24 verglichen, unverändert. Keine zusätzlichen Paketabhängigkeiten oder nativen Anfragen.
- ZIP-Inhaltsvergleich und Integrität beim Verpacken.

## Offen

Kein .NET SDK, kein C# Compiler, kein PowerShell in der Entwicklungsumgebung. NuGet-Namensauflösung lieferte keinen Treffer. Build, C#-Regressionstests (21 neue Assert/Reject-Prüfungen), CI, PowerShell- und Avalonia-Laufzeittests wurden nicht ausgeführt. Keine gemessenen Geschwindigkeitsvorteile. Hardware-/Treiber- und reale Audi-GRA-Validierung bleiben offen. Unabhängiges Lizenz- und Clean-Room-Audit fehlt.

Der virtuelle Recorder plant nur Auswahlen, keine Messungen. Trigger arbeiten auf bestehenden Aufnahmen; 100 Detailfenster, 3600 Rahmen und Standardmessgrößen. Elektrische Prüfhilfe liefert nur kontextbezogene Empfehlungen, keine automatischen Hardwaretests. Keine 1.0-Freigabe.

## Lokale Prüfung

Windows, .NET 10 SDK: `./validate-offline.ps1` im Projektordner. SDK, Restore, Build, Checks und CLI-Smoke-Tests müssen erfolgreich sein. Anschließend GUI testen: Triggerbeispiel öffnen, Spannung unter 12.5 V, Hysterese 0.2, Vor-/Nachlauf je 2 s, Lückenlimit 2 s, zwei Treffer und Marker prüfen, Aufnahmewechsel/Parameteränderung invalidiert Befunde. Elektrische Prüfhilfe in Demoakte und HTML kontrollieren. Kein Adapter für diese Offline-Prüfung erforderlich.
