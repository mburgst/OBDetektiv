# GD101 · Steuergeräteidentifikation und Tempomatsignale

## Offline ausprobieren

**Im Signalmonitor anzeigen** öffnet die drei Phasen einer ausgewerteten Aufnahme als Grafik. Der [Vergleich von Zündzyklen](GRA-ZYKLEN.md) zeigt zwei Aufnahmen nebeneinander und erklärt, welche Spuren vergleichbar sind.

Öffne **UDS / OEM** oder suche mit **Strg+K** nach **Bremspedal**. Wähle **SET nur an der Lenksäule** und klicke **Ablauf simulieren**. In der Zeile **16 SET** wechselt das Beispiel von aus über aktiv zurück auf aus. **01 SET** bleibt aus. Damit wären Signalzuordnung, Weiterleitung und Freigabe zu prüfen. Aus diesem Verlauf allein ergibt sich kein Bauteildefekt.

Im Beispiel **Bremskanäle weichen ab** ändert sich nur das Bremslichtsignal. Der zweite Kanal ist im Beispiel aktiv-low kodiert. OBDetektiv rechnet beide auf aktiv = betätigt um. Zwei übereinstimmende, dauerhaft aktive Kanäle können trotzdem auffällig sein. Deshalb den Verlauf jeder Zeile zusätzlich zum Paarvergleich lesen.

Zwei weitere Fälle helfen beim Einordnen widersprüchlicher Beobachtungen.

- **SET nur im Motorsteuergerät** zeigt eine Reaktion in 01 und einen unveränderten Wert in 16. Zuerst die Signalzuordnung und Bedienphasen beider Aufnahmen vergleichen. Die Ursache des Unterschieds bleibt offen.
- **Bremskanäle weichen ab, letzte Phase fehlt** zeigt beim Drücken zwei verschiedene Zustände. Für das Loslassen fehlen beide Werte. Der Gesamtvergleich bleibt unvollständig. Im JSON enthält `brakeDifferences` nur die Phasen mit zwei bekannten, unterschiedlichen Werten aus derselben Antwort. Eine leere Liste allein belegt keine Übereinstimmung.

**Alle eingebauten Fälle sind Simulationen.** Die Daten sind frei erfunden. Die Seite öffnet weder Adapter noch Fahrzeugkanal. Es gibt keine integrierte Audi-Belegung. Für die ELM-Kennung und Versorgung siehe [ELM327](ELM327.md).

## Vorhandene Antworten auswerten

1. **Gespeicherte Antworten oder Aufnahme auswerten** öffnen. Für die Motorvorschau die bestätigte Antwort-ID aus derselben Aufzeichnung und die vollständigen UDS-Antworten für Teilenummer und Softwareversion eintragen. Im bisherigen experimentellen OBDetektiv-Ergebnis steht die Nutzlast in `reply.hex`. CAN-Header, ISO-TP-Längen und Padding gehören nicht dazu. Die ID muss aus der Erfassung stammen. Keine Ergänzung aus einer anderen Sitzung.
2. **Motorantworten prüfen** zeigt eine ungeprüfte ASCII-Vorschau. Die optionale Software-Nummer F188 ersetzt die Softwareversion F189 nicht. Binärdaten, ausstehende oder falsche Antworten bleiben im Detail sichtbar. Ohne lesbare F187 und F189 entsteht kein Profilkandidat. Der optionale Definitionskatalog gilt für beide Auswertungen. Die CLI versteht `motor-preview ID PART SOFTWARE VERSION [DEFINITIONS.json]` mit vollständigen Antwortbytes pro Feld und `-` für fehlende Antworten. Siehe [Standtest](GD101-STANDTEST.md).
3. Für eine gemeinsame Auswertung **Aufnahme auswerten** mit lokaler JSON-Aufnahme und optionalem Definitionskatalog wählen. Ohne exakte Übereinstimmung von Modul, Teilenummer, Version und Protokoll bleiben die Signalwerte offen. Selbst ein formaler Treffer belegt keine tatsächlich vorhandene OEM-Funktion. Unter **Antwortbytes, Qualität und Zuordnung** stehen die Einzelbefunde.
4. Eine Aufnahme je Fahrzeug und Zündzyklus führen. Bei sporadischen Problemen die Ergebnisse verschiedener Zyklen getrennt aufbewahren. Keinen unbekannten Messzeitpunkt nachtragen. Alle Dateien privat halten.

