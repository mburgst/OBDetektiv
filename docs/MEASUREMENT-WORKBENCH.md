# Messwert-Workbench (0.9.6)

Reine Offline-Auswertung für vorhandene Standard-OBD-Telemetrie oder Simulation. Keine zusätzlichen Hardwareabfragen, keine Live-Fahrversuche. Die Workbench übernimmt explizit einen stabilen Snapshot der im Live-Datenbereich sichtbaren Messrahmen (bei Replay nur die bereits angezeigten) oder lädt eine lokale JSON-Datei. Ein späterer Replay-Schritt ändert die Workbench nicht. Eine neue Aufnahme verwirft die aktuellen Markierungen und Referenz.

- Vier unabhängig wählbare, unterschiedliche Messgrößen (Aus blendet einen Kanal aus), gemeinsame horizontale Zeitachse und separate automatische Y-Skalierung. Punkte statt interpolierter Linien; fehlende Werte als orange Kreuze. Bei identischen Zeitstempeln gilt die Rahmenindex-Achse, explizit gekennzeichnet. Die Anzeige interpoliert keine Messwerte.
- Zoom 1×/2×/5×/10× und Position nach Rahmenanzahl, nicht nach Sekunden; bei unregelmäßiger Abtastung ist das angezeigte Zeitintervall daher variabel. Zeitstempel werden in ISO-8601 angezeigt. A und B wählen tatsächliche Rahmen innerhalb des Fensters; die Differenz ist B minus A. Gleiche Zeitstempel werden nicht zusammengeführt. Bei fehlendem Messwert ist die Differenz unbekannt.
- Optionale manuelle Referenz ausschließlich für den ersten aktiven Kanal in dessen Einheit; beim Wechsel des ersten Kanals wird sie zurückgesetzt. Das ist kein ECU-Sollwert, keine Herstellervorgabe und kein Diagnosegrenzwert. Abweichungen sind Ist minus Referenz. Die Workbench akzeptiert weiterhin ausschließlich die bisherigen acht Standard-PIDs und deren Einheiten. Dynamische OEM-Sollwerte erfordern später belegte Definitionen.
- Ereignismarkierungen an Cursor A (max. 100, max. 100 Zeichen), private Analyseausgabe mit Zeitstempeln, Werten, Qualität, Fensterstatistik, Markierungen und Quellenlabel. Export enthält nicht die gesamte Aufzeichnung, kann aber sensible Notizen enthalten; vor Weitergabe prüfen. Markierungen sind sitzungsbezogen; kein Workspace-Restore in dieser Version.
- Slider-Positionen werden auf Rahmenindizes gerundet; präzise Auswahl per CLI. Diagramme werden bei jeder Auswahl aktualisiert; Performance noch nicht vermessen. Grenze 3600 Rahmen und vier Kanäle. Werte außerhalb ±1e9 werden zur Vermeidung numerischer Darstellungsprobleme zurückgewiesen (keine physikalische Grenzwertprüfung).

## CLI (offline)

```powershell
dotnet run --project src/OBDetektiv.Cli -- telemetry --demo --seconds 601 --cold --out measurement-demo.json
dotnet run --project src/OBDetektiv.Cli -- measurement-review measurement-demo.json examples/measurement-selection-demo.json
```

Auswahl: `first`, `last` (inklusiv), `cursorA`, `cursorB` sind 0-basierte Rahmenindizes. `metrics` enthält 1–4 verschiedene PID-Keys. `manualReference` ist optional; `markers` enthält `frame` und `label`. JSON-Auswahl maximal 64 KiB. Ausgabe `autodiag.measurement-review.v1`. Keine Hardwareberechtigung durch Import oder Auswertung. Zeitstempel beschreiben Rahmen, nicht nachgewiesene Gleichzeitigkeit aller Signale.

## Noch offen
Tatsächlicher Build, C# Checks, Avalonia-Layout/Binding-Tests, Profiling, dynamische OEM-Soll/Ist-Paare, präzise Cursorbedienung mit Tastatur/Diagrammklick, wieder ladbare Markierungen, echte GD101/OEM-Tempomatmessung.
