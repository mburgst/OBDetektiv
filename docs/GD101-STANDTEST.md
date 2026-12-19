# OBDetektiv · Standtest am Q5

**Einstieg** · Oben **OBD-Adapter verbinden** oder auf der Übersicht **Zur Adapterprüfung** wählen. Die Schaltflächen öffnen die Vorbereitung. Für den ersten [USB-Adaptertest](ELM327.md) unter **ELM327 · GD101 über USB** auf **Anschlüsse suchen** klicken. Für den getrennten J2534-Weg rechts oben **J2534 · Windows-Treiber** auswählen. Vor einem Wechsel die bisherige Reihe sichern. Kein Weg startet beim Öffnen eine Geräteabfrage.

Über **Q5-Standprotokoll** öffnet sich die [digitale Erfassung](Q5-STANDPROTOKOLL.md) unter Berichte. Auch ein Abbruch vor dem ersten Messwert lässt sich dort dokumentieren. Ausstehende Bestätigungen werden beim Seitenwechsel zurückgesetzt.

Das [Standprotokoll zum Ausdrucken](Q5-STANDPROTOKOLL.html) enthält Platz für einen Zündzyklus, die beobachtete Tempomatfunktion und den letzten tatsächlich ausgeführten Schritt. Unbekannte Werte offen lassen. Die Stellung EIN am Hebel belegt keine funktionierende Regelung.

## Ohne Fahrzeug üben

**1. Programmstart prüfen.** Unter **Hardware** den vorgesehenen Verbindungsweg wählen und **Worker vorab offline prüfen** aufklappen. Den angezeigten Programmpfad prüfen. Nur die eigene vertrauenswürdige OBDetektiv-Kopie verwenden. **Worker-Status prüfen** startet einmal das lokale Hilfsprogramm mit `status`. Die Prüfung sucht keine Anschlüsse, lädt keine Hersteller-DLL und sendet nichts zum Fahrzeug. Sie setzt ausstehende Bestätigungen zurück.

Für den GD101 ist vor der Treiberauswahl x86 die Voreinstellung für J2534. Bei einer Auswahl gilt die Architektur des ausgewählten Treibers. ELM327 verwendet wie die Anschlussauswahl den ersten vorhandenen Worker in der Reihenfolge x64, x86, arm64. Den Verbindungsweg **vor** einer Messreihe wählen. Ein Wechsel setzt die Reihe zurück.

| Ergebnis | Bedeutung |
|---|---|
| Worker-Status passt | Version, Architektur, Datenlayout, Modus und benötigte Funktionen passen laut Statusantwort. Kein Nachweis der Treiberkompatibilität oder einer Verbindung. |
| Zeitlimit bei der Statusabfrage | Die lokale Statusprüfung ist am Zehn-Sekunden-Limit gescheitert. Keine Adapterprobe. Systemlast und vollständige Paketextraktion prüfen. |
| Worker fehlt, Startfehler oder falsche Antwort | Ordner und Paketversion prüfen. Keine Dateien aus verschiedenen Programmständen mischen. |

Die angezeigte Zeit umfasst Prozessstart, Antwort und Auswertung. Für die spätere Hardwareoperation prüft OBDetektiv den Status erneut. Das Ergebnis der Vorprüfung kann keine Freigabe erteilen. Bei einem Fehler **vor** dem angeforderten Schritt keinen PassThruOpen-Timeout ins Standprotokoll eintragen.

Den Programmstart möglichst vor dem Fahrzeugtermin ohne parallel laufenden Build prüfen. Das Zeitlimit löst den Abbruch aus. Das Beenden des Hilfsprozesses und die Auswertung können zusätzliche Zeit kosten. Auch ein schneller Status sagt nichts darüber aus, ob der GD101 erreichbar ist.

**2. Mit Beispieldaten üben.**

