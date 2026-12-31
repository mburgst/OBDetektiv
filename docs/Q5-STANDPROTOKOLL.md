# Q5 · Digitales Standprotokoll und Gegenprobe

## Wann fällt der Tempomat aus?

Öffne **Tempomat → Vier Starts simulieren**. Du siehst zwei Meldungen „funktioniert“ und einen Ausfall bei Hebel EIN. Beim vierten Start stand der Hebel auf AUS. Die Funktion blieb unbekannt. Die Auswertung wählt aus den beiden funktionierenden Starts denjenigen mit den passenden Signalspuren zum Ausfall. Über **Signalspuren A und B vergleichen** siehst du die Abweichung bei SET. Das Beispiel ist vollständig synthetisch.

Für deine eigenen Beobachtungen brauchst du zunächst weder Adapter noch Messwertdateien.

1. Wähle dein Profil unter **Fahrzeughistorie**. Gehe zu **Tempomat → Start dokumentieren**. Das Formular öffnet sich unter **Berichte**. Es gilt für den dort genannten Standkontext mit Automatik. Vergib einen eigenen Namen pro Zündzyklus, etwa „Montag früh“ oder „Montag nach Einkauf“.
2. Halte die Hebelstellung vor dem Einschalten und die beobachtete Funktion getrennt fest. Lass unsichere Angaben offen. Bestätige die Zuordnung erst nach Prüfung und speichere jeden Start als eigene JSON-Datei. Einzelheiten stehen unten.
3. Öffne **Tempomat → Standprotokolle vergleichen …** und wähle mit Strg oder Umschalt 2 bis 32 Dateien zusammen aus. Verwende nur Protokolle derselben Quelle und desselben Fahrzeugprofils. Bei einem Profilwechsel wird die Auswertung geleert. Der Vergleich lässt ungespeicherte Eingaben im Einzelformular stehen.
4. Lies die Zeile für EIN oder AUS. **Offen** bedeutet, dass die Funktion unbekannt ist. Ein Start mit Abbruch zählt nur unter **Stopp**. Schon ein Stopp in der Auswahl hat Vorrang vor jeder Paarempfehlung. Kläre zuerst den angezeigten Hinweis anhand der vorhandenen Unterlagen.
5. Unter **Alle Starts und Auswahl der Gegenprobe** kannst du die Zuordnung nachvollziehen. **Vergleich als HTML sichern …** erstellt ein privates, druckbares Blatt ohne Profil-ID, freie Notizen und Rohantworten. Die Datei enthält Zyklusnamen und Zeiten und bleibt unverschlüsselt.

Die Gegenprobe besteht aus **A mit gemeldeter Funktion** und **B mit gemeldetem Ausfall** bei derselben bekannten Hebelstellung. Die Buchstaben beschreiben hier die Funktion, unabhängig von Dateireihenfolge und Zeitpunkt. Die meisten vollständig vergleichbaren Signalspuren haben Vorrang. Bei Gleichstand entscheidet der kleinste bekannte Abstand zwischen den Zündzeiten, danach die Zyklusnamen. Fehlende Zeiten bleiben unbekannt. Die Zahl der Abweichungen spielt bei der Auswahl keine Rolle.

Ein Ausfall und ein funktionierender Start bei gleicher Stellung zeigen, dass die Stellung allein den Unterschied nicht erklärt. Sie beweisen keinen Schalterdefekt. Ohne passende Signalaufnahmen bleibt offen, welche Werte die Steuergeräte tatsächlich gesehen haben. Gleiche Zyklusnamen, doppelte Aufnahmen, widersprüchliche Zuordnungen oder zeitlich überlappende Messungen sperren die gesamte Auswahl.

## Den Ausfall Schritt für Schritt eingrenzen

Nach **Standprotokolle vergleichen …** beginnt die **Geführte Prüfung** für das angezeigte Paar. Unter **Berichte** kannst du auch zwei bereits ausgewertete Protokolle über **Gegenprobe Schritt für Schritt prüfen** übernehmen. OBDetektiv verwendet die geöffneten Daten und ordnet sie für die Prüfung neu. **A funktionierte, B fiel aus.** Ein Stopp oder eine fehlende Gegenprobe verhindert den Einstieg.

