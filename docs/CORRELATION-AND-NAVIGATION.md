# OBDetektiv 0.9.17: Messwertkorrelation, Labor und Funktionssuche

## Messwertkorrelation
In der Messwert-Workbench mindestens zwei unterschiedliche Messgrößen auswählen. Maximal vier UI-Messgrößen (CLI bis acht), Zeitlückengrenze im Zeitreihenbereich eingeben, dann „Korrelation berechnen“. Auswertung der gesamten Aufnahme, nicht nur des sichtbaren Ausschnitts. Die Ergebnisse werden bei Wechsel der Aufnahme, Messgrößen oder Zeitreihenparameter verworfen. Keine neue Seite.

- Pearson-r für paarweise vollständige Niveaus; mindestens drei Wertepaarungen.
- Raten: (aktueller - vorheriger Wert) / positive Zeitdifferenz, nur direkt benachbarte, eindeutige, vollständige Messrahmen mit Zeitabstand innerhalb der Grenze. Kein Überbrücken von Lücken oder fehlenden Werten.
- Rahmen in Gruppen mit doppeltem Zeitstempel sind vollständig ausgeschlossen, auch für Raten. Niveauanalyse berücksichtigt ansonsten alle gültigen Paare der Aufnahme, unabhängig von Abständen.
- Konstante Reihen oder weniger als drei Paare ergeben `null`, nicht null Prozent oder r=0. Je Paar werden Fallzahl, Status und ausgeschlossene Rahmen/Intervalle angegeben.
- Online-Momente benötigen keine Sortierung, keine Kopien sämtlicher Paare. Ein indizierter Messwertpuffer hat maximal 8 × 3600 Werte; höchstens 28 Paarergebnisse. Das bestehende Darstellungs-Limit gilt weiter.
- Korrelation ist keine Kausalität, keine Signifikanzprüfung, kein Sollwert und keine Aussage über einen Defekt. Gemeinsame Trends, Last oder sequenzielle Abfragen können Korrelation erzeugen.

## Virtuelles Messlabor
Im bestehenden virtuellen ECU-Labor steht ein zweiter numerischer Laborbereich zur Verfügung. Sechs Szenarien: Warmlauf (`warmup`), niedriges Plateau (`coolant-low`), konstante Temperatur (`coolant-flat`), stabile Spannung (`voltage-steady`), Einbrüche (`voltage-dips`), Aufzeichnungslücke (`voltage-gap`). Deterministische synthetische Rahmen mit festem Beginn 2000-01-01 UTC, 5 s nominalem Abtastabstand und 15 min Gesamtdauer. Keine verifizierten Fahrzeug- oder Sensorcharakteristika. Die Lücke enthält keine künstlichen Zwischenmesswerte. Bestätigung vor Übernahme in die Workbench oder Diagnoseakte. In der Workbench werden passende Instrumentenprofile gewählt; die Akte verwendet bestehende adaptive Auswertung.

```powershell
# Nur Simulation, kein Adapter erforderlich. PowerShell 7 empfohlen.
dotnet run --project src/OBDetektiv.Cli -- telemetry-lab list
dotnet run --project src/OBDetektiv.Cli -- telemetry-lab recording voltage-dips | Set-Content OBDetektiv-lab.json -Encoding utf8
dotnet run --project src/OBDetektiv.Cli -- correlation-review OBDetektiv-lab.json 5 rpm voltage load
dotnet run --project src/OBDetektiv.Cli -- telemetry-lab dossier coolant-flat
```

## Funktionssuche
Im Kopfbereich „Funktionssuche“ öffnen, nach Namen, Gruppe oder Stichwort suchen (z.B. GD101, RESUME, CSV, Backup). Der Auswahldialog ist nach Themen gruppiert, durchsucht deutsche und englische Bezeichnungen und öffnet die gewählte Seite. Keine Diagnose wird durch Navigation ausgeführt. Die bisherigen Tab-Indizes bleiben erhalten. Keine globale Tastenkombination oder vollständige Neugruppierung der Tab-Leiste in dieser Version.

## Importgrenzen
Eigenständige Telemetrie-JSON-Dateien: maximal 16 MiB, 3600 Rahmen, genau die bekannten Standardmessgrößen je Rahmen. Expliziter Zeitzonenoffset bzw. Z und explizites `value`-Feld (null bei fehlendem Wert). Unbekannte oder doppelte Felder werden abgelehnt, ebenso eine während der begrenzten Leseoperation erkannte Größenänderung und ungültiges UTF-8. Gleich große Änderungen sind damit nicht ausgeschlossen. Bereits vorhandene, korrekt serialisierte Dateien bleiben im selben Schema. Diese Verschärfung betrifft die eigenständige Telemetrie-Datei; verschachtelte Datenformate haben ihre bisherigen Validatoren.

## Teststatus
Keine native Hardwareänderung. C#-Tests und CI-Schritte liegen im Quellcode, sind in der Umgebung ohne SDK nicht ausführbar. Python-Referenztests und statische Prüfungen sind keine Laufzeitvalidierung. Keine Veröffentlichung und kein Hardwareerfolg behauptet.