Starte **OBDetektiv.Desktop.exe → Hardware → J2534 → Standtest simulieren**. Die Auswahl **Spannungsabfall auf 11,79 V** zeigt den Stopp vor dem ersten Fahrzeugkontakt. **Motoridentität vollständig** endet mit einem frei erfundenen Beispiel. Die Simulation öffnet keinen Anschluss, lädt keine Hersteller-DLL und erteilt keine Freigabe.

| Simulation | Was am Ende offen bleibt |
|---|---|
| Timeout beim Öffnen | Kein Gerätehandle, keine Spannungsmessung und keine ECU-Antwort |
| Spannungsabfall auf 11,79 V | Die Ursache bleibt offen. Keine Weiterleitung zu PID 00 |
| Keine Antwort auf PID 00 | Kein Nachweis einer funktionierenden Motorroute |
| Teilenummer ohne finale Antwort | Keine vollständige Motoridentität |
| Motoridentität vollständig | Das Messwertprofil für die GRA ist weiterhin zu belegen |

Offline aus dem entpackten Paket in PowerShell testen.

```powershell
$cli = '.\artifacts\probe-x64\OBDetektiv.Cli.exe'
& $cli worker-check elm
& '.\artifacts\probe-x86\OBDetektiv.Cli.exe' worker-check j2534
& $cli stand-lab suite
& $cli stand-lab run open-timeout
& $cli stand-lab run voltage-drop
& $cli motor-preview 101 62F18744454D4F 62F1885357 62F1893031
```

Die letzte Zeile wertet erfundene Antwortbytes lokal aus. Die allgemeine Vorschau bezeichnet ihre Eingabe als ungeprüft. Eigene Simulationen bleiben in der Akte getrennt vom Fahrzeug.

## Eine gespeicherte Spannungsreihe auswerten

1. **Berichte → Beispiel mit Spannungsabfall** öffnet vier erfundene Einzelproben. Nach 12,60 V folgen 11,79 V, eine Zeitüberschreitung und 12,24 V. Der Stopp bei Probe 2 bleibt sichtbar. Die Simulation ist keine Aufforderung, nach einem Stopp weiterzumessen.
2. Für eine vorhandene Datei unter **Berichte → Öffnen …** die unter **Hardware → Messreihe privat speichern** gesicherte JSON-Datei auswählen. Alternativ einen lokalen Pfad eingeben und **Auswerten** wählen. Das Ergebnis ist historisch und ungeprüft. Ein Import kann keine Freigabe erteilen und fügt keine Werte zur aktuellen Messreihe hinzu.
3. Die Tabelle zeigt bis zu 16 gespeicherte Proben in Dateireihenfolge. Minimum und Maximum werden nur aus vorhandenen Werten berechnet. Ein gemessener Nullwert zählt als Messwert. Die erste Stoppnummer bezieht sich auf den gespeicherten Ausschnitt. Bei gleichlautenden oder rückläufigen UTC-Zeiten erscheint ein Hinweis. Fehlende Zeitangaben bleiben unbekannt.
4. **Spannungsbefund privat speichern …** erstellt ein druckbares HTML-Blatt. Vorhandene Dateien bleiben erhalten. Die Datei enthält Uhrzeiten und ist unverschlüsselt. Das JSON-Original für die erneute Auswertung aufbewahren. Spannungsreihe und GRA-Zyklus haben keine gemeinsame bestätigte Fahrzeugkennung und werden getrennt ausgewertet.

Die CLI akzeptiert lokale Dateien im Format `autodiag.supply-review.v1` bis 32 KiB. Der Import prüft Quelle, Status, Wertebereich und Extremwerte. Die Freitextzusammenfassung wird neu erstellt. Mit `supply-review sample` lassen sich die vier Beispiele als JSON auf stdout ausgeben.

```powershell
& $cli supply-review .\Spannung.json
& $cli supply-review .\Spannung.json .\Spannung-neu.html
```

## Beim nächsten Termin

