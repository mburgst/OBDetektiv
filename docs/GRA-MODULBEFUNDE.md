# Tempomat · Fehlerspeicher von ABS und Lenksäulenelektronik

Für den frühen Q5 8R zuerst die [Recherche zu KWP2000 und TP 2.0](Q5-DIAGNOSEWEGE.md) beachten. Die folgenden UDS-Tests belegen keine UDS-Unterstützung am eigenen Fahrzeug.

## Braucht OBDetektiv CarPort?

Nein. CarPort ist eine optionale Vergleichsquelle. Für die eigenen Leseabläufe benötigt OBDetektiv einen belegten Diagnoseweg und das passende Protokoll je Steuergerät. Eine externe Liste mit Teilenummern belegt für sich allein keinen CAN-Diagnoseweg. Die logischen Bezeichnungen 19, 03 und 16 liefern keine Sende- und Antwortkennungen.

Die **Erstidentifikation** hat jetzt einen eigenen Offline-Ablauf für 19, 03 und 16. Er benötigt keine vorab bekannten Identitätsfelder, keine Verbauliste, keinen früheren Kontakt und keinen Referenzscan. Der separate Prüfweg für den **Fehlerspeicher** von 03 oder 16 behält seine eigenen Voraussetzungen. Eine Identitätsbeobachtung kann sich nicht selbst als Vergleichsreferenz bestätigen.

## GD101-Erstidentifikation offline testen

1. **Steuergeräte → 19 · 03 · 16 simulieren** zeigt die zwei gelesenen Identitätsfelder pro virtuellem Steuergerät. Die drei unabhängigen Beispiele verwenden erfundene 11-Bit-CAN-Paare und UDS-Antworten. Sie öffnen keinen Anschluss und ändern weder das manuelle Inventar noch Hardwarefreigaben.
2. **Spannungsabfall testen** zeigt eine unvollständige ABS-Aufnahme. Der zweite Spannungswert liegt bei 11,79 V. Die Teilenummer bleibt sichtbar und die Softwareversion bleibt offen. Bei unbestätigtem Schließen gilt selbst ein Wertepaar als unvollständig.
3. **ID-Aufnahme öffnen …** wertet jeweils eine OBDetektiv-JSON-Datei aus. Im lokalen Windows-Paket liegen die drei Testdateien `gd101-id-19.json`, `gd101-id-03.json` und `gd101-id-16.json` neben der EXE. Neue Ergebnisse ersetzen die vorherige Ansicht. Bei einem Ladefehler werden frühere Ergebnisse ausgeblendet. **ID-Ansicht leeren** lässt die Datei unangetastet.

```powershell
dotnet run --project src/OBDetektiv.Cli -c Release -- gd101-id simulate 19
dotnet run --project src/OBDetektiv.Cli -c Release -- gd101-id simulate 03 supply
dotnet run --project src/OBDetektiv.Cli -c Release -- gd101-id review examples/gd101-id-16.json
```

`gd101-id sample 19` liefert die synthetische Eingabe. Alle Ziele unterstützen im Labor die Fälle `ok`, `no-route`, `kwp`, `wrong-id`, `silent`, `supply`, `negative` und `close`. Fehlende oder ungeklärte Diagnosewege stoppen den Test vor dem ersten Adapterbefehl. Weder Adresssuche noch Protokollwechsel oder automatische Wiederholungen sind Teil des Ablaufs.

### Format einer Erstaufnahme

Das Format `autodiag.gd101-id.v1` dokumentiert je Datei ein Ziel und eine Sitzung, maximal 128 KiB UTF-8. Nur lokal und ohne VIN oder Seriennummer ablegen. Eigene normalisierte Aufnahmen als `manual-unverified` kennzeichnen. `simulation` ist allein für synthetische Daten bestimmt. Originalbeginn mit Zeitzone in `capturedAt`, lokales Pseudonym in `vehicleAlias`. Unbekannte Zeiten nicht ergänzen. Das Werkzeug prüft die Angaben auf Konsistenz und kann die Herkunft nicht authentifizieren.

Für die Zuordnung stehen `address`, `protocol`, `transport`, `routeEvidence`, `requestId` und `responseId`. Der Prüfer unterstützt derzeit nur `uds` und `elm-can11`. Die Herkunft der Adresszuordnung muss gesondert dokumentiert sein. Eine passende Antwort allein beweist weder das logische Ziel noch den Verbau. Keine Beispielkennung am Fahrzeug verwenden.

