# Offene Punkte mit Voraussetzung

Diese Punkte sind gewollt, aber bewusst noch nicht gebaut, weil eine Voraussetzung fehlt. OBDetektiv rät keine Formeln, Adressen oder Bedeutungen.

## Bordprüfungen (Mode 06) in echten Einheiten

- **Stand:** Wert, Grenzen und Ergebnis werden als Rohzahlen gezeigt. Bewertet wird nur, ob der Wert innerhalb der vom Steuergerät gemeldeten Grenzen liegt. Das ist korrekt, auch ohne Einheit.
- **Was fehlt:** Die Tabelle der Einheiten und Skalierungen (Unit and Scaling ID, kurz UASID) aus SAE J1979 bzw. ISO 15031-5. Beide Normen sind kostenpflichtig; eine frei zugängliche, geprüfte Abschrift liegt nicht vor.
- **Weg:** Norm beschaffen oder eine Tabelle aus einer belastbaren, lizenzrechtlich nutzbaren Quelle übernehmen und mit echten Lesungen vom Q5 gegenprüfen. Dann je UASID Faktor, Offset und Einheit in einer eigenen Tabelle hinterlegen und die Anzeige umstellen. Die Bewertung „innerhalb/außerhalb“ ändert sich dadurch nicht.

## Weitere Steuergeräte (Tempomat, ABS, Komfort)

- **Stand:** Der GD101 spricht über ELM327 nur das Motorsteuergerät per Standard-OBD (7E0/7E8). Für andere Steuergeräte gibt es Vorarbeiten im Expertenbereich (UDS-Auswertung, TP2.0-Simulation, Gateway-Labor), aber keine Live-Abfrage.
- **Was fehlt:** Der Nachweis am Q5, dass der Weg über den GD101 funktioniert: welche Protokolle (TP2.0 auf CAN, UDS) und welche Adressen das Fahrzeug tatsächlich beantwortet. Ohne diesen Nachweis wäre jede Anfrage blindes Probieren, das die Projektregeln ausschließen.
- **Weg:** Erster Test am Q5 nach [Q5-ERSTTEST](Q5-ERSTTEST.md). Danach eine einzelne, ausdrücklich freigegebene Identifikationsabfrage je Steuergerät, nur lesend.

## Partikelfilter-Werte (PID 7A–7C) und andere zusammengesetzte Werte

- **Stand:** Diese Werte werden gelesen und roh angezeigt (Rohbytes im Fahrzeugdaten-Bereich).
- **Was fehlt:** Eine geprüfte Beschreibung des Byte-Aufbaus (welches Byte welcher Teilwert, welche Skalierung). Die Bedeutung ist in SAE J1979 festgelegt; auch hier liegt keine geprüfte Quelle vor.
- **Weg:** Spezifikation beschaffen, Decoder schreiben und mit echten Rohwerten vom Q5 vergleichen, zum Beispiel Differenzdruck mit und ohne Last.

## Zähler der Selbsttests (In-Use Performance, Mode 09 PID 08/0B)

- **Stand:** Nicht gelesen.
- **Was fehlt:** Eine geprüfte Beschreibung, welche Zählerpaare (Zähler und Nenner je Überwachung) in welcher Reihenfolge stehen. OBD Auto Doctor zeigt sie an; als Idee sinnvoll, weil sie zeigen, wie oft eine Überwachung wirklich gelaufen ist.
- **Weg:** Spezifikation beschaffen, Decoder schreiben, mit echten Rohwerten vom Q5 vergleichen.
