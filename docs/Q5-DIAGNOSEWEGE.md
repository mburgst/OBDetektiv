# Audi Q5 8R · Erstidentifikation über den GD101

Stand 17. Dezember 2026 · Recherche, isolierte Ladeprüfung und Offline-Vorbereitung. Keine Verbindung zum Fahrzeug. OBDetektiv benötigt für diesen Ablauf weder CarPort noch einen importierten Referenzscan.

## Was belegt ist

Das [Audi-Selbststudienprogramm 433 zum Q5, S. 36–37](https://www.vag-technique.fr/ext_files/ssp/vw/SSP_433_Audi_Q5.PDF#page=37) zeigt den Diagnose-CAN und die Vernetzung über J533. Die Diagnosenummern in der folgenden Tabelle sind logische Anzeigeadressen. Die Vergleichsstände stammen aus einem [öffentlich gemeldeten Scan eines Q5 2010 2.0 TDI quattro](https://a4-klub.pl/topic/504862-roz%C5%82%C4%85czanie-skrzyni-bieg%C3%B3w-s-tronic-w-audi-q5). Der Scan liefert keine TP-Kanalaufzeichnung. Keine dieser Identitäten ist für den eigenen Q5 bestätigt.

| Anzeige | Ziel | Vergleichsstand aus Q5-Scan | Unabhängiger Protokollhinweis |
| --- | --- | --- | --- |
| 19 | Diagnoseinterface für Datenbus J533 | 8T0 907 468 T, H09 0105 | [Bericht S. 7](https://www.motor-talk.de/forum/aktion/Attachment.html?attachmentId=804204#page=7) mit gleichem Teilenummern- und Versionsstand |
| 03 | ABS / ESP J104 | 8R0 907 379 M, H06 0020 | [ESP8 quattro S. 2](https://www.motor-talk.de/forum/aktion/Attachment.html?attachmentId=804805#page=2) mit **8R0 907 379 BA, H09 0020**. Der Nachweis für M fehlt. |
| 16 | Lenksäulenelektronik J527 | 8K0 953 568 F, H16 0014 | [Bericht S. 6](https://www.motor-talk.de/forum/aktion/Attachment.html?attachmentId=804204#page=6) mit gleichem Teilenummern- und Versionsstand |

Die genannten Protokollberichte weisen jeweils **KWP2000 CI über VW TP 2.0 auf 11-Bit-CAN mit 500 kbit/s** aus. Ein [weiterer 8R-Bericht](https://www.motor-talk.de/forum/aktion/Attachment.html?attachmentId=804805) zeigt sogar Motor-UDS und TP 2.0 bei anderen Steuergeräten im selben Fahrzeug. Eine generische OBD-Antwort auf 7E8 oder ein positiver Test mit UDS F187/F189 legt daher keinen Diagnoseweg für 19, 03 oder 16 fest. Die öffentlichen Berichte dienen nur dem Faktenabgleich. Keine Übernahme von Software, Fremddefinitionen, Identifikationsdaten von Personen oder vollständigen Scans.

## Was die Adressen bedeuten

[ACTIA beschreibt TP 2.0](https://www.ime-actia.de/en/vehicle-diagnostics/tp1-6-2-0/) als verbindungsorientierten Transport. Die [öffentliche Beschreibung des Telegrammformats](https://icanhack.nl/knowledge-base/diagnostics/vw-tp20/) beruht auf Beobachtungen und ist keine verbindliche Audi-Spezifikation.

1. In diesem Profil geht der Kanalwunsch an CAN-ID `0x200`. Er enthält eine eigene TP-Zielnummer. Die Aufbauantwort wird auf `0x200 + TP-Zielnummer` erwartet.
2. Erst die passende Bestätigung legt das Paar für den anschließenden Datenaustausch fest. Die Sitzung handelt zusätzlich Blockgröße und Zeitparameter aus. Alle Richtungen in OBDetektiv gelten aus Sicht des Testers.
3. Die angezeigten Nummern 19, 03 und 16 belegen keine konkreten TP-Zielbytes. Auch die Aufbauantwort ist keine dauerhafte Datenadresse. Ein [Prüfstandsbeispiel eines anderen VW-Gateways](https://www.mikrocontroller.net/topic/559904#7514406) zeigt 1F und 21F für 3C0 907 530 C. Das rechtfertigt keine Übertragung auf J533 im Q5.
4. Im Beispiel von I CAN Hack geht der Identifikation ein Sitzungswechsel voraus. Der unten ausgewertete Gateway-Mitschnitt zeigt einen anderen Ablauf. Für den Q5 fehlen der Nachweis in der Standardsitzung und das konkrete Antwortformat. OBDetektiv simuliert ausschließlich einen Dialog ohne Sitzungswechsel. Es gibt keine automatische Zuordnung von Teilenummer oder Softwarestand.

## Nachrecherche zu den TP-Zielnummern

Eine [Hochschularbeit zum Passat CC TDI 2009, Abschnitt 4.2, Tabelle 4.2.1](https://lnu.diva-portal.org/smash/get/diva2%3A224400/FULLTEXT01.pdf#page=16) zeigt für ein J533 mit 3C0 907 530 L den Aufbau über TP-Ziel 1F mit Antwort auf 21F. Der erste gezeigte KWP-Dienst nach A0/A1 ist 1A 9B. Auf 5A 9B folgen innerhalb von 48 Nutzdatenbytes eine lesbare Kennung und eine vierstellige Versionsangabe. Der spätere Dialog im selben Mitschnitt betrifft ein anderes Ziel und beginnt mit einem Sitzungswechsel. Auch das [ACTIA-Beispiel](https://www.ime-actia.de/fahrzeugdiagnose/tp1-6-2-0/) illustriert 1A 9B als Identitätsdienst mit segmentierter Antwort. Keines der Beispiele belegt die Option für die drei Q5-Steuergeräte.

Ein [unabhängiger Prüfstandsbericht mit zeitgestempelten CAN-Frames](https://www.elektroda.pl/rtvforum/topic3864647.html) enthält im Mitschnitt ab 37,756 s den Aufbau über 1F/21F und danach **zwei getrennte** KWP-Antworten. Die Kennung im zweiten Datensatz passt zu 1K0 907 530 E. Der Threadtitel ist kein Beleg für die Plattform des Steuergeräts. Ausgewertet wurde der eigene Mitschnitt des Autors, ohne Übernahme fremder Implementierungen oder Datenbanken.

Die erste Antwort nach 1A 9F hat 152 Nutzdatenbytes einschließlich des positiven Dienstes. Nach dem Präfix 5A 9F 91 folgen bei einer Aufteilung in Vierergruppen 37 unterschiedliche erste Bytes und 37 unterschiedliche zweite Bytes, dann FF. Die unten aufgeführten Paare sind direkt im Mitschnitt beobachtbar. Ihre Deutung als Anzeigeadresse und TP-Ziel ist eine **Hypothese**. Insbesondere waren 03 und 16 laut Autor am Prüfstand nicht vorhanden. Keine Aussage über Verbau oder Erreichbarkeit aus dem Vorhandensein eines Paars ableiten.

| Anzeige | Offset ab 5A, nullbasiert | Mögliches TP-Ziel | Aufbauantwort nach TP-Regel | Stand der Identifikation |
| --- | ---: | --- | --- | --- |
| 19 | 139 | 0x1F | 0x21F | Für fremde Gateways zusätzlich echter Kanalaufbau und 1A 9B beobachtet |
| 03 | 11 | 0x03 | 0x203 | Nur Listenpaar. Kein zugeordneter Kanalaufbau und kein bestätigter Identitätsdienst |
| 16 | 67 | 0x2A | 0x22A | Nur Listenpaar. Kein zugeordneter Kanalaufbau und kein bestätigter Identitätsdienst |

Das [Datenblatt zum XG ET7190, Abschnitt 5.3.1](https://doczz.net/doc/1685618/chapter-1-device-overview) nennt für das Gateway ebenfalls 1F und 21F als Beispiel. Die beiden letzten Aufbauantworten sind berechnet. Sie wurden in diesem Mitschnitt nicht beobachtet. Keine der drei Zeilen dient als ausführbare Route. 1A 9F ist ein Hinweis für den Offline-Abgleich von Gateway-Antworten und kein Bestandteil des vorbereiteten Sendeablaufs.

Für einen Nachweis am 8R braucht es den Ursprung einer Aufnahme einschließlich Fahrzeugvariante, die Zuordnung zum abgefragten Gerät, einen vollständigen Aufbau samt A0/A1 und den ersten Dienst mit Antwort. Eine vorherige Sitzung oder eine schon laufende Diagnosesoftware kann die Aussage zur Standardsitzung verfälschen. Die Tabelle allein genügt auch nach einer persönlichen Freigabe nicht als technische Grundlage für einen Versuch.

## Gateway 19 im zusammenhängenden Mitschnitt

Ein [zweiter Q5-Scan von einem 2009er Q5](https://www.audizine.com/threads/audi-q5-2009-vehicle-speed-sensor-p150e-implausible-to-abs-control-module.911629/) nennt für J533 dieselbe Softwareteilenummer 8T0 907 468 T und GW-BEM 4CAN-M H09 0105 wie der 2010er Vergleich. Beide nennen die Hardwareteilenummer 8T0 907 468 K. Das [Audi-Diagnoseinterface im VCDS-Wiki](https://wiki.vcdspro.de/steuergeraete/audi-a4s4rs4-8k-diagnoseinterface/) zeigt ebenfalls diese Kombination. Der [separate Protokollbericht](https://www.motor-talk.de/forum/aktion/Attachment.html?attachmentId=804204#page=7) belegt TP 2.0 mit KWP2000 für diesen Softwarestand. Die Scans enthalten keine zugehörigen TP-Frames.

Mit OBDetektiv wurde der [öffentliche Prüfstandsmitschnitt](https://www.elektroda.pl/rtvforum/topic3864647.html) von 37,756 bis 39,184 Sekunden als zusammenhängender Kanal ausgewertet. Zeitbasis ist die Zeit seit dem ersten Frame. Der tatsächliche Aufnahmezeitpunkt ist unbekannt. Die Zuordnung der Richtung folgt den CAN-Kennungen im Aufbau. Der Fremdmitschnitt wird nicht mitgeliefert.

| Prüfung | Beobachtung im fremden Mitschnitt |
| --- | --- |
| Aufbau | Ziel 1F, Antwort 21F, Empfang 300 und Senden 32E aus Testersicht |
| Erster Dienst 1A 9F | 152 Byte, Paar 19/1F passt zum Aufbau. 03/03 und 16/2A bleiben Listenhypothesen |
| Anschließendes 1A 9B | 48 Byte, mögliches Kennungsmuster 1K0 907 530 E und 0110. Andere Teilenummer als beim Q5-Vergleich |
| Abschließendes 1A 91 | 17 Byte. Nur Antwortkennung und Telegrammfolge geprüft, keine Interpretation des Inhalts |
| Abschluss | Beidseitiges A8 nach 55 Frames. Keine Aussage über den Treiberabschluss oder die Spannung |

Der Kanal stützt die Interpretation des Paars 19 für das beobachtete Gerät. Die Übertragbarkeit auf ein 8T0-Gateway bleibt offen. Der Prüfstand enthielt laut Autor nur Gateway und Motorsteuergerät. Die Paare 03 und 16 belegen daher weder Verbau noch Erreichbarkeit. Auch ein passender Vergleich von Teilenummer und Softwarestand würde allein keine Hardwarefreigabe ergeben.

### Eine Gateway-Spur offline prüfen

**Steuergeräte → Gateway-Spur öffnen …** liest eine lokale Datei im Format `autodiag.tp20-gateway-trace.v1`. Das mitgelieferte Beispiel `gd101-gateway-trace.json` verwendet erfundene Werte und ein anderes TP-Ziel. Im lokalen Windows-Paket liegt es neben der EXE. Der reine Antwortdatensatz für `gateway-record` enthält keine Transportinformationen und ist für diesen Dialog ungeeignet.

```powershell
dotnet src/OBDetektiv.Cli/bin/Release/net10.0/OBDetektiv.Cli.dll gd101-tp20 gateway-trace examples/gd101-gateway-trace.json
```

Das Profil nimmt genau eine bereits vorliegende TP-Spur mit Quelle, Herkunft, Fahrzeugalias, Aufnahmezeit mit Zeitzone oder explizit `null` für unbekannt und höchstens 128 normalisierten Frames über maximal fünf Sekunden an. Die Quelle ist `simulation`, `published-unverified` oder `manual-unverified`. Die relativen Framezeiten sind für dieses Profil Pflicht. Der Prüfer zeichnet nichts auf. Es gibt keine Übernahme in die Fahrzeugakte oder eine Sendeanbindung.

Erwartet werden C0/D0 und A0/A1, dann 1A 9F als erster Dienst, optional 1A 9B und danach optional 1A 91. Zwischen den Antworten und dem nächsten Dienst oder Abschluss ist jeweils ein A3/A1 mit unveränderten Parametern zulässig. Die Zähler je Richtung laufen über Dienstgrenzen und den Übergang F auf 0 fort. Der Prüfer kontrolliert Kanal, Länge, Blockgrenzen, ACKs, T1 für Bestätigungen, T3 zwischen Datenframes einer Antwort und A8 in beiden Richtungen. Nur eine vollständige, widerspruchsfreie Übertragung darf Zielkandidaten liefern. Eine alleinige Antwort auf 1A 9F liefert keine Teilekennung. Fehlende, mehrdeutige oder dem Aufbau widersprechende Paare für 19 verhindern die Zuordnung. Das Verfahren kann die Herkunft einer Datei und die Authentizität der aufgezeichneten Frames nicht beweisen.

Das Profil wertet eine vorhandene Beobachtung aus. Die bisherige Einzelprüfung verlangt weiter genau 1A 9B und die Spannungs- und Abschlussangaben. Die J2534-Simulation sendet weder 1A 9F noch 1A 91. Der nächste belastbare Nachweis ist eine rechtmäßig vorliegende Spur des passenden Audi-Gateways mit eindeutigem Fahrzeugkontext und erster Identitätsanfrage. Ein abweichendes Datenformat bleibt offen.

### Kann 1A 9B der erste Dienst sein?

Bei einem anderen Gateway ja. Die [Hochschularbeit zum Passat CC TDI 2009, Tabelle 4.2.1](https://lnu.diva-portal.org/smash/get/diva2%3A224400/FULLTEXT01.pdf#page=16) zeigt 17 Frames vom Aufbau bis zum beidseitigen A8. Im abgebildeten Kanal folgt direkt 1A 9B. OBDetektiv erkennt 48 Antwortbytes und das Kennungsmuster 3C0 907 530 L / 0152. Beim letzten Datensegment ergab sich die Länge aus den zwei sichtbaren Bytes. Zeiten fehlen. Der zuvor beschriebene Prüfstand mit 1K0 907 530 E / 0110 beginnt dagegen mit 1A 9F. Beide Spuren zeigen Ziel 0x1F und Aufbauantwort 0x21F. Keine gehört zum Audi-Vergleichsstand 8T0 907 468 T / 0105. Der erste Dienst im Ausschnitt belegt auch keine Vorgeschichte des Steuergeräts vor dem Mitschnitt.

Für eine isolierte Erstanfrage öffnet derselbe Dialog auch `autodiag.tp20-gateway-first.v1` wie in `gd101-gateway-first.json`. Nur 1A 9B ist zulässig. Keine Liste, keine Folgeanfrage. Bei fehlenden relativen Zeiten muss jedes `elapsedUs` explizit `null` sein. Dann bleiben Dauer, T1 und T3 ungeprüft. Mischungen sind ungültig. Auch eine passende Kennung bestätigt die Herkunft und den Live-Kanal nicht.

### Überwachte Generalprobe

Im vollständig entpackten lokalen Paket **Steuergeräte → Gateway 19 überwacht simulieren** wählen. Der separate Testprozess simuliert zwei Spannungsmessungen und genau eine Identitätsanfrage. Die Oberfläche zeigt das simulierte Ergebnis oder den Abbruchgrund. **Gateway-Test abbrechen** verwirft den Lauf. Kein Adapter erforderlich. Die CLI unterstützt zusätzlich vier Fehlerfälle.

```powershell
$cli = 'src/OBDetektiv.Cli/bin/Release/net10.0/OBDetektiv.Cli.dll'
dotnet $cli gd101-tp20 gateway-trace examples/gd101-gateway-first.json
foreach ($case in 'ok','drop','timeout','wrong-id','cleanup') {
    dotnet $cli gd101-tp20 supervise $case
}
```

Die Fehlerfälle stehen für Spannungsabfall vor 1A 9B, ausbleibende oder fremde Aufbauantwort und ungeklärten Abschluss. Auch ein korrekt simulierter Fehler kann Exitcode 0 liefern. Für das Ergebnis zählen `state`, `complete` und `deviceClosed`. Die Simulation prüft weder den Treiber noch reale Laufzeiten.

## Stand der Kanalbestätigung und der GD101-Anbindung

Die ergänzende Suche nach der exakten SW-Teilenummer, nach Rohframes für 1F/21F und nach dem ersten Identitätsdienst lieferte keinen öffentlich nachvollziehbaren Kanal für den Audi-Stand. [Ross-Tech](https://wiki.ross-tech.com/wiki/index.php/Audi_CAN_Gateway_using_CAN_protocol) nennt für die MLB-Baureihen einschließlich des Q5 8R mehrere Gateway-Stände. Die Zuordnung zum eigenen Q5 ist offen. Die beiden ausgewerteten VW-Aufnahmen dürfen weder als Adressfreigabe noch als Nachweis der ersten Audi-Anfrage dienen.

Für einen belastbaren Abgleich sind Fahrzeugkontext und unabhängige Zuordnung des J533 erforderlich. Eine zulässig vorliegende ungekürzte Aufnahme sollte den Zustand vor dem Aufbau, C0/D0, die tatsächlich ausgehandelten Datenkennungen, A0/A1, die erste Anfrage samt Antwort und den Abschluss im selben Kanal enthalten. Die Offline-Auswertung beginnt beim Aufbau. Die Vorgeschichte ist getrennt zu prüfen. Aus einem übereinstimmenden ASCII-Muster allein lässt sich weder H09 noch eine Standardsitzung ableiten. Bleibt ein anderes Antwortformat offen, zuerst dieses Format separat belegen.

### Dateiprüfung vor jeder weiteren Ladeprüfung

**Hardware → Treiberdatei offline prüfen** oder `driver-file-check` liest die DLL als Datei. Die CLI zeigt unter `canExports` zusätzlich die relativen Adressen (RVA, dezimal). Für die bereits untersuchte GD101-V2.3-Datei mit SHA-256 `962412642248AF65BF8AE8182C6D9A1C26D7173474FB114807D5C8D2D703E2CF` ergab die statische Prüfung diese sechs zusätzlichen Verweise.

| Funktion | RVA (hex) |
|---|---|
| PassThruConnect | 25F90 |
| PassThruDisconnect | 25FB0 |
| PassThruStartMsgFilter | 26090 |
| PassThruStopMsgFilter | 260E0 |
| PassThruWriteMsgs | 26120 |
| PassThruReadMsgs | 26030 |

Alle sechs liegen in einem [virtuellen Abschnittsbereich ohne Dateibytes](https://learn.microsoft.com/en-us/windows/win32/debug/pe-format#section-table-section-headers). Die Werte beziehen sich auf das geladene Abbild. Die Prüfung vom 14. Dezember betraf ausschließlich Open, Close, ReadVersion und Ioctl.

**Realer Ladebefund vom 17. Dezember 2026** · Ein isolierter x86-Prozess in der Windows-Sandbox hat die oben benannte Herstellerdatei einmal geladen. Alle zehn Namen wurden an den erwarteten relativen Adressen aufgelöst. Die jeweils sechs geprüften Bytes enthielten mindestens einen Wert ungleich null. Der Prüfer hat die DLL wieder entladen und keine der Funktionen aufgerufen. Der GD101 war physisch getrennt.

OBDetektiv zeigt den historischen Befund, wenn SHA-256, x86-DLL-Format und die zehn virtuellen Verweise einschließlich der relativen Adressen übereinstimmen. Unter `sandboxObservation` stehen die Zeitgrenzen des damaligen überwachten Laufs in UTC. Die normale Dateiprüfung lädt keine Bibliothek. Der Befund ist unabhängig vom Speicherort der identischen Datei. Eine Dateikopie berechtigt zu keiner Geräteprobe. Ein anderer Hash, ein fehlender Verweis oder ein Adresskonflikt schließt diesen Abgleich aus.

Damit ist die Frage nach den zehn Einsprungadressen für diese Datei im Gast geklärt. Aufrufkonvention, Antwort des Adapters, Buszugriff und die Audi-Zieladresse bleiben offen. Für die spätere Geräteprobe gelten unverändert die Voraussetzungen der vier bisherigen Ziele. Vor einem separat freigegebenen Standard-OBD-Kanal kontrolliert der Worker bei diesem GD101-Abbild zusätzlich die sechs CAN-Ziele. Es gibt keinen neuen Live-Dienst.

Der eigene native C-Test prüft die Aufrufgrenze mit einem synthetischen Gegenüber auf x86 und x64. Er ist kein Bestandteil des Windows-Pakets. PassThruWriteMsgs transportiert in diesem Test nur erfundene TP-Steuerframes und die eine Leseanfrage. Es gibt keine ECU-Schreibdienste.

## Vorbereitung des echten Weges

[GODIAG](https://godiag.com/products/godiag-gd101-j2534-passthru-diagnostic-cable-for-ford-mazda-honda-toyota-renault-forscan-scanmaster-sdd-pcm-flash-elm327-j1979) nennt J2534 und ELM327. Für den TP-Kanal ist ein separater [J2534-CAN-Kanal](https://www.quantexlab.com/en/develop/j2534/pt_connect.html) vorgesehen. Damit bleiben die TP-Steuerframes sichtbar. Die vorhandenen ISO15765-Motorfunktionen und die ELM-UDS-Simulation sind dafür ungeeignet.

- Vor dem ersten Senden den konkreten TP-Zielwert, die Zuordnung zum Steuergerät und eine einzelne Identitätsabfrage in der Standardsitzung durch belastbare technische Unterlagen oder eine rechtmäßig vorliegende, eindeutig zugeordnete Busaufzeichnung belegen. Vorrang hat 19. Für 03 und 16 gilt die Prüfung separat. Kein Raten, Adresssuchlauf, Protokollwechsel oder Wiederholen.
- Zunächst nach gesonderter Freigabe den GD101 mit passendem überwachten Worker, Treiberbindung, Version, Versorgung und ordentlichem Abschluss prüfen. Der frühere Timeout bleibt relevant. Ein funktionierender ELM-Modus bestätigt die native Roh-CAN-Schnittstelle nicht.
- Separat am GD101 zu qualifizieren sind Kanalaufbau, [exakter PASS_FILTER](https://quantexlab.com/en/develop/j2534/pt_start_msgfilt.html) für die Aufbauantwort, Wechsel auf die bestätigte Empfangskennung, tatsächliche Laufzeiten und Freigabe der Ressourcen. Der Offline-Empfangsparser prüft die [CAN-Nachrichtenstruktur](https://law.resource.org/pub/us/cfr/ibr/005/sae.j2534.2002.pdf#page=16) mit vier Kennungsbytes, 1–8 Datenbytes, ohne Statusflags oder Zusatzdaten. Die [Aufrufschicht für J2534](DRIVER-LIFECYCLE.md) ist ausschließlich mit lokalen Testfunktionen verbunden.
- Erst nach diesen Nachweisen und expliziter Freigabe für genau ein Ziel im Stand wäre die Identifikation zulässig. Keine konkurrierenden Tester. Versorgung unmittelbar davor und im Verlauf überwachen. Abbruch bei Instabilität, Kommunikationsfehler oder ungeklärtem Abschluss. Keine Folgedienste. Keine DTC-Abfrage, Signalauswertung oder Schlussfolgerung zum Tempomat aus einer Identitätsantwort.

## Offline ausprobieren

**Steuergeräte → Diagnosewege anzeigen** zeigt den Vergleich. **TP 2.0 simulieren** prüft drei getrennte, erfundene Dialoge. **J2534 simulieren** prüft die Aufrufschicht mit längeren Antworten. **TP-Aufnahme öffnen …** wertet eine einzelne lokale Datei wie der CLI-Befehl inspect aus. Die bisherige ELM-UDS-Simulation bleibt getrennt.

```powershell
$cli = 'src/OBDetektiv.Cli/bin/Release/net10.0/OBDetektiv.Cli.dll'
dotnet $cli gd101-tp20 plan
dotnet $cli gd101-tp20 simulate 19
dotnet $cli gd101-tp20 sample 03
dotnet $cli gd101-tp20 review examples/gd101-tp20-16.json
dotnet $cli gd101-tp20 abi 19
dotnet $cli gd101-tp20 abi 03 drop
dotnet $cli gd101-tp20 inspect examples/gd101-tp20-observation.json
dotnet $cli gd101-tp20 gateway-record examples/gd101-gateway-record.json
```

**inspect** kann die TP-Zielnummer auch bei leerer Zielangabe aus dem ersten C0 einer vollständigen Einzelaufnahme ermitteln. Die ursprünglich deklarierte Nummer und der abgelesene Wert bleiben getrennt. Widersprüche, fehlender Abschluss oder zusätzliche Frames verhindern die Ausgabe eines Zielkandidaten. Die angegebene Modulnummer ist weiterhin eine Behauptung des Erfassers. Nur für einen 48-Byte-Datensatz mit 5A 9B betrachtet die Software die nachfolgenden zwölf ASCII-Zeichen und vier Ziffern als mögliches Kennungsmuster. Die restlichen Bytes bleiben uninterpretiert. **review** verlangt weiterhin eine deklarierte Route.

**gateway-record** verarbeitet ausschließlich eine bereits zusammengesetzte Antwort aus einer lokalen Datei nach dem Beispiel des Schemas autodiag.tp20-gateway-record.v1. Herkunft, Zeit und Alias müssen angegeben werden. Die Software prüft das enge 152-Byte-Muster und zeigt nur die Paare für die drei interessierenden Nummern an. Bei doppelten Zuordnungen wird die gesamte Deutung verworfen. Ein fehlender Eintrag ist kein Nachweis für ein fehlendes Gerät. Die Bedeutung der übrigen Bytes bleibt offen. Der Befehl überprüft keine Transportframes und hat keine Anbindung an einen Sender.

Die drei Beispieldateien enthalten frei erfundene TP-Ziele und CAN-Paare. Im Entwicklungspaket liegen die Dateien direkt neben der Anwendung. Keine Verwendung als Fahrzeugprofil.

Das Format `autodiag.gd101-tp20.v1` enthält genau ein Ziel, Quelle `simulation` oder `manual-unverified`, lokalen Alias, Aufnahmezeit mit Zeitzone, Herkunft der TP-Zuordnung, Zielbyte, Spannungswert in Volt und gemeldeten Treiberabschluss. Die Beispiele verwenden einen synthetischen Zeitnullpunkt. Fehlende Originalzeiten dürfen nicht ersetzt werden. Die normalisierten Frames enthalten Mikrosekunden ab Aufnahmebeginn, Richtung tx/rx, ganzzahlige CAN-ID und Hex-Nutzdaten ohne Kennung. Keine vollständigen Busmitschnitte importieren. Maximal 128 Frames, fünf Sekunden, 128 KiB. Der Einzelwert von 11,8 bis 15,5 V ist nur eine Bereichsprüfung.

Das enge Prüfprofil verlangt C0/D0, A0/A1, eine Identitätsanfrage, korrekte Sequenz und Länge, passende Blockbestätigungen, T1 für Bestätigungen, T3 zwischen Antwort-Datenframes und beidseitiges A8. Keine allgemeine Zeit- oder Normkonformitätsprüfung. Fehlende Frames bleiben unvollständig. Ablehnung, ausstehende Antwort, ungültige Daten und offener Abschluss bleiben unterscheidbar. `complete` bezieht sich ausschließlich auf die positive, abgeschlossene Aufzeichnung. `liveAllowed` bleibt immer falsch.
