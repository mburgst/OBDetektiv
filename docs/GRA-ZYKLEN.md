# Tempomat · Signalmonitor und Zündzyklen

Für den Zusammenhang mit der Schalterstellung vor dem Start und der Versorgung lässt sich eine gespeicherte GRA-Zyklusdatei ausdrücklich einem [digitalen Standprotokoll](Q5-STANDPROTOKOLL.md) desselben Profils und Zyklus zuordnen.

## In einer Minute ausprobieren

Öffne **Tempomat → Signalmonitor und Zündzyklen** oder suche mit **Strg+K** nach **Signalmonitor**. Wähle **SET fällt im Motor aus** und klicke **Vergleich simulieren**. Für diese Übung brauchst du weder Adapter noch Fahrzeug.

| Spur im Beispiel | A vor / bei / nach SET | B vor / bei / nach SET |
| --- | --- | --- |
| 01 Motor | aus / an / aus | aus / aus / aus |
| 16 Lenksäule | aus / an / aus | aus / an / aus |

In B reagiert die Lenksäule auf SET, während das Motorsteuergerät im Beispiel durchgehend „aus“ zeigt. Der gelbe Rahmen markiert die mittlere Phase in 01. Zuerst die Signalzuordnung und Bedienfolge prüfen, danach Weiterleitung und Freigabe eingrenzen. Der Vergleich allein weist keinen defekten Hebel nach.

Alle sechs Beispiele sind erfunden. Auch Zeiten, Spannungen und die gemeldete Funktion sind Beispieldaten. Es gibt keine bestätigte Audi-Signalbelegung und keine Live-Abfrage auf dieser Seite.

## Zwei private Aufnahmen vergleichen

1. Für jede Aufnahme die Zuordnung zum selben Fahrzeug in **Fahrzeughistorie** prüfen. Die lokale Profil-ID ist ausschlaggebend. Zwei ähnlich benannte Profile bleiben getrennt.
2. Unter **UDS / OEM** eine vorhandene [GRA-Aufnahme](GRA-CAPTURE.md) mit zugehörigem Definitionskatalog auswerten. **Im Signalmonitor anzeigen** öffnet die Momentaufnahme. Eine reine Motoridentifikation enthält keine Signalphasen.
3. **Als neuen Zündzyklus sichern** öffnen. Einen eindeutigen Namen vergeben, etwa „Morgen 1“. Die bei diesem Zyklus beobachtete GRA-Funktion und eine zur Aufnahme gehörende Spannung nur eintragen, wenn sie bekannt sind. Im Zweifel **GRA unbekannt** wählen und die Spannung leer lassen. Ein Schalter in Stellung EIN allein belegt keine funktionierende Geschwindigkeitsregelung.
4. Nur bei zutreffendem Profil und Kontext bestätigen. Diese Version unterstützt den Automatik-Standtest mit Zündung an und Motor aus. **Privat speichern …** schreibt die ausgewertete Aufnahme und die verwendeten Definitionen in eine neue JSON-Datei. Rohantworten und Kennungen sind unverschlüsselt. Außerhalb des Projekts aufbewahren. Für einen zweiten, tatsächlich getrennten Zündzyklus mit eigenen Daten wiederholen.
5. Unter **Signalvergleich → Eigene Zündzyklen öffnen** A und B auswählen und **Dateien auswerten**. Die Auswahl bestimmt die Reihenfolge. Ohne B zeigt der Monitor nur A. Eine Zeile auswählen, um Zeitabstände in Millisekunden je Aufnahme, Polarität und Qualität zu sehen. Bei Bedarf **Nur Auffälligkeiten, Lücken und Sperren** aktivieren.

