# Ereignisevidenz und Reparaturvergleich (0.9.14)

Private, rein lokale Offline-Auswertung. Keine OEM-Sollwerte, keine Reparaturbestätigung.

## Bedienung
In der Messwert-Workbench die spätere Messwertaufnahme und das gewünschte Offline-Paket laden. „Frühere Aufnahme vergleichen“ öffnet eine ältere Telemetrie-JSON. Beide Aufnahmen müssen dieselbe Quellenkennung und Fahrzeugbezeichnung besitzen, zeitlich getrennt und aufsteigend sein. Dies authentifiziert weder Fahrzeug noch Quelle. Die Regeln gelten identisch für beide Aufnahmen; die Suchzeit beginnt je Aufnahme, nicht zwingend beim Motorstart.

Für die Aktenübernahme zunächst eine numerische Messwertakte aus der Workbench erstellen (Thema coolant oder battery). Ereignisse auswerten, dann „In bestehende Messwertakte übernehmen“. Nur bei identischem Fingerabdruck der Aufnahme und des Pakets erfolgt die Übernahme. Die Akte enthält das Regelpaket und die Messwerte, nicht einen beliebig importierten Ergebnisbericht. Bei jeder Auswertung werden Ereignisse neu berechnet. Erkannte Ereignisse erzeugen qualitative Prüfschritte, Hypothesen und Evidenzlinks. Ausbleibende Ereignisse widerlegen keine Hypothese. Die HTML-Ausgabe enthält dieselbe Zusammenfassung. Die Übernahme verändert die Evidenzrevision; alte Notizen bleiben erhalten. Nur ein Paket pro Akte, Ersetzen erfolgt ausdrücklich; die Akte muss separat gespeichert werden.

## CLI
```powershell
dotnet run --project src/OBDetektiv.Cli -- repair-compare examples/q5-offline-package.json before.json after.json
dotnet run --project src/OBDetektiv.Cli -- dossier telemetry coolant after.json unknown case.json
dotnet run --project src/OBDetektiv.Cli -- dossier attach-events case.json examples/q5-offline-package.json case-events.json
dotnet run --project src/OBDetektiv.Cli -- investigation case-events.json
dotnet run --project src/OBDetektiv.Cli -- dossier html case-events.json case-events.html
```

## Grenzen
Je Regel werden bekannte, unbekannte, passende Rahmen, große Zeitlücken und Beobachtungsspannen angegeben. Ausreichende Gelegenheit bedeutet mindestens einen Abschnitt bekannter Rahmen, der die Mindestspanne und Mindeststichprobenzahl der Regel erfüllt. Es ist keine Aussage über vergleichbare Last, Temperatur, Messrate oder Fahrbedingungen. `insufficient-observation` bzw. `incomplete-data` haben Vorrang. `not-observed-later` bedeutet nur, dass die Regel in der späteren Aufnahme kein Ereignis erkannt hat. Prozentwerte sind Anteile bekannter Stichproben, keine Zeitanteile. Ereignisanzahlen können bei ungleicher Aufnahmedauer nicht direkt als Verbesserung bewertet werden. Keine automatische Fahrfreigabe. Daten und Dateien vor Weitergabe prüfen. Die bestehende Obergrenze von 3600 Rahmen pro Aufnahme gilt weiter. Kein vollständiger GUI- oder Hardwaretest.