1. Öffne **Mögliche Ursachen und Gegenbelege**. Ein Hinweis nur beim Ausfall wiegt stärker als eine Auffälligkeit, die auch bei Funktion auftritt. Unvollständige oder gesperrte Spuren bleiben offen. Ohne Signalpaar startet die Prüfung mit der Frage nach einem dokumentierten Sperrgrund.
2. Sind Signale vorhanden, prüfe zuerst anhand unabhängiger Unterlagen, ob Zuordnung, Polarität und Bedienung passen. **Nein** hält die Prüfung an und nimmt die Rangfolge zurück. Kläre die Ausgangsdaten, bevor du mit korrigierten Protokollen neu beginnst. Bei **Unklar** bleiben alle Signalhinweise vorläufig.
3. Beantworte nur die angezeigte Frage. **Ja** stützt den Verdacht, **Nein** verlangt einen dokumentierten Gegenbefund und **Unklar** lässt die Frage offen. Ein Hinweis oder Widerspruch kann zu einer Rückfrage nach einem weiteren, unabhängigen Startpaar führen. Benutze dafür keine der beiden bisherigen Aufnahmen erneut.
4. Unter **Meine Antworten** siehst du den Verlauf. **Letzte Antwort zurücknehmen** berechnet den vorherigen Stand erneut. **Vergleich als HTML sichern …** bewahrt die Begründungen, deine Antworten und den offenen Schritt als privates Blatt. Die Originaldateien bleiben unverändert.

| Was zeigen die Aufnahmen? | Welcher Verdacht wird geprüft? |
|---|---|
| Derselbe Hebelbefehl ist nur in B in 16 und 01 auffällig. | Bedienung und Erkennung an der Lenksäule prüfen. Die zweite Auffälligkeit zählt nicht zusätzlich als Weiterleitungsfehler. |
| 16 erkennt den Wechsel in A und B, 01 bleibt nur in B konstant. | Signalweg zum Motorsteuergerät und Messwertzuordnung abgleichen. |
| Ein Bremskanal ist nur in B auffällig. | Eine abweichende Bremsbedingung prüfen. Beide Kanäle müssen je Phase aus derselben Antwort stammen. |
| Die erfassten Befehle und Bremsphasen sind unauffällig. | Die Freigabe und einen dokumentierten Sperrgrund prüfen. Eine Sperre ist damit noch nicht belegt. |

