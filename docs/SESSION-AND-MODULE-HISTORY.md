# Diagnose-Cockpit und Steuergerätehistorie (v0.9.26)

## Ziel
Ein durchgängiger lokaler Diagnoseablauf statt weiterer isolierter Funktionen. Die Diagnoseakte bleibt die einzige Quelle für Prüfentscheidungen. Die neue Übersicht ist eine Projektion des aktuellen, validierten Dossier- und Messwertplans; keine zweite Regelengine.

## Diagnose-Cockpit
In der vorhandenen Diagnoseakte werden Symptom, Datenbeschaffung, Fehlerkontext, Prüfstatus und offene Reparaturkontrolle zusammengefasst. Offene, dokumentierte, blockierte und zurückgestellte Schritte werden getrennt gezählt. Zwei Vorschläge bleiben bewusst getrennt: nächste nicht dokumentierte Journalaufgabe und nächster Messhinweis. Die vorhandene Priorität wird nicht durch künstliche Wahrscheinlichkeiten ersetzt. Schnellzugriffe wechseln ausschließlich die Ansicht. Keine automatisch gestarteten Abfragen oder Übernahmen.

Die Qualität zählt Messwertplan-Einträge (nicht einzelne Samples und nicht den Anteil reparierter Funktionen). Der Vergleich von Zeitpunkten verwendet den Anfang und das Ende der vorhandenen Aufzeichnung sowie den Zeitpunkt des zugeordneten Fehlerbefunds, soweit vorhanden. Zeitliche Überlappung bestätigt weder dasselbe Fahrzeug noch eine Ursache; manuelle Signalphasen bleiben ohne erfundene Zeit. Die Übersicht wird bei Aktenänderungen neu berechnet und in beiden HTML-Berichtspfaden ausgegeben. Kein neues Dateiformat erforderlich.

## Modulhistorie
In der Steuergeräteansicht unter dem unabhängigen Referenzvergleich die ältere Datei links/oben und die neuere als zweite Datei öffnen. Beide müssen vom gleichen Werkzeug stammen. Den Bereich „Steuergerätehistorie“ öffnen und „Historie auswerten“ wählen. Das synthetische Beispiel ersetzt nur die beiden Eingabefelder und sendet nichts. Die CLI akzeptiert zwei bis 32 Aufnahmen in streng aufsteigender Zeitfolge. Alle müssen dieselbe Quellenklasse, lokale Fahrzeugkennung und Werkzeugbezeichnung tragen. Werkzeugversionen dürfen sich unterscheiden; sie bleiben pro Aufnahme sichtbar und markieren potenzielle Störfaktoren bei Änderungen.

Je Steuergerät werden beobachtete Antwort-, Verbau- und Identitätsangaben mit Originalzeit aufgelistet. Identitätsfelder werden nur bei zwei positiven Antwortzuständen verglichen. Unbekannte oder nicht geprüfte Werte erzeugen keinen Änderungsbefund; Lücken werden nicht übersprungen. Eine Antwort trotz gemeldetem Nichtverbau wird als Widerspruch gezählt. Ein Unterschied ist kein Nachweis eines Hardwaredefekts oder ECU-Tauschs. Es gibt keine automatische ECU-Identitätsbestätigung, keinen VIN-Abgleich, keine automatische Historienzuordnung in SQLite und keine vollständige OEM-DTC-Historie.

## CLI (vollständig offline)

```powershell
dotnet run --project src/OBDetektiv.Cli -- session-review examples/dossier-demo.json
dotnet run --project src/OBDetektiv.Cli -- module-history examples/reference-baseline-demo.json examples/reference-history-demo.json
```

Beide Befehle geben JSON aus. Eingaben aus verschiedenen Fahrzeugen oder Quellen nicht vermischen. Die Ausgaben können private Informationen enthalten; vor Weitergabe überprüfen.

## Robustheit
Verschachtelte Messwertaufnahmen in Diagnoseakten nutzen jetzt dieselbe Strukturprüfung wie eigenständige Aufnahmen; unbekannte Werte müssen explizit `null` sein. Case-insensitive doppelte JSON-Felder werden abgelehnt. Alte unvollständige Dateien müssen korrigiert werden. Kein neues Paket, keine fremde Implementierung, keine Änderung der nativen J2534-Dateien.

## Grenzen
Quellcode-Checkpoint, noch kein C#-Build oder UI-Test. Keine neue Fahrzeugkommunikation. MIT, kostenlos, kein Cloud-Zwang, unabhängige Implementierung. Weiterhin P0: vollständigen Build ausführen, Tests und GUI prüfen, anschließend GD101 und verifizierte Audi-Definitionen.