OBDetektiv erkennt den Zündwechsel nicht selbst. Die App prüft die Angaben formal. Verschiedene Namen allein belegen keine getrennten Sitzungen. Identische Aufnahmen, gleiche Zyklusnamen oder derselbe bekannte Erfassungszeitpunkt werden abgelehnt. Fehlende UTC-Zeiten bleiben unbekannt. Die drei Felder sind einzelne Stichproben vor, bei und nach der jeweiligen Bedienung. Sie belegen weder den genauen Schaltzeitpunkt noch zeitgleiche Erfassung beider Steuergeräte.

## Ergebnis einordnen

- **Gleich** bedeutet übereinstimmende Zustände. Auch zwei gleichermaßen auffällige Verläufe sind möglich. Stimmen alle erfassten Eingänge trotz unterschiedlicher Funktion überein, bleibt die Frage nach der Freigabe und möglichen Sperrgründen offen.
- **Verschieden** zählt nur vollständige Spuren. Ein gelber Rand kennzeichnet ein Paar verschiedener, bekannter Werte.
- **Lücke** oder **Teildifferenz** zählt als unvollständig. Ein Fragezeichen steht für einen unbekannten Zustand, ein Strich für eine fehlende Spur. Bei einer Teildifferenz bleiben bekannte Unterschiede sichtbar. In **Bremsabweichung mit Messlücke** weichen die Bremskanäle beim Drücken voneinander ab. Der Zustand nach dem Loslassen bleibt offen.
- **Gesperrt** bedeutet, dass die Zuordnung für diese Spur keinen Vergleich erlaubt. Die Detailzeile nennt den Grund. Bei einem anderen Softwarestand von 01 kann 16 weiterhin vergleichbar sein. Unterschiedliche Fahrzeugprofile oder Quellen schließen den gesamten Vergleich aus.
- Die Versorgungsspannung ist eine manuelle Zusatzangabe. Zwei Einzelwerte belegen weder einen Spannungsverlauf noch eine Ursache für den Ausfall. Es erfolgt keine Übernahme aus der Hardwareansicht.

## Passt die Auffälligkeit zum gemeldeten Ausfall?

Wenn für einen Zyklus eine funktionierende GRA und für den anderen ein Ausfall gemeldet wurde, vergleicht OBDetektiv den Verlauf jeder vollständigen, vergleichbaren Spur mit der erwarteten Bedienfolge. Die Dateireihenfolge ist frei wählbar.

| Beispiel für 01 SET | Einordnung |
| --- | --- |
| Nur beim gemeldeten Ausfall auffällig | Bedienphasen und passende Spur in 16 prüfen. Bei erwarteter Reaktion in 16 und abweichender Reaktion in 01 bleiben Zuordnung, Weiterleitung und Freigabe offen. |
| Nur bei gemeldeter Funktion auffällig | Gegenbefund zur Vermutung, dass gerade diese Auffälligkeit den Ausfall erklärt. Zuerst Bedienfolge und Polarität kontrollieren. |
| In beiden Zyklen auffällig | Die Auffälligkeit allein trennt die beiden Situationen nicht. Unterschiede einzelner Phasen bleiben sichtbar. |

Im JSON stehen diese Fälle unter `plan.contrasts` als `failed-only`, `working-only` und `both`. `failedSlot` bezeichnet den gemeldeten Ausfall. Fehlende, gesperrte und unvollständige Spuren erhalten keine Zuordnung zum Symptom. Das gilt auch bei gleichem oder unbekanntem Funktionsbericht. Eine leere Liste belegt keine fehlerfreie GRA. Die zwei Bremskanäle werden einzeln berücksichtigt. Für ihren direkten Vergleich im selben Zyklus sind weiterhin dieselben Antworten erforderlich.

Bei manuellen Spannungsangaben außerhalb 11,8–15,5 V stehen die betroffenen Zyklen in `plan.supplyStops`. Die Klärung der Versorgung hat Vorrang. Die Signalbefunde bleiben für die Offline-Auswertung erhalten.

## Prüfplan für die Gegenprobe