Die Reihenfolge lautet **Hinweis**, **Widerspruch**, **Offen**, **Gegenbeleg**. Bei gleicher Einordnung steht ein manuell gemeldeter Hinweis aus einem weiteren Paar zuerst. Danach entscheidet der [Vergleich mit früheren Prüfungen](#wiederkehrende-auffälligkeiten). Bei Gleichstand gilt die Reihenfolge Sperrgrund, Bremse, Hebelerkennung, Signalweg. Das ist keine statistische Wahrscheinlichkeit. Keine der Antworten löst einen Fahrzeugzugriff aus oder bestätigt einen Defekt. Getrennte Aufnahmen belegen keine Gleichzeitigkeit.

**Zum Ausprobieren** · Wähle **Vier Starts simulieren**. Für das synthetische Beispiel kannst du die Zuordnung mit **Ja** beantworten. Antworte auf die SET-Frage testweise mit **Nein**. Der Widerspruch bleibt sichtbar, und OBDetektiv fragt nach einem anderen Startpaar. Ohne ein solches Paar wähle **Unklar**.

## Wiederkehrende Auffälligkeiten

Wähle unter **Tempomat** dein Fahrzeugprofil. Beim Öffnen einer neuen oder gespeicherten Gegenprobe vergleicht OBDetektiv automatisch die früheren Prüfungen. Bei Signalaufnahmen musst du zuerst die Zuordnung bestätigen. Unter **Mögliche Ursachen und Gegenbelege** und im privaten HTML-Bericht stehen die zugehörigen Startpaare. Die Angaben bleiben ungeprüft.

**Beispiel** · Letzte Woche hast du in zwei getrennten Prüfungen ein abweichendes Bremssignal beim Ausfall dokumentiert. Drei Hinweise auf eine andere Sperre liegen bereits sechs Wochen zurück. Fehlen im neuen Paar die Signale, fragt OBDetektiv bei sonst gleichem Stand zuerst nach der Bremse. Die Ursache bleibt offen. Ein dokumentierter Gegenbefund im aktuellen Paar setzt sie zurück.

- Gibt es schon einen aktuellen Hinweis, reicht ein gleichartiger früherer Befund. Für eine offene Frage braucht es mindestens zwei getrennte frühere Paare mit demselben Hinweis. Das schwächere der beiden besten Paare bestimmt dann die Einstufung. SET und RES sowie die beiden Bremskanäle werden getrennt ausgewertet.
- Verglichen werden die für die Prüfung gewählten A/B-Paare desselben Profils mit gleicher Hebelstellung. Wiederverwendete Starts, gleiche Aufnahmen, unvereinbare Signalzuordnungen und ungültige Prüfungen werden ausgelassen. Eine Antwort zur zusätzlichen Gegenprobe zählt nicht als weiteres Paar. Ohne Zeitangaben hängt die Trennung von deinen Zyklusnamen ab.
- Das Speicherdatum dient nur der Auswahl früherer Verläufe. Pro Öffnung werden höchstens 32 zuvor gespeicherte Prüfungen und 64 MiB Protokolldaten ausgewertet. Eine Begrenzung wird angezeigt.

### Wie Alter und Zuverlässigkeit die Rangfolge beeinflussen

Beim Öffnen zählt bei Signalbefunden die ältere der beiden Aufnahmen, bei manuellen Angaben die frühere der beiden dokumentierten Zündzeiten. Eine nachträgliche Bearbeitung verjüngt den Befund nicht. Die Zeitfenster dienen der Prüfplanung und sind keine Herstellervorgabe.

| Alter des Paars | Einfluss bei Gleichstand |
|---|---|
| Unter 30 Tagen | Höchster zeitlicher Vorrang |
| 30 bis unter 90 Tage | Hinter aktuellen Ergebnissen |
| Eine oder beide Zeiten fehlen | Geringstes Gewicht. Eine bekannte zu alte oder zukünftige Zeit schließt das Paar trotzdem aus. |
| Ab 90 Tagen oder Zeit in der Zukunft | Sichtbar ohne Gewicht, auch bei Gegenbefunden |

Innerhalb einer Altersgruppe zählt zuerst der Signalbefund mit passender manueller Antwort, dann der Signalbefund allein, dann die manuelle Angabe mit bestätigender Gegenprobe und zuletzt die einfache manuelle Angabe. Erst bei gleichem Gewicht zählt die Anzahl. Die zusätzliche Antwort erzeugt kein zweites Startpaar. Ein berücksichtigter Gegenbefund oder Widerspruch verhindert den Vorrang für diese Ursache. Der aktuelle Befund behält immer seine eigene Einstufung.

Die gegebenen Antworten bleiben in ihrer ursprünglichen Reihenfolge erhalten. Wenn sich andere Verläufe ändern, kann sich beim Wiederöffnen die nächste offene Frage ändern. Vor dem Wechsel von Vorschau 11 empfiehlt sich eine [Sicherung](HISTORY.md). Diese ältere Version kann Verläufe mit einer durch den Vergleich vorgezogenen Antwort nicht lesen.

## Nach einem Neustart weiterprüfen

1. Wähle im Reiter **Tempomat** dein **Fahrzeugprofil**. Ein neues Profil legst du unter **Fahrzeughistorie** an. Öffne deine Standprotokolle und beantworte die erste Prüffrage. Die Anzeige **Im Profil gespeichert** nennt Uhrzeit und Stand. Auch eine Rücknahme wird sofort gespeichert.
2. Öffne nach dem Neustart wieder **Tempomat** und wähle dasselbe Profil. Die zuletzt bearbeitete Prüfung öffnet sich mit der nächsten Frage oder dem bisherigen Ergebnis. Du brauchst die Originaldateien dafür nicht erneut auszuwählen. Beim Programmstart bleibt das Profil zunächst bewusst offen.
3. Unter **Gespeicherte Tempomatprüfungen** kannst du andere Vergleiche desselben Fahrzeugs über Datum und Zyklusnamen öffnen. **Vergleich leeren** schließt nur die Ansicht. Dieselben unveränderten Protokolle in anderer Reihenfolge gehören zur selben Prüfung. Eine geänderte Auswahl oder ein korrigierter Befund beginnt einen getrennten Verlauf.

Die Simulation, eine Prüfung ohne gewähltes Profil und Vergleiche ohne geeignete Gegenprobe werden nicht automatisch gespeichert. Bei einem Schreibfehler bleibt die aktuelle Frage erhalten. Falls ein anderes Fenster den Verlauf inzwischen geändert hat, öffne ihn unter **Gespeicherte Tempomatprüfungen** erneut.

**Privat und unverschlüsselt** · Die lokale [Fahrzeughistorie](HISTORY.md) enthält ab der ersten Antwort eine Kopie aller ausgewählten Standprotokolle einschließlich Notizen und eingebetteter Messdaten sowie den Antwortverlauf. Die Sicherung der Datenbank enthält diese Daten ebenfalls. Der erste Speichervorgang erweitert die Datenbank auf Schema 8. Falls du eine ältere Version wie Vorschau 10 weiterverwenden möchtest, erstelle vor der ersten Antwort eine private Datenbanksicherung. Ältere Versionen können die aktualisierte Datenbank nicht öffnen.

## Zwei Protokolle selbst auswählen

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
- `stand-session series A.json B.json C.json` wertet 2 bis 32 Standprotokolle aus. Das JSON-Ergebnis `autodiag.stand-series.v1` enthält die Zählung, Stopps und gegebenenfalls das Paar mit `guide.causes`, `guide.next` und `guide.answers`. Es kann private Daten enthalten.
- `stand-session series --answers "assignment=yes,transfer=no" A.json B.json` spielt die beiden Beispielantworten durch. Für eigene Protokolle die aktuelle `guide.next.id` mit `yes`, `no` oder `unknown` beantworten und alle bisherigen Antworten in Reihenfolge erneut angeben. Die CLI lehnt übersprungene Schritte ab. Nur auf dieselben unveränderten Dateien anwenden.
- `stand-session series-html NEU.html --answers "assignment=yes,transfer=no" A.json B.json` schreibt den Stand der geführten Prüfung im Beispiel.
- `stand-session series-html NEU.html A.json B.json C.json` erzeugt das gekürzte Blatt als neue Datei.
- `history cruise-guides PROFILE` listet gespeicherte Prüfungen für die lokale Profil-ID nach Bearbeitungszeit auf. `history cruise-guide PROFILE BASIS` öffnet mit dem Wert `basis` aus der Liste den Vergleich einschließlich der gespeicherten Antworten und der nächsten Frage. Beide CLI-Befehle lesen nur. Die Ausgabe ist privat.
- `stand-session html A.json [B.json] NEU.html` schreibt das private Prüfblatt. Rohantworten und Profil-ID werden ausgelassen. Zyklusname, Notiz, Zeiten und Revisionen können trotzdem sensible Daten enthalten.
- `stand-session create PROFILE ID UTC LEVER FUNCTION STOP NOTE SUPPLY GRA NEU.json` ordnet einen Standtest ausdrücklich manuell zu. PROFILE ist die 32-stellige lokale Profil-ID in Kleinbuchstaben, ID der Zyklusname mit höchstens 48 Zeichen. UTC wie `2026-01-02T08:25:00Z`. LEVER ist `unknown`, `on` oder `off`. FUNCTION ist `unknown`, `working` oder `failed`. STOP ist `none`, `supply`, `open-timeout`, `communication` oder `release`. NOTE enthält höchstens 400 Zeichen. Für UTC, NOTE, SUPPLY und GRA kann jeweils `-` für fehlende Angaben stehen.

Das Format `autodiag.stand-session.v1` ist auf 1.600.000 Bytes begrenzt. Bestehende Dateien werden nicht überschrieben. Beim Laden wird die Auswertung aus den eingebetteten Daten neu berechnet. Die SHA-256-Revision bezieht sich auf den serialisierten Sitzungsinhalt und ist keine Signatur. Das Öffnen einer einzelnen Datei ändert die Fahrzeughistorie nicht. Die geführte Prüfung speichert ab der ersten Antwort die ausgewählten Protokolle im gewählten Profil.
