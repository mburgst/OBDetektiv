# Offline-Diagnosepakete und Messwertereignisse (0.9.11)

OBDetektiv kann lokale, deklarative Regeln von Community-Beiträgen auswerten. Diese Erweiterung ist unabhängig von Fahrzeug, Adapter und KI. Sie ist kein Plugin-Lader und besitzt keine Schnittstelle zur Fahrzeugkommunikation. MIT ist die im Format verlangte Lizenzangabe; ihre Richtigkeit und die unabhängige Herkunft müssen separat geprüft werden. Keine automatische Paketinstallation, kein Netzwerkzugriff.

## Beispiel und Bedienung

1. Messwert-Workbench öffnen; eine eigene, externe oder simulierte Aufnahme laden.
2. `examples/q5-offline-package.json` über „Diagnosepaket öffnen“ laden. Herkunft und Regeln prüfen.
3. „Aufnahme untersuchen“ wertet die **gesamte** Aufnahme aus, unabhängig vom Zoom.
4. „Ereignisstarts markieren“ übernimmt explizit ausgewählte Auswertung (alle gespeicherten Ereignisstarts, bis zum Markerlimit). Vorhandene Marker bleiben erhalten. Beschriftung enthält den ersten Teil des Paketfingerabdrucks und die Regel-ID.
5. Workspace neu speichern, um die Markierungen zu behalten. Private Ereignisanalyse separat als neue JSON-Datei exportieren. Beim Wechsel der Aufnahme oder des Pakets wird die aktuelle Ereignisauswertung verworfen, vorhandene Workspace-Marker werden beim Paketwechsel nicht gelöscht.

CLI (offline, kein Adapter):

```powershell
dotnet run --project src/OBDetektiv.Cli -- package-review examples/q5-offline-package.json
dotnet run --project src/OBDetektiv.Cli -- csv-import examples/event-synthetic.csv examples/event-synthetic-mapping.json event-demo.json
dotnet run --project src/OBDetektiv.Cli -- event-review examples/q5-offline-package.json event-demo.json
```

Die Beispiel-CSV enthält fiktive Daten, keine tatsächliche Q5-Aufzeichnung. Erwartet: genau ein Kühlmittel-Ereignis in Rahmen 2 bis 5 (0-basiert), 30 s beobachtete Spanne; Rahmen 6 ist unbekannt; kein Spannungsereignis. Die CLI behandelt CSV-Daten grundsätzlich als `external-csv-unverified`.

## Format v1

- `schema`: `autodiag.offline-package.v1`, `scope`: `offline-heuristic`, `license`: `MIT`.
- `id`, `version`, `title`, `author`, `provenance`: erforderlich. IDs/Versionen max. 64 ASCII-Zeichen (Buchstaben, Ziffern, Bindestrich, Unterstrich, Punkt). Titel und Herkunft sind reine Textfelder.
- `rules`: 1–16 Regeln mit eindeutiger `id`, `title`, `rationale`, `nextCheck` (Prüfhinweis, kein Befehl), `earliestSeconds` (Zeit seit erstem Messrahmen, nicht seit Motorstart), `minimumSpanSeconds`, `minimumFrames`, `maximumGapSeconds`, `conditions`.
- Pro Regel 1–4 Bedingungen. Jede Bedingung hat `metric`, `unit`, `operator`, `threshold`. Zulässige Operatoren: `lt`, `lte`, `gt`, `gte`. Einheiten müssen exakt dem bereits normalisierten Standardmesswert entsprechen: coolant/iat °C, speed km/h, rpm 1/min, map kPa (absolut), maf g/s, voltage V, load %.
- Unbekannte, doppelte und fehlende Pflichtfelder werden abgelehnt. Keine Befehle, Pfade, Protokolladressen oder beliebigen Ausdrücke. Max. 64 KiB pro Paket, 3.600 Rahmen pro Aufnahme. Die Liste der einzelnen Ereignisse ist global auf 256 Einträge begrenzt; Summen zählen auch nicht aufgeführte Ereignisse. Reihenfolge: Paketregelreihenfolge, innerhalb jeder Regel chronologisch. Keine automatische Priorisierung über die Paketregeln hinaus.

## Semantik und Grenzen

Alle Bedingungen einer Regel müssen im selben Messrahmen beobachtet werden. Sobald ein Wert fehlt, ist der Rahmen unbekannt (auch wenn andere Bedingungen nicht zutreffen). Nicht passende oder unbekannte Rahmen sowie eine Zeitlücke größer als das definierte Maximum unterbrechen einen Abschnitt. Nur Abschnitte mit ausreichender Stichprobenanzahl und beobachteter Spanne werden als Ereignis aufgeführt. Doppelte Zeitstempel können die Anzahl der Rahmen erhöhen, aber nicht die Zeitspanne. Messungen im selben Rahmen können nacheinander erfasst sein; keine garantierte Gleichzeitigkeit. Schwellen sind Suchparameter, keine OEM-Grenzwerte. Fehlende Ereignisse beweisen keine Fehlerfreiheit. Keine Diagnose eines defekten Bauteils, kein automatisches Zusammenführen mit einem anderen Fahrzeug oder einer Diagnoseakte.

Der Bericht enthält die benutzten Regeln, normierte SHA-256-Fingerabdrücke von Paket und Aufnahme, Datenquelle, Rahmenindizes, Zeitstempel und Zähler. Die Fingerabdrücke beziehen sich auf die OBDetektiv-JSON-Serialisierung; sie sind keine Signatur, kein Hash der Originaldatei und keine verifizierte Identität. Dateien können private Zeitstempel und Metadaten enthalten; nicht ungeprüft veröffentlichen.

## Erweiterbarkeit

Neue Regeln können ohne Programmänderung für die vorhandenen acht Messgrößen ergänzt werden. Derzeit keine digitalen Signale, OEM-Definitionen, DTC-Regeln, beliebigen Formeln, Paketverwaltung oder grafischen Regeleditor. Community-Pakete müssen separat auf korrekte Provenienz, Lizenz, Prüfhypothesen und Schwellen geprüft werden. Keine proprietären Diagnose-Datenbanken übernehmen.