`initial` enthält den vorgefundenen seriellen Text. `exchanges` enthält höchstens 15 Paare von `command` und `reply` einschließlich des Abschlusszeichens. `startMs` ist relativ zum Aufnahmebeginn, `elapsedMs` die Antwortdauer. Die festen ELM-Einstellungen, Ziel und Filter werden geprüft. Die Identitätsanfragen sind auf F187 und F189 begrenzt. Je Antwort gelten vier Sekunden und für den Ablauf 25 Sekunden als lokale Prüfgrenzen. Nur eine passende, vollständige ISO-TP-Nachricht pro Feld wird akzeptiert. Eine alleinige Zwischenantwort bleibt unvollständig. `closed` dokumentiert den Abschluss. Es gibt keine freie Sendeschnittstelle.

Das Ergebnis enthält die ursprüngliche Zeit, die zugeordneten Antwortbytes, die druckbare ASCII-Vorschau und die beiden Versorgungspunkte, soweit vorhanden. `complete` beschreibt nur die Vollständigkeit des Offline-Befunds. `liveAllowed` bleibt falsch. Die Erstidentifikation zeigt keine Verbauliste und liest keine Fehlercodes. Für einen echten Erstkontakt fehlen weiterhin belegte Diagnosewege und Protokolle je Modul sowie der Nachweis der GD101-Unterstützung am Q5.

## Bedienung ohne Adapter

Im Reiter **Fehlerspeicher** unter **Tempomat** startet **03 ABS simulieren** oder **16 Lenksäule simulieren** jeweils eine eigene virtuelle UDS-Abfrage. Das ABS-Beispiel enthält zwei erfundene Rohcodes. Die virtuelle Lenksäule antwortet mit einer leeren Liste. Jeder Aufruf ersetzt die vorangegangene Offline-Ansicht. Der GD101 bleibt geschlossen.

Mit **CAN-Aufnahme öffnen …** lässt sich eine normalisierte OBDetektiv-Datei auswerten. Im Paket stehen dafür `gra-direct-03.json` und `gra-direct-16.json` bereit. Die Kennungen und Steuergeräte in beiden Dateien sind erfunden. Die Dateien dienen nur dem Offline-Test. Die virtuelle Lenksäule spricht in diesem Beispiel UDS. Das separate Referenzbeispiel weiter unten verwendet KWP2000. Daraus lässt sich das Protokoll des Q5 nicht ableiten.

Unter **Fehlerspeicher → Tempomat · ABS und Lenksäulenelektronik** zeigt **Beispiel ansehen** einen erfundenen ABS-Code und eine ausdrücklich leere Liste für die Lenksäule. **Modulbefund öffnen …** liest eine lokale JSON-Datei. Ein OBDetektiv-Referenzscan allein zeigt den Prüfbedarf. **Ansicht leeren** entfernt die eingeblendete Aufnahme aus der Ansicht. Die Datei bleibt erhalten. Der Suchfilter gilt für Standard-OBD und die bisherige Demo.

Der obere Button **Fehlerspeicher auslesen** bereitet weiterhin nur die bisherige GD101-Einzelabfrage vor. OBD Mode 03 ist der Dienst für gespeicherte Standardcodes. Die gleich geschriebene logische Adresse 03 im Fahrzeugprofil steht für ABS/ESP. Aus der Antwort 7E8 ergeben sich weder der Diagnoseweg zum ABS noch der zur Lenksäulenelektronik. Ein leerer OBD-Befund beantwortet die Frage nach den beiden Speichern nicht.

## Was die Befunde für den Q5 klären können

| Logisches Ziel | Gesuchte unabhängige Beobachtung | Weiterführende Prüfung |
| --- | --- | --- |
| 19 Gateway | Verbau, Erreichbarkeit, Teilenummer, Software und Protokoll | Die Diagnosewege für beide Ziele separat belegen. |
| 03 ABS / ESP | Eigener Fehlerspeicher und Status der Codes | Bremsinformation mit dem vom Motor erkannten Pedalstatus und möglichen GRA-Sperrgründen vergleichen. |
| 16 Lenksäulenelektronik | Eigener Fehlerspeicher und Status der Codes | Hebelstellungen und die beim Motor ankommenden Schaltzustände vergleichen. |