**Jeder reale Zugriff braucht eine eigene ausdrückliche Freigabe.** Vorher das Fahrzeug sichern, im Stand bleiben, Motor aus, andere Diagnosesoftware schließen. Keine Diagnosesitzung während der Fahrt. Für Fahrzeugabfragen Zündung ein, stabile Versorgung und geprüfte Treiberschnittstelle voraussetzen. Bei unklarer Versorgung oder Kommunikationsfehlern stoppen. Der Wechsel des Verbindungswegs ist ein neuer Vorgang.

1. **Versorgung klären.** Der letzte externe Einzelwert betrug 11,79 V. Das liegt unter der OBDetektiv-Untergrenze von 11,8 V. Vor dem Fahrzeugtest den aktuellen Zustand klären. Ein Adapterwert allein erlaubt keine Beurteilung des Batteriezustands.
2. **Bei eigener Freigabe die serielle Adapterprobe durchführen.** [ELM327 über USB](ELM327.md) prüft den ausgewählten Anschluss, die Adapterkennung und bei gültiger Kennung die Spannung. Keine ECU-Abfrage. Das Programm ermittelt den Anschluss neu. Keine feste Annahme über COM4.
3. **Ergebnis sichern.** Die Spannungsreihe zeigt bis zu vier Werte in Reihenfolge, dazu Minimum und Maximum aus höchstens 16 Einzelproben. Fragezeichen oder „Spannung unbekannt“ bedeuten eine Lücke. Zeitangaben sind UTC. Es gibt keine automatische Wiederholung und keine Überwachung zwischen Messungen. **Messreihe privat speichern** sichert die vorhandenen Punkte als neue unverschlüsselte JSON-Datei. Ein Wechsel des Verbindungswegs setzt die Reihe zurück. Bei Fahrzeug- oder Zündwechsel nach dem Speichern die Messreihe und Vorbereitung zurücksetzen. Der Adapter identifiziert das Fahrzeug dabei nicht.
4. **J2534 separat vorbereiten.** Im J2534-Modus die installierten Treiber suchen und den registrierten GODIAG-Eintrag der API 04.04 für x86 auswählen. Die statische Prüfung liest die Treiberdatei. Nach gesonderter Freigabe der Adapterprobe können Version und Versorgung gelesen werden. Bei einem Fehler in PassThruOpen stoppen. Es gibt dann keine Steuergerätedaten. Die beiden früheren Treiber-Timeouts traten bereits nach rund 16 Sekunden auf.
5. **Erst nach positiver Prüfung und eigener Freigabe** ist der einzelne PID-00-Test der nächste Fahrzeugschritt. Die Oberfläche benennt genau die nächste Abfrage. Eine positive Antwort bestätigt ausschließlich die Standard-OBD-Route. Die nachfolgenden Schritte bleiben getrennt. Siehe [Hardwareverfahren](FIRST-HARDWARE-TEST.md).
6. **Steuergeräteidentifikation getrennt behandeln.** Unter **UDS / OEM → Gespeicherte Antworten oder Aufnahme auswerten** können bereits vorliegende Motorantworten derselben Sitzung geprüft werden. Benötigt werden die Antwort-ID, Teilenummer F187 und Softwarestand F189. Die optionale Software-Nummer F188 bleibt separat. Ein vorhandener Definitionskatalog wird formal abgeglichen. Die Seite sendet keine Anfragen. [Anleitung zur GRA-Auswertung](GRA-CAPTURE.md)

### Direkt nach der ELM-Probe

Vor dem Wechsel zu J2534 **ELM-Einzelbefund privat speichern …**. Bei einer Störung lassen sich damit Startdaten, Kennung, Spannung und Schließen [später getrennt prüfen](ELM327.md). Enthält die Messreihe weitere Versuche, diese zusätzlich als Reihe sichern. Das Standprotokoll nimmt wahlweise die Reihe oder den Einzelbefund an.

### Stopp in der aktuellen Messreihe

