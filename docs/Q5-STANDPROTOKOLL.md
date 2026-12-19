# Q5 · Digitales Standprotokoll und Gegenprobe

Unter **Berichte → Q5 · Standprotokoll und Gegenprobe** öffnet **Zwei Starts simulieren** zwei erfundene Sitzungen. Beide Male steht der Hebel vor dem Einschalten auf EIN. Nur für B ist ein Ausfall gemeldet. **GRA im Signalmonitor** zeigt, dass sich im Beispiel der mittlere SET-Wert in 01 unterscheidet. Die Lenksäule reagiert in A und B gleich. Alle Beispieldaten sind synthetisch und geben keinen Aufschluss über ein bestimmtes Fahrzeug.

## Für den nächsten Standtest

1. **Fahrzeughistorie → Profile / Historie laden**. Das richtige Profil wählen oder einmalig anlegen. Bei gleich benannten Profilen die angezeigte ID prüfen. Dieselbe lokale Profil-ID für die spätere Gegenprobe verwenden. Ein Profil bestätigt keine physische Fahrzeugidentität.
2. Unter **Berichte → Q5 · Standprotokoll und Gegenprobe → Protokoll erfassen** je Zündzyklus einen anderen Namen eintragen. Das Formular gilt für Automatik, Fahrzeug im Stand, Zündung an und Motor aus. Falls die tatsächliche Zündzeit bekannt ist, in UTC eintragen. **Jetzt (UTC)** übernimmt den Zeitpunkt des Klicks. Nur unmittelbar beim Einschalten verwenden. Andernfalls die Zeit offen lassen.
3. Hebelstellung vor der Zündung und GRA-Funktion getrennt festhalten. Ist nur die Stellung EIN bekannt, **GRA unbekannt** beibehalten. Keine aktive Diagnose während der Fahrt.
4. Bei einem Abbruch den Grund und bei Bedarf eine kurze Notiz festhalten. Beispiel bei einer Zeitüberschreitung beim Öffnen des GD101 die Auswahl **Timeout beim Öffnen** verwenden. Das Protokoll kann ohne Spannung und ohne ECU-Antwort gespeichert werden. Es enthält keine erfundenen Messwerte.
5. Optional **Aktuelle Messreihe übernehmen** wählen, solange die [Spannungsreihe](GD101-STANDTEST.md) aus ELM327 oder J2534 noch vorliegt. Die Kopie enthält alle Punkte der Reihe. Prüfen, ob sie vollständig zum selben Zündzyklus gehört. Alternativ eine gespeicherte Reihe über **Spannung wählen** laden. Ein [GRA-Zyklus](GRA-ZYKLEN.md) lässt sich zusätzlich einbetten, wenn Quelle, Profil-ID, Zyklusname und gemeldete Funktion passen. Eine separate manuelle Spannungsangabe im GRA-Zyklus bleibt in der Originalstruktur.
6. **Zuordnung prüfen**. Den vollständigen Befund und die ausgewählte Profil-ID lesen. Nur bei zutreffender Zuordnung bestätigen und als neue JSON-Datei **außerhalb des Projekts** sichern. Nach der Vorschau geänderte Quelldateien werden erst bei einer erneuten Prüfung berücksichtigt. Der gespeicherte Stand wird als A geöffnet. Die Dateien sind privat und unverschlüsselt.
7. Für eine Gegenprobe im Lesemodus A und B auswählen und **Standprotokolle auswerten**. Das Umschalten zwischen Erfassung und Lesen erfolgt über **Protokoll erfassen**. Mit **Protokoll als HTML sichern …** lässt sich eine einzelne Sitzung oder die Gegenprobe druckbar speichern. Für die detaillierte Phasenansicht bei zwei geeigneten GRA-Zyklen **GRA im Signalmonitor** öffnen.

