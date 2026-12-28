# Thermostat prüfen

Beim Q5 steht die Temperaturanzeige nicht dauerhaft auf 90. OBDetektiv prüft, wie sich die gemessene Kühlmitteltemperatur entwickelt und welche Fragen offenbleiben. Die Fahrzeugabfrage ist experimentell.

## Muss die Anzeige immer auf 90 stehen?

Die genaue Kennlinie der Anzeige und die Sollwerte der Motorvariante sind hier offen. Dokumentiere die Beobachtung am Kombiinstrument getrennt vom Messwert. Ein Temperaturabfall kann Anlass geben, Kühlkreislauf und Geber prüfen zu lassen. Ein einzelner Code wie **P0128** belegt keinen Bauteildefekt. Wenn die Messkurve unauffällig ist, nennt die Auswertung das ausdrücklich als Gegenbefund.

## Ablauf mit OBDetektiv

Es gibt zwei Tests. Der **Standtest** läuft 30 Minuten im Leerlauf. Der **Fahrtest** zeichnet 25 Minuten während der Fahrt auf und zeigt am deutlichsten, ob der Motor bei Fahrt abkühlt. Beide beginnen mit kaltem Motor.

1. Auto mindestens 6 Stunden stehen lassen, am besten über Nacht. Der Motor muss ganz kalt sein.
2. Kühlmittelstand bei kaltem Motor prüfen (zwischen MIN und MAX). Ist zu wenig drin, zuerst auffüllen bzw. die Ursache klären.
3. Eine separat freigegebene Fehlerspeicherlesung im Stand vor dem Wechsel zur Messung privat sichern. Die erneute Adapterauswahl kann den aktuellen Befund aus der Ansicht entfernen. Unter **Thermostat-Prüfung** kontrollieren, welche Codes tatsächlich einfließen. Unabhängige Beispiele und neu geladene Dateien werden in der Oberfläche getrennt ausgewertet.
4. **Live-Daten → Thermostat-Prüfung → Standtest einstellen** (180 Messungen alle 10 s, 30 min) oder **Fahrtest einstellen** (300 Messungen alle 5 s, 25 min, Aufzeichnung während der Fahrt). Außentemperatur eintragen.
5. Heizung, Gebläse, Sitzheizung und Heckscheibenheizung aus. Motor starten, Bedingungen bestätigen, **Live-Messung starten**.
   - Standtest: Motor 30 Minuten im Leerlauf laufen lassen, Fahrzeug nicht bewegen.
   - Fahrtest: Laptop sicher verstauen (nicht auf dem Beifahrersitz lose liegen lassen), USB-Kabel so führen, dass es Pedale und Wählhebel nicht berührt. Dann losfahren, möglichst Landstraße oder Autobahn mit gleichmäßiger Geschwindigkeit. **Während der Fahrt nichts am Laptop bedienen.** Die Aufzeichnung endet von selbst.
6. Im Stand nach dem Ende **JSON speichern**. Die Bewertung steht unter **Thermostat-Prüfung**.