Der Monitor zählt zwölf geplante Spuren. Bremslicht und Bremspedal gehören zu 01. EIN, SET, RESUME, CANCEL und AUS werden für 01 und 16 getrennt geprüft. Das ist der Umfang des Prüfplans. Ob das Fahrzeug jede dieser Spuren bereitstellt, bleibt offen. Zusätzliche PLUS- und MINUS-Spuren erscheinen im Vergleich außerhalb dieser Zählung.

Auch wenn beispielsweise SET in beiden Aufnahmen fehlt, steht es im Prüfplan. Bei einzelnen Messlücken zeigt der Plan den betroffenen Zyklus, die Bedienphase und die Datenqualität. Zwei einzeln erfasste Bremskanäle können zwischen A und B vergleichbar sein, obwohl für den Vergleich der beiden Kanäle innerhalb einer Aufnahme die gemeinsame Antwort fehlt. Zwölf vergleichbare Spuren allein bestätigen keine GRA-Freigabe.

**Prüfplan mit allen Spuren speichern …** schreibt ein privates, druckbares HTML-Dokument. Der Anzeigefilter ändert den Export nicht. Es enthält Zyklusnamen, Erfassungszeiten, manuelle Angaben, Prüfsummen, Zustände und offene Punkte. Rohantworten und lokale Profil-ID bleiben außerhalb des Blatts. Das Dokument ist unverschlüsselt und ersetzt keine der beiden Originaldateien.

## CLI und Dateiformat

Im entpackten Paket lassen sich alle sechs Simulationen mit PowerShell durchspielen.

```powershell
$cli = '.\artifacts\probe-x64\OBDetektiv.Cli.exe'
& $cli gra-cycle list
& $cli gra-cycle suite
& $cli gra-cycle demo partial
```

Das Ergebnis von `gra-cycle compare` enthält den ergänzenden Abschnitt `plan` mit Anzahl der vergleichbaren und geplanten Spuren, der gemeldeten Funktion und offenen Punkten. `gra-cycle html A.json B.json NEU.html` erstellt dasselbe Prüfblatt wie der Monitor.

- `gra-cycle sample set A` und `gra-cycle sample set B` geben vollständige synthetische Eingabedateien als JSON auf stdout aus. Als UTF-8 speichern.
- `gra-cycle pack CAPTURE.json CATALOG.json PROFILE ID REPORT VOLTS NEW_FILE.json` setzt die oben genannten Standbedingungen voraus. PROFILE ist die 32-stellige lokale Profil-ID in Kleinbuchstaben, bei Simulation ausschließlich `-`. ID ist der eigene Zyklusname, REPORT ist `working`, `failed` oder `unknown`. VOLTS verwendet einen Dezimalpunkt oder `-` für unbekannt. Es wird keine vorhandene Datei überschrieben.
- `gra-cycle compare A.json B.json` liefert `autodiag.gra-comparison.v1`. Das Ergebnis enthält beide Kontexte, SHA-256 der neu serialisierten Zyklusdaten, Kennungen, Bremsbefunde und die Phasen pro Spur. Die Prüfsumme ist keine Signatur. `changedPhases` und `unknownPhases` sind getrennte Listen.
- `autodiag.gra-cycle.v1` enthält `context`, `capture` und `catalog`. Maximal 1.000.000 Bytes pro lokaler JSON-Datei. Der Import wertet die Rohantworten erneut aus. Ein Ergebnisbericht ist keine Zyklusdatei. Die älteren Aufnahme- und Katalogformate bleiben verwendbar.

## Mehrere Zyklen und nächster Prüfschritt

Mit **Mehrere Zyklen zählen** im Signalmonitor oder dem CLI-Befehl `gra-cycle series A.json B.json C.json` lassen sich bis zu 32 getrennte Aufnahmen auswerten. `next-check demo set` zeigt die Gegenprobe für den SET-Ausfall. `next-check demo gap` zeigt den Vorrang einer fehlenden Phase. Details und Grenzen stehen unter [Termine und Nachprüfung](TERMINE-UND-NACHPRUEFUNG.md).
