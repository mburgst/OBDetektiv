# Thermostat prüfen

Diese Prüfung klärt, ob der Motor richtig warm wird und warm bleibt. Anlass: Beim Q5 steht die Temperaturanzeige nicht dauerhaft auf 90.

## Muss die Anzeige immer auf 90 stehen?

Im warmen Zustand ja, sie sollte nach einigen Kilometern auf 90 stehen und dort bleiben. Bei vielen Audi-Modellen ist die Anzeige gedämpft: Sie zeigt 90 über einen breiten Temperaturbereich, damit der Zeiger bei normalen Schwankungen ruhig bleibt. Wandert der Zeiger sichtbar unter 90, vor allem bei Fahrt auf Landstraße oder Autobahn und bei Kälte, ist das Kühlmittel deutlich kälter als vorgesehen.

Die häufigste Ursache ist ein Thermostat, das zu früh öffnet oder offen hängen bleibt. Dann fließt das Kühlmittel schon kalt durch den großen Kühler, und der Fahrtwind kühlt den Motor zu stark. Seltener sind ein schadhafter Temperaturgeber oder zu wenig Kühlmittel. Das Motorsteuergerät erkennt einen zu kalten Motor nach mehreren Fahrten selbst und speichert dann **P0128**.

Ein zu kalter Motor ist kein Notfall. Er verbraucht aber mehr, die Heizung wird schlechter, und beim Diesel leidet die Regeneration des Partikelfilters. Die Reparatur sollte zeitnah erfolgen.

## Ablauf mit OBDetektiv

Es gibt zwei Tests. Der **Standtest** läuft 30 Minuten im Leerlauf. Der **Fahrtest** zeichnet 25 Minuten während der Fahrt auf und zeigt am deutlichsten, ob der Motor bei Fahrt abkühlt. Beide beginnen mit kaltem Motor.

1. Auto mindestens 6 Stunden stehen lassen, am besten über Nacht. Der Motor muss ganz kalt sein.
2. Kühlmittelstand bei kaltem Motor prüfen (zwischen MIN und MAX). Ist zu wenig drin, zuerst auffüllen bzw. die Ursache klären.
3. Zündung an, Motor aus. Unter **Übersicht → Fehlerspeicher auslesen** die Codes lesen. Sie fließen automatisch in die Thermostat-Bewertung ein.
4. **Live-Daten → Thermostat-Prüfung → Standtest einstellen** (180 Messungen alle 10 s, 30 min) oder **Fahrtest einstellen** (300 Messungen alle 5 s, 25 min, Aufzeichnung während der Fahrt). Außentemperatur eintragen.
5. Heizung, Gebläse, Sitzheizung und Heckscheibenheizung aus. Motor starten, Bedingungen bestätigen, **Live-Messung starten**.
   - Standtest: Motor 30 Minuten im Leerlauf laufen lassen, Fahrzeug nicht bewegen.
   - Fahrtest: Laptop sicher verstauen (nicht auf dem Beifahrersitz lose liegen lassen), USB-Kabel so führen, dass es Pedale und Wählhebel nicht berührt. Dann losfahren, möglichst Landstraße oder Autobahn mit gleichmäßiger Geschwindigkeit. **Während der Fahrt nichts am Laptop bedienen.** Die Aufzeichnung endet von selbst.
6. Im Stand nach dem Ende **JSON speichern**. Die Bewertung steht unter **Thermostat-Prüfung**.

Optional, während der Messung (Hände weg von Lüfter und Riemen): Den dicken Schlauch zum Kühler vorsichtig anfassen. Er muss kalt bleiben, bis die Kühlmitteltemperatur etwa 80–90 °C erreicht, und wird dann recht schnell warm. Wird er schon bei 50–60 °C warm, öffnet das Thermostat zu früh.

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

1. Kühlmittelstand prüfen.
2. Schlauchtest wie oben.
3. Thermostat mit neuer Dichtung tauschen lassen. Das Teil passend zur Fahrgestellnummer bestellen; je nach Motor gibt es verschiedene Ausführungen. Beim Q5 2.0 TDI sitzt das Thermostat in einem eigenen Gehäuse am Motor.
4. Kühlmittel nach Herstellervorgabe einfüllen (die Norm steht auf dem Ausgleichsbehälter bzw. in der Betriebsanleitung) und das System nach Vorgabe entlüften.
5. Thermostat-Test wiederholen und beide JSON-Dateien vergleichen. Die Zeit bis 80 °C sollte deutlich kürzer sein und die Temperatur danach stabil bleiben.

**Verdacht Temperaturgeber**

Stecker am Geber prüfen (Korrosion, Sitz), Geber und Leitung in der Werkstatt prüfen lassen, gegebenenfalls den Geber tauschen. Erst danach das Thermostat beurteilen.

**Überhitzung**

Motor abstellen und abkühlen lassen, Ausgleichsbehälter nicht heiß öffnen. Kühlmittelstand, Undichtigkeiten, Lüfter, Thermostat und Wasserpumpe in der Werkstatt prüfen lassen. Nicht weiterfahren, bevor die Ursache klar ist.

OBDetektiv löscht keine Fehlercodes. P0128 erlischt nach der Reparatur nach einigen fehlerfreien Fahrten von selbst oder wird in der Werkstatt gelöscht.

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

Nach einem Thermostattausch denselben Test wiederholen (Standtest oder Fahrtest, möglichst ähnliche Außentemperatur) und unter **Live-Daten → Thermostat-Prüfung → Frühere Messung wählen und vergleichen …** die gespeicherte Messung von vorher wählen. OBDetektiv stellt Warmlaufzeiten (40/60/75/80 °C), die Temperatur am Ende und das Ergebnis beider Tests nebeneinander und sagt, ob es besser, gleich oder schlechter ist. Unterschiedliche Bedingungen (Außentemperatur, Stand gegen Fahrt, Reihenfolge) werden genannt. Bleibt das Bild nach dem Tausch gleich, kommen ein Thermostat mit falscher Öffnungstemperatur, Luft im Kühlsystem oder der Temperaturgeber in Frage. CLI: `thermostat-compare VORHER.json NACHHER.json`.