Für die Softwareauswertung genügt die Aufzeichnung. Keine Schläuche am laufenden Motor anfassen. Kühlmittelstand nur am kalten Motor prüfen. Siehe die [Hinweise des ADAC zum Kühlmittel](https://www.adac.de/verkehr/tanken-kraftstoff-antrieb/tipps-zum-tanken/kuehlmittel-motor/). Die Voreinstellungen sind Zeitfenster der Software. Unnötigen Motorlauf vermeiden, siehe [§ 30 StVO](https://www.gesetze-im-internet.de/stvo_2013/__30.html).

## Was geprüft wird

| Prüfung | Grundlage | Auffällig, wenn |
| --- | --- | --- |
| Temperaturgeber | Kühlmittel, Ansaugluft und Außentemperatur beim Kaltstart | −40 °C oder über 140 °C (Leitungsfehler), Sprung um 15 °C oder mehr innerhalb von 30 s. Abweichung über 10 °C zur Ansaugluft beim Kaltstart gilt als Hinweis. |
| Warmlaufkurve | Zeit bis 40, 60, 75 und 80 °C im Leerlauf | Temperatur steigt nach mindestens 15 min kaum noch (unter 0,3 °C/min in den letzten 5 min) und bleibt unter 75 °C, oder nach 25 min unter 60 °C. Zwischen 75 und 80 °C: grenzwertig. |
| Regelverhalten warm | Verlauf nach Erreichen von 80 °C | Abfall um 8 °C oder mehr. Bei importierten Fahrdaten mit Geschwindigkeit wird der Abfall bei Fahrt ausdrücklich benannt. |
| Überhitzung | Höchstwert | 110 °C oder mehr. Ab 105 °C Hinweis. |
| Fehlerspeicher | Codes aus Mode 03, 07 und 0A | P0128, P0125, P0126, P2181 (zu kalt), P0115–P0119 (Geber), P0217 (zu heiß) |

Alle Grenzen sind allgemeine Erfahrungswerte für Pkw, keine Herstellervorgaben. Ein Diesel wird im Leerlauf langsam warm, im Winter kann das 20–30 Minuten dauern. Deshalb gilt erst ein klares Stehenbleiben der Temperatur als auffällig, nicht ein langsamer Anstieg.

## Abhilfe

**Verdacht Thermostat offen**

1. Kühlmittelstand bei kaltem Motor prüfen.
2. Den Temperaturverlauf in der Werkstatt mit einer unabhängigen Messung und den Herstellervorgaben für die konkrete Motorvariante abgleichen lassen.
3. Nach einer bestätigten Reparatur die Messung unter vergleichbaren Bedingungen wiederholen. Beide JSON-Dateien getrennt aufbewahren.

**Verdacht Temperaturgeber**

Stecker am Geber prüfen (Korrosion, Sitz), Geber und Leitung in der Werkstatt prüfen lassen, gegebenenfalls den Geber tauschen. Erst danach das Thermostat beurteilen.

**Überhitzung**

Motor abstellen und abkühlen lassen, Ausgleichsbehälter nicht heiß öffnen. Kühlmittelstand, Undichtigkeiten, Lüfter, Thermostat und Wasserpumpe in der Werkstatt prüfen lassen. Nicht weiterfahren, bevor die Ursache klar ist.

OBDetektiv löscht keine Fehlercodes. Das Ausbleiben von P0128 allein belegt keinen Reparaturerfolg.

## Fahrtdaten

Beim Fahrtest liest OBDetektiv dieselben Standardwerte wie im Stand, nur lesend, und hört bei der ersten Störung ohne Wiederholung auf. Fehlerspeicher und alle anderen Abfragen bleiben dem Stand vorbehalten. Die Thermostat-Prüfung erkennt einen Temperaturabfall bei Geschwindigkeit und benennt ihn. Fahrtdaten aus einem anderen Gerät lassen sich auch als CSV importieren (siehe [CSV und TSV importieren](EXTERNAL-MEASUREMENTS.md)).

## Bericht

Unter **Berichte → Diagnosebericht für diesen Termin** entsteht eine HTML-Datei mit Fehlerspeicher, Live-Auswertung, Thermostat-Prüfung und Notizen. Per CLI: `visit-report bericht.html --live messung.json --codes P0128 --ambient 5`.

## Kommandozeile

```
OBDetektiv.Cli thermostat-review messung.json --ambient 5 --codes P0128
OBDetektiv.Cli thermostat-review messung.json --no-codes
OBDetektiv.Cli elm-live-lab run thermostat-open
```

`--codes` übergibt gelesene Codes, `--no-codes` bedeutet „gelesen, keine Codes“. Ohne beides gilt der Fehlerspeicher als nicht gelesen.

## Vorher und nachher vergleichen

Unter **Live-Daten → Thermostat-Prüfung → Frühere Messung wählen und vergleichen …** die frühere Datei zur aktuellen Messung laden. Der CLI-Befehl lautet `thermostat-compare VORHER.json NACHHER.json`.

Die beiden Einzelbefunde bleiben sichtbar. **Nicht vergleichbar** erscheint bei abweichender Quelle oder Fahrzeugbezeichnung, überlappenden oder vertauschten Zeiträumen, unklarer oder unterschiedlicher Messart, mindestens 10 °C bekannter Außentemperaturdifferenz, unzureichenden Daten oder einem Geber- bzw. Überhitzungsverdacht. Die 10 °C sind eine Vergleichsregel der Anwendung. Eine unbekannte Außentemperatur wird ausdrücklich genannt. Gleiche Fahrzeugtexte bestätigen die Identität nicht. Last, Heizungsbetrieb und Strecke separat prüfen.