Bei fehlender oder auffälliger Spannung, abweichender API oder nicht bestätigtem Schließen eines geöffneten ELM-Anschlusses zeigt der Desktop den ersten Stopp der Reihe. Auch ein späterer Einzelwert im Prüfbereich hebt ihn nicht auf. Die laufende Reihe sperrt weitere Adapterproben und Fahrzeugabfragen. Messreihe sichern, Ursache klären und erst dann **Messreihe und Vorbereitung zurücksetzen**. Ein Zurücksetzen bestätigt weder stabile Versorgung noch die Freigabe des Adapters. Eine gesperrte Hardwareverbindung bleibt gesperrt.

## Bei einer J2534-Störung den Ablauf nachvollziehen

Nach der statischen Treiberprüfung ist **Nächste J2534-Probe lokal protokollieren** optional verfügbar. Die Auswahl erteilt keine Freigabe und startet keine Probe. Sie gilt für einen Versuch. Eine bereits über die Umgebungsvariable aktivierte Protokollierung gilt unabhängig davon weiter.

Nach dem Ende des Workers über **Letztes J2534-Probenjournal offline auswerten** die gespeicherten Phasen lesen. Die Journaldatei liegt unverschlüsselt unter `%LOCALAPPDATA%\OBDetektiv\logs\workers`. Sie enthält Zeit, Phase, Status und Schema. Der ursprüngliche Fehlertext und eine etwaige Adapterantwort sind separat zu sichern. Ein Journal kann fehlen oder unvollständig sein. Keine Wiederholung zur Ergänzung fehlender Daten.

| Beobachtung | Was im Standprotokoll festzuhalten ist |
|---|---|
| Open mit Fehler | Den genauen Status aus der ursprünglichen Meldung übernehmen. Nur bei belegtem Timeout von PassThruOpen **Timeout beim Öffnen** wählen. |
| Worker-Zeitlimit, Open ohne Abschluss | **Kommunikationsabbruch** mit Notiz „Open ohne protokollierten Abschluss“. Kein belegter Treiberstatus. |
| Voltage mit Rückkehr | Wert und Status der passenden Adapterantwort prüfen. Die Rückkehr allein belegt keinen Messwert. |
| Close mit Fehler oder ohne Abschluss | **Freigabe ungeklärt**. Die beiden Fälle in der Notiz unterscheiden. Keine weitere Operation. |

Die Millisekundenangaben beschreiben Abstände zwischen protokollierten UTC-Zeitpunkten einschließlich Protokollaufwand. Für einen fehlenden Abschluss bleibt die Dauer unbekannt. Die Auswertung weist bei widersprüchlicher Reihenfolge keine Zeitspannen aus. Das Prozessende beweist keine Adapterfreigabe.

Eine vorhandene Spannungsreihe vor dem Umschalten des Verbindungswegs unter **Q5-Standprotokoll → Protokoll erfassen → Aktuelle Messreihe übernehmen** dem ausgewählten Profil manuell zuordnen. Auch die vorherige Messung desselben Adapters kann zu einem anderen Zündzyklus gehören. Die [Anleitung](Q5-STANDPROTOKOLL.md) beschreibt die Prüfung und Sicherung.

## Grenzen der Vorbereitung

Separat lässt sich über [Fehlerspeicher auslesen](ELM327.md) eine begrenzte Mode-03-Abfrage via ELM327 vorbereiten. Sie erfordert eine eigene Bestätigung und endet bei fehlender oder abweichender Antwort. Die reine Adapterprobe endet weiterhin nach der Spannungsprüfung. Der Standtest enthält keine Live-Erfassung von Hebel und Bremse. Für den konkreten Q5 fehlen die bestätigte OEM-Route und die unabhängig belegten Signaldefinitionen zum tatsächlichen Softwarestand. Den beobachteten sporadischen Ausfall später mit getrennten Aufzeichnungen für unterschiedliche Zündzyklen vergleichen. Im Stand kann die Prüfung der Eingänge den Fahrbetrieb und eine Prüfung der tatsächlichen GRA-Freigabe nicht ersetzen.
