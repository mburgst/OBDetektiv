# Recorderplanung, Triggeranalyse und elektrische Prüfhilfe (0.9.25)

Eigenständig implementiert, MIT, keine zusätzlichen Paketabhängigkeiten. Die drei Funktionen sind ausschließlich offline. Keine zusätzlichen ECU-Anfragen.

## Virtueller Recorderplan

`dotnet run --project src/OBDetektiv.Cli -- recorder-plan battery`

Das Kühlsystemprofil wählt Zielintervalle für Temperatur (1000 ms), Drehzahl (250 ms), Last (500 ms) und Geschwindigkeit (1000 ms); das Bordnetzprofil für Spannung (250 ms), Drehzahl (500 ms) und Last (1000 ms). Je simuliertem Tick werden höchstens zwei fällige Größen ausgewählt. Älteste Fälligkeit hat Vorrang, dann kleinere Prioritätszahl, dann ID. Verspätete Auswahl fasst fällige Slots zusammen und zählt die ausgelassenen Slots, nicht mehrere erfundene Messungen. Nicht ausgewählte Größen bleiben fällig. Am Ende noch nicht bediente Slots werden nicht in der Auslassungsstatistik gezählt. Keine Hardware-Abtastraten garantiert; Auswahl ist keine Messung. Der virtuelle Testlauf enthält eine Zeitlücke.

## Triggeranalyse

`dotnet run --project src/OBDetektiv.Cli -- trigger-review examples/trigger-voltage-demo.json voltage below 12.5 0.2 2 2 2`

Die Beispielaufnahme ist vollständig synthetisch. Der Suchwert ist kein bestätigter Audi-Grenzwert. Erwartet: zwei Übertritte bei Rahmen 2 und 7 (0-basiert). Bei fallendem Trigger wird erst ab `threshold + hysteresis` scharfgeschaltet, bei steigendem Trigger unterhalb bzw. gleich `threshold - hysteresis`. Ein Trigger erfordert eine strikt unter-/überschreitende Stichprobe im selben zusammenhängenden Messabschnitt. Eine von Anfang an auffällige Stichprobe löst nicht automatisch aus. Unbekannte Werte, alle Rahmen mit doppeltem Zeitstempel und Abtastlücken über dem Limit unterbrechen den Zusammenhang. Keine Interpolation. Angezeigte Vor-/Nachlaufspannen entsprechen vorhandenen Rahmen innerhalb der angeforderten Zeitgrenzen; `fullBefore/After` ist konservativ, nur wenn die angeforderte Spanne tatsächlich erreicht wird. Fenster können sich überlappen. Maximal 100 Detailfenster; gesamte Trefferzahl bleibt erhalten. Maximal 3600 Rahmen; ausschließlich Standardmessgrößen. CLI verwendet Dezimalpunkt; UI akzeptiert zusätzlich lokale Dezimalnotation.

In der Messwert-Workbench den Abschnitt Triggeranalyse öffnen, Messgröße/Schwelle/Hysterese/Zeiten angeben und die Aufnahme untersuchen. Marker werden nur aus der aktuellen Auswertung übernommen, vorhandene Marker bleiben erhalten und können im Workspace gespeichert werden. Die Analyse wird bei Parameter- oder Aufnahmewchsel verworfen. Ein Trigger ist eine Beobachtung, kein Bauteildefekt. Kein Export separater Fenstermesswertdateien oder kontinuierlicher Ringpuffer.

## Elektrische Prüfhilfe

`dotnet run --project src/OBDetektiv.Cli -- electrical-plan examples/dossier-demo.json`

Die Diagnoseakte und beide HTML-Ausgabepfade zeigen auf Basis desselben Messwertplans Hinweise für Tempomatsignale, Kühlsystem und Bordnetz. Bekannte und fehlende Werte und die Quelle bleiben erhalten. Hinweise sind keine selbständigen, automatisch erledigten Prüfaufgaben; vorhandenes Prüfjournal für Dokumentation nutzen. ECU-Spannung und Klemmenspannung nicht gleichsetzen, Ansaugluft ist nicht zwangsläufig Außentemperatur. Keine unbestätigten Pinbelegungen, keine Überbrückung, keine Betätigung während der Fahrt. Für physische elektrische Messungen sind Fachkenntnis und verifizierte Stromlaufpläne nötig.

## Prüfung

Neue C#-Fälle stehen in `tests/OBDetektiv.Checks/Program.cs`. Offline-Validierung und CI wurden um CLI-Smoke-Aufrufe erweitert. Ein tatsächlicher .NET-Build, UI-Smoke-Test und GD101-Test bleiben bis zur Ausführung offen.
