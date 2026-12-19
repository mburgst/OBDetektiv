# Virtuelles ECU-Labor und Hypothesen — v0.9.9

## Ziel und Grenzen

Die virtuelle ECU testet vorhandene Anwendungsschicht-Decoder. Keine Simulation des physischen CAN-Busses, keine TP2.0-Kanalsteuerung, kein J2534-Treibertest. Keine neuen ECU-Anfragen, DIDs oder Routen. Es werden ausschließlich die vier in `UdsRead` bereits benannten Lesedienste genutzt. Alle Antworten sind eigenständig konstruierte synthetische Fixtures; keine aus anderen Programmen übernommenen Implementierungen oder realen Fahrzeugdaten. Die Zeitwerte und die 4s/8-Pending-Grenze modellieren den vorhandenen OBDetektiv-Offline-Decoder, keine garantierten Fahrzeugtimings. Der finale virtuelle Befund und dessen eingebettete Identitäts-/DTC-Felder bleiben `simulation`; der Zeitstempel Unix epoch ist ein synthetischer Platzhalter.

## Bedienung

In der Hardware-Gruppe der Übersicht das virtuelle ECU-Labor öffnen. Dienst und Szenario wählen und die Ausgabe auswerten, oder alle Szenarien ausführen. Nach einem Auswahlwechsel wird das bisherige Ergebnis verworfen. Die 49 Kombinationen (12 Szenarien für alle vier Dienste plus ein zusätzliches ausschließlich für DTC) decken positive, verzögerte, abgelehnte, fehlende, fremde, verkürzte und ungültig kodierte Antworten sowie Grenzfälle ab. Erwartet/erhalten bezieht sich allein auf die Offline-Auswertung.

```powershell
dotnet run --project src/OBDetektiv.Cli -- lab list
dotnet run --project src/OBDetektiv.Cli -- lab run part delayed
dotnet run --project src/OBDetektiv.Cli -- lab suite
dotnet run --project src/OBDetektiv.Cli -- hypotheses examples/dossier-demo.json
```

Die Suite ist deterministisch und liefert einen Nichtnull-Exitcode bei Abweichungen. Die JSON-Ausgabe enthält synthetische Ereignisse und erwartete Ergebnisse. Keine native Abfrage wird ausgelöst. Ungültige Hex-Eingaben im Offline-Trace werden als `invalid` ohne finales Ergebnis behandelt; ein fehlerhafter Eingabestring wird nicht als Rohdatenbefund ausgegeben.

## Hypothesen

Die Diagnoseakte berechnet gemeinsam mit ihrem bereits vorhandenen DossierReview eine qualitative Übersicht aus denselben validierten Befunden und derselben Evidenzrevision. Standardmäßig sind offene Hypothesen ausgeblendet; ein Umschalter zeigt alle. CLI liefert immer alle.

- `supported-for-review`: Beobachtung stützt eine gezielte Prüfung, nicht die Behauptung eines defekten Bauteils.
- `counterevidence`: vorliegender Gegenbefund für genau die beobachtete Handlung, kein Ausschluss intermittierender Fehler.
- `open`: keine gerichtete Evidenz. Fehlende Werte sind keine Gegenbefunde.
- `mixed`: vorgesehener Status bei zugleich unterstützenden und gegenläufigen Hinweisen; aktuelle Regeln erzeugen ihn noch nicht.

Beim GRA-Signalpfad ist nur die Kombination aus erwarteter Lenksäulenbeobachtung und unverändertem Motorwert ein gerichteter Hinweis auf Prüfung der Signalweiterleitung / Zuordnung. Fehlende Gegenmessung bleibt offen. Automatik: Kupplungshypothese entfällt. Unbekannte Getriebevariante: kein gerichteter Kupplungsbefund. Kühlsystem und Batterie: lediglich Kontext und geeignete Prüfungen, kein spezifischer Bauteilverdacht ohne zusätzliche Daten. Fehlercodes aus dem Dossier bleiben separat; sie fließen noch nicht in dieses Hypothesenmodell ein. Nächster undokumentierter Prüfschritt stammt aus der vorhandenen Aktenlogik, nicht aus einer künstlichen Wahrscheinlichkeit.

## Tests und Veröffentlichung

Neue C#-Assertions für alle 49 virtuellen Kombinationen, Quellenkonsistenz, leere vs fehlende DTC, fehlende Gegenmessung, Änderung nach neuer Evidenz und Automatik. Der CI-Workflow führt Suite und Hypothesenbeispiel aus. Vor einem realen Test müssen Build, Checks und GUI lokal validiert werden. MIT, kostenlose Upstream-Nutzung, Clean-Room-Regeln und keine verpflichtende Cloud/KI bleiben unverändert.