Für den zeitweiligen Ausfall pro Zündzyklus den Erfassungskontext festhalten. Je Aufnahme nur ein Fahrzeug, ein Werkzeug und ein zusammengehöriger Standtest. Ein gemeldeter Code ist ein Prüfhinweis. Eine leere Antwort sagt nichts darüber aus, ob der Motor ein bestimmtes Schaltsignal erkennt. Eine bestätigte fahrzeugspezifische Signalzuordnung bleibt erforderlich.

## Identifikation und direkte Einzelabfrage im Offline-Test

Die Simulation erzeugt zuerst die UDS-Leseanfrage für die Teilenummer (F187), dann für die Softwareversion (F189). Das virtuelle Modul prüft Ziel, Nutzdaten und Reihenfolge. Nur nach exakter Übereinstimmung beider Felder mit der Referenz folgt die Fehlerstatusabfrage (19 02 FF). Die CLI kann auch nach der Identifikation aufhören. Im virtuellen Test lässt sich an `sentFrames` ablesen, welche Anfragen die Gegenstelle erhalten hat. Diese Liste enthält ausschließlich simulierte CAN-Rahmen.

```powershell
dotnet run --project src/OBDetektiv.Cli -c Release -- gra-direct simulate 03 identity
dotnet run --project src/OBDetektiv.Cli -c Release -- gra-direct simulate 16 faults
dotnet run --project src/OBDetektiv.Cli -c Release -- gra-direct simulate 03 mismatch
dotnet run --project src/OBDetektiv.Cli -c Release -- gra-direct review examples/gra-direct-03.json
```

Zusätzliche Szenarien sind `supply` für einen Spannungsabfall vor dem Fehlerspeicher, `silent` für die ausbleibende erste Antwort und `negative` für eine abgelehnte Fehlerstatusabfrage. `gra-direct sample 03` oder `gra-direct sample 16` liefert die synthetische Eingabedatei.

### Eigene normalisierte CAN-Aufzeichnung

Nur unabhängig dokumentierte, bereits vorliegende Beobachtungen eines zusammengehörigen Tests verwenden. Die Auswertung öffnet weder eine serielle Schnittstelle noch eine Hersteller-DLL. Sie kann keine Route freigeben. Kein allgemeiner Import von Busmitschnitten oder Herstellerdateien.

- `autodiag.gra-direct.v1`, maximal 128 KiB UTF-8. `reference` enthält den Referenzscan einschließlich Quelle, Aufnahmebeginn mit expliziter Zeitzone, Fahrzeugalias und der Meldungen zu 19 sowie dem gewählten Ziel `address` (03 oder 16). Verbau und Antwort müssen jeweils dokumentiert sein. Für 19 ist die gemeldete Identität erforderlich, für das Ziel das Protokoll UDS. Ohne passende Daten bleibt der betreffende Schritt offen.
- `scope` ist `identity` für höchstens zwei Schritte oder `faults` für höchstens drei. Unbekannte Zielidentität darf im ersten Fall als Beobachtung vorliegen. Eine eigene Beobachtung ersetzt keine Vergleichsreferenz. Teilenummer und Softwareversion bleiben eine druckbare ASCII-Vorschau ohne herstellerspezifische Umdeutung. Führende Nullen und Großschreibung werden exakt verglichen.
- `requestId` und `responseId` sind unterschiedliche dreistellige Hexangaben aus der Aufzeichnung. Unterstützt wird hier nur die eingegrenzte 11-Bit-CAN-Darstellung mit ISO-TP. Die Standard-OBD-Kennungen 7DF bis 7EF sind ausgeschlossen. Alle Daten werden ausschließlich als Eingabe für den Decoder behandelt.
- Pro Eintrag unter `exchanges` steht `startMs` relativ zum Aufnahmebeginn, `voltage` in Volt für den vorher dokumentierten Versorgungspunkt und `requestFrame` für den aufgezeichneten Anfragerahmen mit CAN-ID und Längenbyte. Jedes Element von `replies` enthält die Abschlusszeit `elapsedMs` relativ zur jeweiligen Anfrage und unter `frames` alle zugehörigen Datenrahmen dieser Antwort in Reihenfolge. Keine Flusskontrollrahmen einfügen. Antwortzeiten nicht schätzen. Ausbleibende Antwort als leere Antwortfolge dokumentieren.
- Pro Schritt höchstens vier Sekunden, bis zu acht Zwischenantworten und insgesamt 25 Sekunden als interne Prüfgrenzen. Abbruch bei fehlender oder außerhalb des Entwicklungsbereichs liegender Spannung, abweichender Identität, falscher Zuordnung, ungültiger Reihenfolge oder nicht eindeutiger Antwort. Keine Wiederholung. Eine Übernahme von Rohcodes setzt einen auswertbaren Status voraus. Details stehen in `steps`, `unusedExchanges` und `faults` des Ergebnisses.