Das Protokoll ist eine Offline-Funktion. Es führt keine Messung aus und erteilt keine Freigabe. Für jeden realen Schritt gilt das [gesonderte Standtestverfahren](GD101-STANDTEST.md). Bei unklarer Versorgung oder Kommunikationsstörung stoppen. Für Papier gibt es ein [leeres Standprotokoll](Q5-STANDPROTOKOLL.html).

## Was OBDetektiv prüfen kann

- **Spannung wählen** akzeptiert auch einen [ELM-Einzelbefund](ELM327.md) desselben Standtests. OBDetektiv prüft die Antwortbytes und übernimmt genau einen Punkt mit Messzeit, soweit bekannt. Eine fehlende Spannung bleibt eine Lücke. Unbestätigtes Schließen nach erfolgreicher Öffnung hat als Stopp Vorrang. Den vollständigen ELM-Befund für die getrennte Beurteilung aufbewahren.

- Die Momentaufnahme bleibt bei späteren Messungen unverändert. OBDetektiv weist auf Änderungen hin und verwirft die Vorschau. Für eine neue Kopie erst **Momentaufnahme entfernen**. Ein Profilwechsel oder **Eingaben leeren** entfernt die Kopie aus dem Formular. Die ursprüngliche Messreihe unter Hardware bleibt separat. Vor jedem Fahrzeug- oder Zündwechsel sichern und dort zurücksetzen. Vor einem Wechsel des Verbindungswegs ebenfalls sichern.
- **Timeout beim Öffnen** nur mit eindeutiger ursprünglicher Fehlermeldung zu PassThruOpen wählen. Bei einem Zeitlimit des Workers ohne dokumentierten Abschluss **Kommunikationsabbruch** wählen und die offene Phase in der Notiz festhalten. Das [Probenjournal](GD101-STANDTEST.md) bleibt eine separate private Datei.

- Ein Standprotokoll ist eine manuelle Zuordnung. Insbesondere die Spannungsdatei enthält keine Fahrzeugkennung. Eine ähnliche Spannung oder zeitliche Nähe stellt keine Verbindung zwischen zwei Dateien her.
- Angegebene UTC-Zeiten dürfen der Zuordnung nicht widersprechen. Eine bekannte Messung vor Zyklusbeginn oder bereits im nachfolgenden Zyklus sperrt den Vergleich. Unbekannte Zeiten bleiben unbekannt. Die Reihenfolge A und B folgt der Auswahl.
- Gemischte Quellen, unterschiedliche Profile, gleiche Zyklusnamen, gleiche bekannte Startzeiten und nicht unterscheidbare Spannungsreihen desselben Ursprungs werden abgewiesen. Das gilt auch für identische Reihen ohne bekannte Zeit. Die Originaldaten getrennt prüfen. Verschiedene Adapterwege werden getrennt angezeigt.
- Ein manueller Abbruch und ein Stopp in der Spannungsreihe bleiben beide sichtbar. Spätere Werte belegen keine Freigabe. Bei gleicher gemeldeter Ausgangsstellung und unterschiedlicher Funktion erklärt die Stellung allein die Abweichung nicht. Der Schalter selbst kann damit weder bestätigt noch ausgeschlossen werden.
- Ein einzelnes oder fehlendes GRA-Protokoll ergibt keinen Signalvergleich. Mit zwei passenden Aufnahmen gelten zusätzlich die Prüfungen des Signalmonitors. Ohne belegte Signaldefinitionen lassen sich keine Aussagen über die tatsächliche Übertragung an das Motorsteuergerät treffen.

## Wenn der Versuch abbricht

**Zuordnung prüfen** zeigt den wichtigsten Stopp zuerst. Buchstaben bezeichnen die gewählten Dateien, Probennummern die Reihenfolge innerhalb der jeweiligen Spannungsreihe. Eine rein manuelle Angabe hat keine Probennummer. Die Reihenfolge der Hinweise gibt an, was in den vorhandenen Unterlagen zuerst zu klären ist. Es wird kein neuer Versuch gestartet.