## Reproduzierbares CLI-Beispiel

PowerShell 7 im entpackten Windows-Paket, ohne Treiber, Port oder Fahrzeug. Die Befehle legen zwei synthetische Beispiele in einem neuen privaten Ordner an.

```powershell
$cli = '.\artifacts\probe-x64\OBDetektiv.Cli.exe'
$dir = Join-Path $env:LOCALAPPDATA ("OBDetektiv\gra-demo-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
& $cli gra-lab list
& $cli gra-lab suite
& $cli gra-lab run column
& $cli gra-lab run brake-gap
& $cli gra-lab capture transfer > "$dir\capture.json"
& $cli gra-lab definitions > "$dir\definitions.json"
& $cli gra-review "$dir\capture.json" "$dir\definitions.json"
```

## Dateivertrag für die Automatik-Prüfung

- `autodiag.gra-capture.v1` beschreibt genau eine zusammengehörige Aufnahme. Alle Felder des CLI-Beispiels sind Pflicht. `source` erlaubt `simulation` für synthetische Profile oder `offline-unverified` für gespeicherte UDS-Nutzdaten. `capturedUtc` ist UTC mit Z oder ausdrücklich null. Maximal 512.000 Bytes UTF-8. Keine automatische Übernahme in eine Diagnoseakte.
- `modules` enthält Motor 01 und/oder Lenksäule 16 mit je einer eigenen 11-Bit-Antwort-ID in drei großen Hexzeichen. Jede Antwort wiederholt diese ID. Die logischen Rollen sind Angaben des Erfassers. Die Anwendung kann Herkunft, Route und gemeinsame Sitzung nicht unabhängig beweisen. `part`, `software` und `version` dürfen einzeln null sein.
- `sequences` darf für reine Identifikation leer sein. Maximal 16 Folgen, je Modul und Bedienung höchstens eine. `bindings` benennt den Schritt, die Definitions-ID und die ausdrücklich angegebene Polarität `activeHigh`. Hebelrollen sind on, off, set, resume, cancel, plus und minus. Nur tatsächlich getrennt belegte Signale getrennt angeben. EIN und AUS dürfen dasselbe Hauptschalterbit mit gleicher Polarität nutzen. Kein Kupplungskanal im Automatik-Ablauf.
- `brake-light` und `brake-pedal` gehören zu 01. Für einen direkten Vergleich beide Definitionen als verschiedene Bits an dieselbe Folge binden. Bei separaten Antworten getrennte Folgen verwenden. Dann gibt es nur Einzelbefunde. Zwischen 01 und 16 werden Bedienphasen verglichen, keine zeitgleichen Flanken behauptet.
- `phases` enthält genau vorher, während, danach in dieser Reihenfolge, jeweils mit streng steigenden relativen Millisekunden innerhalb der Folge (0 bis 1.800.000). `outcome` ist `reply` mit einer Antwort oder `missing`, `timeout`, `unsupported` mit null. Eine fehlende Phase bleibt unbekannt. Der Decoder prüft Präfix, Länge und Bitdefinition aus `autodiag.definitions.v1`. Ein negatives Ergebnis oder ein Fehler wird niemals zu „aus“.
- `autodiag.gra-review.v1` dokumentiert Quelle, Kandidaten, Definitionen, Rohantworten, Qualität und normalisierte Phasen. Im nächsten Prüfschritt haben fehlende Motoridentität und widersprüchliche Bremssignale Vorrang. Ein normaler Verlauf belegt keine Tempomatfreigabe.

## Grenze zum Fahrzeug

Für den Q5 fehlen die bestätigte Diagnoseverbindung zum Motorsteuergerät, der konkrete Softwarestand und unabhängig belegte GRA- und Bremsdefinitionen. Eine Standard-OBD-Antwort genügt dafür nicht. Vor realen Abfragen die Versorgung klären und den [Hardwareablauf](FIRST-HARDWARE-TEST.md) beachten. Nur einzeln freigegebene stationäre Schritte bei stabiler Versorgung und Kommunikation. Keine Blindversuche mit Beispielbytes.