Die Auswertung prüft Anwendungsdaten und Rahmen einer Aufzeichnung. Gateway-Verbindungsaufbau, reale Adaptereinstellungen, tatsächliche Flusskontrolle und die Eignung des GD101 für das jeweilige Ziel sind damit nicht nachgewiesen.

## Dateiformat und CLI für Referenzbefunde

```powershell
dotnet run --project src/OBDetektiv.Cli -c Release -- gra-module-faults examples/gra-module-faults-demo.json
dotnet run --project src/OBDetektiv.Cli -c Release -- gra-module-faults examples/reference-baseline-demo.json
```

Im Windows-Paket liegen die Datei `gra-module-faults-demo.json` und diese Anleitung neben der EXE. Der CLI-Parameter `demo` erzeugt die synthetische Eingabe. Eigene normalisierte Beobachtungen separat anlegen. Keine Herstellerdateien, fremden Beschreibungen, VIN oder personenbezogenen Angaben übernehmen. Lokale Dateien sind unverschlüsselt.

- `autodiag.gra-module-faults.v1` enthält `reference` (eine vollständige Aufnahme nach `autodiag.reference-scan.v1`) und `faults` (höchstens zwei Einträge). Quelle `manual-unverified` für eigene externe Angaben oder `simulation` für Testdaten, Originalzeit mit Offset, Fahrzeugalias, Werkzeug und Version. Unbekannte Identitätsfelder weglassen oder null verwenden, keine Beispielwerte übernehmen. Fehlt die Aufnahmezeit, keine Zeit erfinden. Maximal 128 KiB UTF-8. Siehe im Repository `docs/REFERENCE-SCANS.md`.
- Pro `address` genau eine Beobachtung oder gar keine. Erlaubt sind `03` und `16`. Fehlt der Eintrag, bleibt die Liste unbekannt. Die Zuordnung zu den Referenzmodulen ist manuell und unbestätigt.
- `kind` = `reported-codes` mit `codes` als Liste von 1 bis 128 eindeutigen Rohcodes, jeweils höchstens 24 ASCII-Buchstaben, Ziffern oder Bindestriche mit mindestens einer Ziffer. `reported-empty` ausschließlich bei ausdrücklich bestätigter leerer Liste. Weitere Zustände sind `timeout`, `no-response`, `unsupported` und `negative`. Bei KWP2000 nur solche externen Angaben. Keine Deutung proprietärer Datensätze.
- `uds-1902ff` nur für ausdrücklich zugeordnete UDS-Antworten auf die bestehende Statusabfrage mit Maske FF. `replies` enthält je Nachricht `elapsedMs` relativ zum Beginn dieser Abfrage und `hex` als vollständige Anwendungsantwort ohne CAN-Header oder Padding. Keine Sendefunktion. Der vorhandene Offline-Decoder begrenzt die Wiedergabe auf 64 Nachrichten, 4 Sekunden und acht Zwischenantworten. Fremde oder weitere Antworten, ungültige Datensätze und widersprüchliche Statusbits ergeben keine verwertbare Liste. Eine leere Positivantwort gilt nur für die unterstützten Statusbits. Rohcodes bleiben hexadezimal.
- Ausgabe `autodiag.gra-module-report.v1` mit ursprünglicher Referenz, Gateway-Hinweis, getrennten Modulergebnissen und Folgeprüfung. Unbekannte Listen bleiben null. Eine ungültige Datei verwirft die vorigen Modulzeilen. Kein automatischer Abgleich mit der Motorabfrage oder einer anderen Sitzung.

## Noch offen vor einer echten Abfrage

Für das konkrete Fahrzeug fehlen bestätigte Adressierung über das Gateway, Protokoll und Identität pro Modul sowie der Nachweis des lesenden Dienstes und des Transports mit dem GD101. Logische Adressen, Referenzdaten und Simulationen geben keinen Zugriff frei. Keine Adresssuche, keine automatische Wiederholung, keine Löschung. Eine echte Abfrage benötigt eine separate ausdrückliche Freigabe und stabile Versorgung im Stand.
