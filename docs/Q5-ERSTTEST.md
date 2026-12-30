# Erster Test am Q5 · Schritt für Schritt

Diese Anleitung führt durch den ersten echten Einsatz von OBDetektiv mit dem GD101 am Audi Q5. Alle Schritte lesen nur. Gemessen wird im Stand; nur der Thermostat-Fahrtest zeichnet während der Fahrt weiter auf, ohne dass unterwegs etwas bedient wird. Es wird nichts gelöscht, codiert oder angesteuert.

## Vorher (am Schreibtisch)

1. Im Projektordner `.\validate-offline.ps1` ausführen. Am Ende dürfen nur Zeilen mit „OK“ stehen.
2. OBDetektiv starten: `src\OBDetektiv.Desktop\bin\Release\net10.0\OBDetektiv.Desktop.exe`.
3. Unter **Live-Daten** auf **Ohne Auto ausprobieren** klicken. Diagramme und **Automatische Auswertung** müssen erscheinen. Unter **Thermostat-Prüfung** die beiden Beispiele anklicken.
4. Unter **Fahrzeughistorie** → **Profile / Historie laden** ein Profil für den Q5 anlegen (Motor z. B. „2.0 TDI“) und auswählen. Dann werden Lesungen dem Q5 zugeordnet und Diesel-Grenzwerte verwendet.
5. Laptop-Akku laden. Für die Messung mit Motor aus ein Batterieladegerät bereithalten. Beim letzten Mal lagen nur 11,79 V an. OBDetektiv stoppt unter 11,8 V.

## Am Auto

Für den Thermostat-Test das Auto über Nacht stehen lassen und mit Schritt 1 und 2 beginnen, bevor der Motor zum ersten Mal läuft. Schritt 3 lässt sich danach mit warmem Motor machen.

Fahrzeug steht gesichert auf ebenem Grund, Handbremse an, Wählhebel in P bzw. Leerlauf. Andere Diagnoseprogramme (CarPort, J1979-Tester) sind geschlossen.

| Schritt | Wo in OBDetektiv | Fahrzeugzustand | Was du festhältst |
| --- | --- | --- | --- |
| 1 Adapter | Übersicht → **Adapter prüfen** → **Anschlüsse suchen**, GD101 wählen, Häkchen, **Kennung und Spannung lesen** | Zündung an, Motor aus | Kennung und Spannung. Bei weniger als 11,8 V zuerst laden. |
| 2 Fehlercodes | Übersicht → **Fehlerspeicher auslesen** | Zündung an, Motor aus | Bestätigte, anstehende und permanente Codes. **ELM-Prüfprotokoll privat speichern …** |
| 2b Fahrzeugdaten | **Fehlerspeicher → Fahrzeugdaten lesen** (GD101 wählen, Häkchen) | Zündung an, Motor aus | Motorkontrollleuchte, Bereitschaft, Strecke seit dem Löschen, Freeze Frame, Bordprüfungen. Diagnosebericht enthält sie automatisch. Die Lesung landet zusätzlich im lokalen Verlauf; ab dem zweiten Termin zeigt **Verlauf auswerten** Trends. |
| 2c Batterie | **Live-Daten → Batterie- und Starttest** | Zündung an, Motor aus, dann nach dem Klick starten | Ruhe-, Start- und Ladespannung. Wird lokal im Batterie-Verlauf gespeichert; den Test alle paar Wochen wiederholen. |
| 3 Spannung mit Motor | **Live-Daten** → 30 Messungen, 2 s | Motor im Leerlauf, warm oder kalt | Auswertung „Bordnetz / Batterie“ (Ladespannung) und, mit warmem Motor, „Gemisch“ |
| 4 Thermostat | **Live-Daten** → **Thermostat-Test einstellen** (180 × 10 s, 30 min), Außentemperatur eintragen | Mindestens 6 h Standzeit, Kaltstart, Leerlauf, Heizung und Gebläse aus | Ergebnis „Thermostat-Prüfung“ mit Warmlaufzeiten. „Erweiterte Werte mitlesen“ angehakt lassen, dann wird auch die Öltemperatur verglichen. Danach an einem anderen Tag den Fahrtest (25 min). Ablauf und Abhilfe: [Thermostat prüfen](THERMOSTAT.md) |
| 4b Volllastfahrt (optional, an einem anderen Tag) | **Live-Daten** → 60 Messungen, 2 s, „Während der Fahrt weiter aufzeichnen“ | Start im Stand, Motor warm. Unterwegs einmal zügig im 3. oder 4. Gang beschleunigen, wo das sicher und erlaubt ist; nichts bedienen | Auswertung „Ladedruck unter Last“ und „Luftmasse (Plausibilität)“. Im Fahrzeugprofil den Motor mit Hubraum eintragen (z. B. „2.0 TDI“), sonst bleibt die Luftmasse unbewertet. |
| 5 Tempomat | **Tempomat → Start dokumentieren**, später **Standprotokolle vergleichen …** | Standbedingungen im [Standprotokoll](Q5-STANDPROTOKOLL.md) beachten | Hebelstellung und Funktion getrennt festhalten. Starts mit und ohne Ausfall gegenüberstellen. |

Nach jeder Live-Messung unter **Live-Daten** die Aufzeichnung mit **JSON speichern** sichern. Mit **CSV exportieren** kannst du sie zusätzlich weitergeben.

Die **Übersicht** zeigt danach oben das **Gesamtbild**: alles Auffällige dieses Termins, das Dringendste zuerst, und was noch nicht geprüft ist.

Unter **Berichte → Diagnosebericht für diesen Termin** die enthaltenen Befunde vor dem Speichern kontrollieren. Die Desktop-App kann bei einer neuen Adapterauswahl den bisherigen Fehlerspeicherbefund aus der aktuellen Ansicht entfernen. Deshalb den Befund nach Schritt 2 separat privat sichern. Auch die Live-Ansicht enthält jeweils nur die letzte geladene Messung. Fehlende Abschnitte im Bericht erlauben keine Aussage über Fehlerfreiheit.

## Wenn etwas nicht klappt

- **„Kein passender GD101 gefunden“** · USB neu stecken, im Geräte-Manager unter „Anschlüsse (COM & LPT)“ nachsehen.
- **„Zeitlimit ohne Antwort“** bei 0100 · Zündung wirklich an? Stecker fest? Nicht wiederholen, bevor die Ursache klar ist.
- **„Spannung außerhalb des Prüfbereichs“** · Batterie laden oder Ladegerät anschließen, dann neu beginnen.
- **„Anschlussfreigabe ungeklärt“** · GD101 abziehen, 10 s warten, wieder einstecken. OBDetektiv neu starten.
- Bei jedem Stopp das Ergebnis speichern bzw. ein Bildschirmfoto machen und mir schicken. Bitte keine Fahrgestellnummer veröffentlichen.

## Was die Ergebnisse bedeuten

Ein Fehlercode oder ein auffälliger Messwert sagt, wo als Nächstes geprüft werden sollte, nicht welches Teil defekt ist. Eine leere Fehlerliste bedeutet nur, dass das Motorsteuergerät keine abgasrelevanten Standardcodes meldet. Tempomat, Lenksäule und Bremse haben eigene Steuergeräte. Deren direkte Abfrage folgt erst, wenn der Diagnoseweg am Q5 belegt ist.