| Befund | Nächster Schritt mit vorhandenen Daten |
| --- | --- |
| Anschlussfreigabe ungeklärt | Schließbefund und letzte protokollierte Phase prüfen. Anschluss nicht erneut öffnen. Prozessende allein belegt keine Freigabe. |
| Versorgung unklar oder außerhalb 11,8–15,5 V | Quelle und Messzeit feststellen. Die aktuelle Versorgung bleibt vor einer weiteren Probe zu klären. |
| API abweichend oder Timeout beim Öffnen | Gespeicherte Treiberzuordnung, letzte bestätigte Phase und Fehlercode prüfen. Der Öffnungsfehler sagt nichts über die Erreichbarkeit des Motorsteuergeräts aus. |
| Port, Empfang, ATI oder Spannungsantwort auffällig | Im separaten ELM-Einzelbefund die betroffene Phase nachsehen. Fehlende Spannung offen lassen. |
| Kommunikation abgebrochen | Die letzte bestätigte Antwort vom abgebrochenen Schritt trennen. |

Ein fehlgeschlagener Abschluss mit 11,79 V ergibt zwei Prüfpunkte für dieselbe Probe. Ein späterer höherer Wert hebt keinen davon auf. Auch die manuelle GRA-Spannung wird gesondert angezeigt. Sie bleibt außerhalb von Minimum, Maximum und Messzeiten der Adapterreihe. Eine manuelle Angabe außerhalb des Prüfbereichs erzeugt einen eigenen Warnhinweis, selbst wenn alle Adapterproben im Bereich liegen. Keine dieser historischen Angaben erteilt oder entzieht eine aktuelle Hardwarefreigabe.

Bei zwei GRA-Aufnahmen bleiben [Gegenbefunde](GRA-ZYKLEN.md) auch bei einem Stopp einsehbar. Das Standprotokoll gibt zuerst den offenen Stopp aus. Der separat geöffnete Signalmonitor wertet nur die GRA-Dateien aus. Im JSON von `stand-session review` stehen die Hinweise unter `stopChecks` mit `slot`, `kind`, `probes` und `action`. Die Eingabedatei bleibt im Format v1.

## CLI im entpackten Paket

```powershell
$cli = '.\artifacts\probe-x64\OBDetektiv.Cli.exe'
& $cli stand-session sample A
& $cli stand-session sample B
```

Die beiden Beispielausgaben lassen sich als getrennte UTF-8-JSON-Dateien sichern. Die weiteren Befehle verwenden lokale Dateien.

- `stand-session review A.json [B.json]` prüft Auswahl und Inhalte erneut.
- `stand-session html A.json [B.json] NEU.html` schreibt das private Prüfblatt. Rohantworten und Profil-ID werden ausgelassen. Zyklusname, Notiz, Zeiten und Revisionen können trotzdem sensible Daten enthalten.
- `stand-session create PROFILE ID UTC LEVER FUNCTION STOP NOTE SUPPLY GRA NEU.json` ordnet einen Standtest ausdrücklich manuell zu. PROFILE ist die 32-stellige lokale Profil-ID in Kleinbuchstaben, ID der Zyklusname mit höchstens 48 Zeichen. UTC wie `2026-01-02T08:25:00Z`. LEVER ist `unknown`, `on` oder `off`. FUNCTION ist `unknown`, `working` oder `failed`. STOP ist `none`, `supply`, `open-timeout`, `communication` oder `release`. NOTE enthält höchstens 400 Zeichen. Für UTC, NOTE, SUPPLY und GRA kann jeweils `-` für fehlende Angaben stehen.

Das Format `autodiag.stand-session.v1` ist auf 1.600.000 Bytes begrenzt. Bestehende Dateien werden nicht überschrieben. Beim Laden wird die Auswertung aus den eingebetteten Daten neu berechnet. Die SHA-256-Revision bezieht sich auf den serialisierten Sitzungsinhalt und ist keine Signatur. Dieses Format schreibt weder in die Fahrzeughistorie noch in die aktive Standprüfung.
