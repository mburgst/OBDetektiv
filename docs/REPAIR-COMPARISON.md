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

## Betriebsbedingungen und Grenzen

Die Auswertung nennt bekannte, unbekannte und passende Rahmen, große Lücken und Beobachtungsspannen. Die früheste Auswertezeit, Mindestzahl, Mindestdauer und größte erlaubte Lücke kommen aus der jeweiligen Regel. Fehlende Werte und große Lücken trennen die Beobachtungen. Die Statuswerte `insufficient-observation` und `incomplete-data` haben Vorrang.

Bei Regeln wie „niedrige Kühlmitteltemperatur während der Fahrt“ müssen die späteren Werte auch die erforderliche Fahrzeugbewegung abdecken. Die Nachprüfung nutzt Last, Drehzahl und Geschwindigkeit als Kontext, wenn die Regel weitere Messgrößen enthält. Liegen für das frühere Ereignis Lastwerte vor, wird jedes beobachtete Zehn-Prozentpunkte-Band getrennt geprüft. Bei fehlender Gelegenheit bleibt der Befund mit `insufficient-conditions` offen. Fehlende Lastwerte in der gesamten früheren Aufnahme erlauben nur die Aussage, dass die Regel in der späteren Aufnahme kein Ereignis erkannt hat. Der Lastvergleich bleibt dann ausdrücklich offen.

`not-observed-later` ist kein Reparaturnachweis. Prozentwerte beschreiben bekannte Stichproben. Bei ungleicher Dauer oder Abtastung ist eine kleinere Zahl von Ereignissen allein keine Verbesserung. Es gelten weiterhin höchstens 3.600 Rahmen je Aufnahme. Weitere Beispiele stehen unter [Termine und Nachprüfung](TERMINE-UND-NACHPRUEFUNG.md).
