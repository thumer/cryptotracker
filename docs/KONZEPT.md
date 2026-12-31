# Konzept: Cryptotracker neu

Stand: 30.12.2026, Entwurf zur Freigabe. Alle Zahlen in diesem Dokument sind erfunden; dieses Repository ist öffentlich, echte Bestände, Namen und Adressen gehören nicht hierher.

## Ziel

1. Jederzeit sehen, welche Coins da sind, woher sie kommen und was sie in Euro gekostet haben.
2. Bei jedem Verkauf, Tausch und Transfer selbst bestimmen können, **welche** Coins gehen. Ohne Eingriff gilt eine Standardregel.
3. Altbestand nie versehentlich verkaufen.
4. Beim Verkauf gegen Euro einen Nachweis erzeugen, der für das Finanzamt reicht.

## Die drei Begriffe

| Begriff | Bedeutung |
|---|---|
| **Posten** | Eine Menge eines Coins aus genau einem Zugang, mit Kaufdatum und Anschaffungskosten. Wird er geteilt, entstehen Teilposten, die auf ihn zeigen. |
| **Topf** | Altbestand (angeschafft bis 28.02.2021), Neubestand (danach) oder ungeklärt. Jeder Posten liegt in genau einem Topf. |
| **Weg** | Die Kette vom Euro bis heute: Kauf, Transfer, Tausch, Verkauf. |

Der Weg reißt nie ab, auch wenn ein Tausch den Topf wechselt. Herkunft und steuerlicher Topf sind zwei getrennte Angaben.

## Steuerregeln im Fachkern

| Vorgang | Folge |
|---|---|
| Kauf mit Euro | Neuer Posten, Anschaffungskosten samt Kaufgebühr |
| Transfer zwischen eigenen Wallets | Posten wandert, Datum und Kosten bleiben |
| Tausch Coin gegen Coin, Neubestand (ab 01.03.2022) | Keine Steuer, Anschaffungskosten gehen auf den neuen Coin über; Tauschgebühren zählen nicht (§ 27b Abs. 3 Z 2 EStG) |
| Tausch Coin gegen Coin, Altbestand | Verkauf und Neukauf: Der erhaltene Coin ist Neubestand mit dem Marktwert als Anschaffungskosten (BMF, Rechtsanfragen zum KESt-Abzug auf Kryptowährungen, Punkt 3) |
| Verkauf gegen Euro oder Bezahlen, Neubestand | Steuerpflichtig mit 27,5 % |
| Verkauf gegen Euro, Altbestand | Außerhalb von § 27b, nach Ablauf der einjährigen Spekulationsfrist nicht steuerpflichtig |
| Staking, Airdrop, Hardfork | Zugang mit Anschaffungskosten null |
| Lending, Mining | Laufende Einkünfte zum Wert bei Zufluss |
| Unentgeltliche Übergabe | Posten geht mit Kaufdatum und Kosten an die andere Person |

- **Gleitender Durchschnittspreis:** Innerhalb des Neubestands gilt je Coin und Wallet der Durchschnittspreis, für Verkäufe ab 2023 (§ 2 KryptowährungsVO). Eine Auswahl einzelner Posten im selben Wallet ändert dort nur die Herkunft, nicht die Steuer. Die Oberfläche sagt das an Ort und Stelle.
- **Alt oder Neu:** Liegen beide im selben Wallet, darf die Person wählen, was zuerst verkauft oder übertragen wird; ohne Wahl gilt im Zweifel der ältere Posten (§ 3 KryptowährungsVO).
- **Kein Nachweis des Kaufdatums:** Der Posten gilt als Neubestand.
- Regeln und Kennzahlen hängen am Jahr, wie in der Buchhaltung. Gerechnet wird mit `decimal`, nie mit `double`.

## Zuordnen: Standard und Übersteuern

**Standardregel:** Neubestand zuerst, darin der älteste Posten. **Der Altbestand ist gesperrt:** Eine eigene Auswahl oder eine Planung darf ihn nur enthalten, wenn er ausdrücklich freigegeben wurde; das prüft der Server. Ausgenommen sind Vorgänge vor dem 01.03.2021 (damals gab es nur Altbestand) und Transfers zwischen Wallets derselben Person.

Ist ein erfasster Verkauf größer als der Neubestand, sind die Coins schon weg. Dann rechnet die Standardregel den Rest aus dem Altbestand, und der Verkauf steht unter „Zu klären“, bis ihn jemand bestätigt oder anders zuordnet (ab 5 €). Bei Tauschen und Zahlungen erscheint nur ein Hinweis.

**Übersteuern:** Bei jedem Abgang lässt sich je Posten eine Menge eintragen. Die Anwendung zeigt sofort Topf, Anschaffungskosten und Steuer. Gespeichert werden Zuordnung, Zeitpunkt und Begründung; das ist der Beleg für das Wahlrecht. Eine geänderte Zuordnung rechnet alle späteren Vorgänge neu. Jahre, die einer Erklärung zugrunde liegen, werden festgeschrieben und nicht mehr verändert (kommt mit Paket 5).

- Entscheidungen werden nur angefügt; es gilt die letzte. Auch das Aufheben ist ein Eintrag, der Verlauf bleibt vollständig.
- Ein Posten heißt nach seinem ganzen Weg (`Weg.Kennung`). Eine gespeicherte Auswahl meint dadurch nie andere Coins. Gibt es den Weg nach einer früheren Änderung nicht mehr, meldet „Zu klären“ das, und die Standardregel ergänzt den Rest.
- Im Neubestand gilt ab 2023 der Durchschnittspreis je Wallet. Andere Coins daraus ändern dann nur die Herkunft, nicht die Steuer; die Seite sagt das dazu.

**Eine ganze Börse auf einmal:** Zu jeder Herkunft gibt es „Alles von …“. Damit lässt sich zum Beispiel festlegen, dass genau die Coins von einer bestimmten Börse weitergehen. Unter „Vorgänge“ zeigt eine Marke, wo man wählen kann, und ein Filter zeigt nur diese.

**Verkauf planen:** Dieselbe Auswahl vor dem Verkauf, ohne etwas zu buchen. Das Ergebnis lässt sich merken. Kommt später ein passender Verkauf dazu, schlägt die Anwendung dort genau diese Coins vor; übernommen werden sie erst nach Bestätigung.

## Sonderfälle

- **Vorgang ausblenden:** Ein Hin- und Rücktausch, der wirtschaftlich nichts geändert hat, lässt sich als „technischer Fehltausch“ einstufen. Er verschwindet aus Bestand, Weg und Listen, und die Posten behalten ihren Topf. Im Nachweis steht dazu ein Hinweis, sobald verkaufte Coins davon betroffen sind. Die Einstufung ist eine Rechtsansicht der Person; der Nachweis legt sie offen.
- **Zwei Personen:** Jedes Wallet gehört einer Person. Bestand, Ergebnis und Nachweis gibt es je Person. Eine Übergabe hat ein Datum, einen Grund (Schenkung, Treuhand) und auf Wunsch eine Bestätigung zum Unterschreiben.
- **Verbleib unbekannt:** Coins, die an eine nicht mehr zugängliche Börse gingen, werden als Abgang ohne Nachweis ausgebucht. Ein Verlust wird dafür nicht angesetzt.
- **Kleinbeträge:** Zahlungen mit Coins werden gerechnet, erzeugen aber keine Aufgaben. In einem Jahr mit einer Erklärung gehören sie in die Jahressumme und stehen dort als eigene Zeile.

## Seiten

1. **Bestand** – je Person zwei Töpfe mit Wert, Anschaffungskosten und möglicher Steuer; darunter die Bestände, wahlweise nach Coin oder nach Börse/Wallet gruppiert.
2. **Herkunft** – der Weg eines Bestands als Flussbild vom Euro bis zum heutigen Wallet. Ein Klick auf einen Abschnitt öffnet die Buchungen dahinter.
3. **Vorgänge** – alle Käufe, Tausche, Überweisungen und Verkäufe mit ihrer Zuordnung. Was ein Wallet verlässt, heißt auf einen Blick „Überweisung“; darunter steht, wofür: eigenes Wallet, Übergabe, Einkauf, Geschenk, verloren oder Verbleib offen, Verbleib unbekannt. Für Bestand und Steuer zählt nur dieser Zweck. Die Suche findet Wörter aus dem Vermerk des Imports, Wallet und Coin.
4. **Verkauf planen** – Coin, Menge und Topf wählen, Steuer sehen, vormerken.
5. **Zu klären** – fehlende Gegenbuchungen, fehlende Kurse, unbekannter Verbleib. Offene Ein- und Ausgänge lassen sich hier einordnen, fehlende Kurse nachholen.
6. **Finanzamt** – je Person und Jahr das Ergebnis, die Kennzahlen und der Nachweis.
7. **Einlesen** – neue Bewegungen aus Dateien oder direkt von Binance, bitcoin.de und Bitpanda.
8. **Sicherung** – Abholen durch die NAS, Daten einspielen; nur für Administratoren.
9. **Mein Zugang** und **Zugänge** – Passwort, Passkeys, zweiter Faktor; wer sich anmelden darf.

### Link zur Blockchain

Hat ein Vorgang eine Transaktionsnummer, führt seine Seite mit einem Klick zur echten Überweisung im Blockexplorer. Dort sieht man, wie die Coins wirklich geflossen sind; Menge und Zeit aus den eigenen Daten stehen zum Vergleich daneben. Unter „Vorgänge“ zeigt ein Zeichen, wo es einen Link gibt, und ein Filter zeigt nur diese.

| Coin | Explorer |
|---|---|
| BTC | mempool.space |
| LTC | litecoinspace.org |
| ETH, USDT, USDC, BUSD | etherscan.io; liegt die Nummer in einem anderen Netz, nennt Etherscan es und verlinkt dorthin |
| BNB | blockscan.com, sucht in allen Netzen dieser Art |
| DASH | insight.dash.org |
| XRP | livenet.xrpl.org |
| IOTA | archive.explorer.iota.org, das Archiv der beiden alten Netze |

- Die Regel steht in `Blockexplorer`: feste Adressen, und die Nummer muss als Ganzes das Format des Coins haben. Interne Nummern einer Börse ergeben keinen Link.
- Haben Abgang und Zugang verschiedene Nummern, gibt es zwei Links und einen Hinweis: Bei einer direkten Überweisung wäre es dieselbe.
- Die Anwendung ruft den Explorer nie selbst ab. Erst wer klickt, zeigt ihm, welche Transaktion ihn interessiert.
- Die Adresse, an die eine Überweisung ging, kommt aus den Dateien und von Binance und hat einen eigenen Link. Passt sie nicht zum Format des Coins, steht sie ohne Link da. Wer eine alte Datei noch einmal einliest, ergänzt nur fehlende Adressen. Das Netz ist nicht gespeichert.
- Der Assistent bekommt weder Nummern noch Adressen.

### Das Flussbild

Das Flussbild ist das Herzstück der Oberfläche und bekommt eigene Zeit für Gestaltung. Es hat vier Einstiege:

- **Klick auf einen Bestand**, etwa ETH auf einem Ledger: In wie vielen Käufen kam er zusammen, lief etwas davon vorher über Bitcoin, über welche Wallets kam er her?
- **Klick auf einen Verkauf:** der Weg genau der verkauften Coins vom ersten Kauf bis zum Verkauf, mit Transfers dazwischen.
- **Klick auf einen anderen Vorgang**, etwa eine Überweisung: Das Bild läuft über ihn hinaus weiter, bis die Coins heute liegen oder verkauft, bezahlt oder verloren wurden (`Weg.DurchVorgang`). Der Vorgang selbst ist hervorgehoben.
- **Hinein und heraus** bei einer Börse oder einem Wallet, auch wenn dort heute nichts mehr liegt: der ganze Weg aller Coins, die je dort waren (`Weg.DurchWallet`). Coins, die nach einem Umweg ein zweites Mal kamen, ergeben trotzdem nur einen Faden. Darüber steht, was hineinging und was herauskam (`Walletauskunft`); beide Seiten gehen immer auf. Darunter stehen Käufe und Verkäufe genau dieser Coins in Euro, auch wenn sie woanders stattfanden.

Gezeigt wird immer nur der Anteil, der zu diesem Bestand oder Verkauf gehört, nicht der ganze Kauf. Der Rechenkern liefert das fertig (`Weg.ZumBestand`, `Weg.ZumVorgang`): Blöcke, Flüsse dazwischen und die Anfänge mit den eingesetzten Euro. Viele kleine Teilausführungen derselben Order fasst die Oberfläche zu einem Block zusammen, der sich aufklappen lässt.

## Was das Finanzamt bekommt

- **Formular E 1kv** (Beilage zur Einkommensteuererklärung E 1), Einkünfte aus Kryptowährungen:

  | | mit KESt-Abzug | ohne KESt-Abzug |
  |---|---|---|
  | Laufende Einkünfte | 171 | 172 |
  | Gewinne | 173 | 174 |
  | Verluste | 175 | 176 |

- **Nachweis zum Aufheben und Vorlegen auf Verlangen**, als Excel und PDF: Übersicht mit Kennzahlen; jeder Verkauf mit Erlös, Anschaffungskosten und Gewinn; Herkunft der verkauften Coins bis zum Eurokauf; Zuordnung und Wahlrecht; Bestände zu Jahresbeginn und Jahresende; verwendete Kurse mit Quelle; Hinweise zu Einstufungen. In der Excel-Datei rechnet das Blatt „Übersicht“ die Kennzahlen aus den einzelnen Zeilen nach.
- **Einschätzung je Jahr:** Kapitaleinkünfte sind erst einzutragen, wenn alle zusammen über 22 € liegen, also auch mit Zinsen und Dividenden, die der Cryptotracker nicht kennt. Gewinne aus Verkäufen innerhalb eines Jahres (§ 31 EStG) sind bis 440 € im Jahr steuerfrei. Verluste lassen sich nicht in spätere Jahre mitnehmen und nicht mit Sparzinsen ausgleichen. Vor 2022 gab es die Kennzahlen nicht; der Nachweis lässt sie dort weg.
- **Steuerdaten für eine Börse mit KESt-Abzug:** Kaufdatum oder Kaufzeitraum, Anschaffungskosten und ob getauscht wurde (§ 1 KryptowährungsVO). Sie müssen spätestens unmittelbar vor dem Verkauf dort sein; ihre Reihung gilt dann auch für die Veranlagung.

### Ein Jahr festschreiben

- Beim Festschreiben entstehen Excel und PDF. Sie werden abgelegt und danach nie mehr geändert; heruntergeladen wird immer genau diese Datei. Zu jeder Datei ist ihr SHA-256 gespeichert. Stimmt er nicht mehr, gibt die Anwendung sie nicht heraus.
- Danach lehnt der Server jede Zuordnung ab, die in dem Jahr liegt oder an ihm etwas ändern würde, auch eine frühere. Spätere Vorgänge bleiben frei.
- Nicht festschreiben lassen sich das laufende Jahr und ein Jahr, in dem ein nötiger Tageskurs fehlt.
- Ein altes Jahr, das zu erklären wäre, lässt sich als **verjährt** vermerken, frühestens fünf Jahre nach seinem Ende. Es gilt dann nicht mehr als offene Aufgabe. Die Beträge bleiben gleich, der Vermerk lässt sich zurücknehmen. Ob es wirklich verjährt ist, entscheidet die Person.
- Zum Berichtigen lässt sich ein Jahr mit einem Grund wieder öffnen. Die alte Fassung bleibt erhalten; das nächste Festschreiben ergibt die nächste Fassung.
- Kommen nachträglich Daten dazu, die das Jahr verändern, bleibt die Fassung gültig und die Seite meldet die Abweichung. Erkannt wird das an einer Prüfsumme über das Ergebnis und alle Bewegungen der Person bis zum Jahresende.

## Buchhaltung

Die Buchhaltung kennt heute nur die Arbeitnehmerveranlagung (L 1). Ein Verkauf mit steuerpflichtigem Gewinn verlangt die Einkommensteuererklärung (E 1 mit E 1kv). Der Cryptotracker liefert dafür ein festgeschriebenes Jahresergebnis als Datei: Person, Jahr, sechs Kennzahlen, Prüfsumme und die Prüfsummen der Nachweise. Aufbau und Regeln stehen in [BUCHHALTUNG.md](BUCHHALTUNG.md). Die Buchhaltung übernimmt es erst, wenn es dort die E 1 gibt; bis dahin genügt der Export. Einzelne Vorgänge verlassen den Cryptotracker nicht.

## Technik

- .NET-API und React (Vite, TanStack Query und Router, Tailwind) mit den Bausteinen und Farben der Buchhaltung. Die Blazor-Oberfläche entfällt am Ende.
- Schichten: `Domain` (Posten, Zuordnung, Steuerregeln; ohne Datenbank), `Application`, `Infrastructure`, `Api`, `Web`.
- Neue Bewegungen kommen über „Einlesen“ dazu, siehe unten; die Importe der alten Oberfläche bleiben dort unverändert. Rohdaten der Importe werden nie verändert; Posten und Wege entstehen daraus und lassen sich jederzeit neu berechnen.
- **Anmeldung** wie in der Buchhaltung: Passwort und Authenticator-App oder Passkey, Link zum Zurücksetzen per E-Mail, Wiederherstellungscodes. Selbst registrieren kann sich niemand; ein Administrator legt Zugänge an. Wer einen Zugang hat, sieht alle Daten.
- Jeder Endpunkt verlangt eine Sitzung mit zweitem Faktor, ohne dass man etwas dazuschreibt; Ausnahmen stehen ausdrücklich an der Aktion. Ändernde Anfragen brauchen den Kopf `X-Cryptotracker`, damit keine fremde Webseite im selben Browser etwas speichern kann.
- **Betrieb in Azure** wie bei der Buchhaltung, siehe [AUSROLLEN.md](AUSROLLEN.md).

## Sicherung

Wie in der Buchhaltung: Die NAS holt jeden Tag einen vollständigen Abzug, dasselbe Abholprogramm in einem zweiten Container. Er ist verschlüsselt, bevor er die Anwendung verlässt, und nur mit dem privaten Schlüssel lesbar. Einrichten und Zurückspielen steht in [SICHERUNG.md](SICHERUNG.md).

## Daten und Betriebsarten

Alles liegt als benannte Dateien in der Datenbank (`core.Dateien`). Jedes Speichern legt eine neue Fassung an, mit Zeit und Person; ändern und löschen verhindert ein Trigger. So bleibt nachvollziehbar, wer wann was festgelegt hat. Speichern zwei gleichzeitig, bekommt der zweite einen Hinweis, und es geht nichts verloren.

| Datei | Inhalt |
|---|---|
| `daten.json`, `entscheidungen.json` | Übernommene Rohdaten und Entscheidungen; werden nie geändert |
| `importe.json`, `importe/` | Alles Eingelesene und die unveränderten Originale |
| `zuordnungen.json` | Eigene Zuordnungen, gemerkte Planungen, festgeschriebene und verjährte Jahre |
| `finanzamt/` | Festgeschriebene Nachweise |
| `kurse.json` | Tageskurse |

| Betriebsart (`App:Mode`) | Daten | Anmeldung |
|---|---|---|
| `Normal` | Datenbank | ja |
| `Demo` | erfunden, nur im Speicher | nein, nur auf dem eigenen Rechner |
| `Lokal` | ein Ordner, etwa eine zurückgespielte Sicherung | nein, nur auf dem eigenen Rechner |

Zum Entwickeln einmal bauen und dann eines der drei Profile starten:

```powershell
npm --prefix src/CryptoTracker.Web ci
npm --prefix src/CryptoTracker.Web run build
dotnet run --project src/CryptoTracker.DbMigrator -- --connection "Server=(localdb)\MSSQLLocalDB;Database=Cryptotracker_Dev;Integrated Security=true;TrustServerCertificate=true"
dotnet run --project src/CryptoTracker.Api --launch-profile datenbank
```

`datenbank` läuft auf Port 5392 (E-Mails stehen im Protokoll), `beispiel` auf 5391 mit erfundenen Daten, `lokal` auf 5390 mit dem Ordner `.lokal`; nur aus `beispiel` dürfen Bilder in dieses Repository. `starten.cmd` baut den aktuellen Stand und öffnet ihn mit dem Ordner `.lokal`.

- `Application` bereitet das Ergebnis des Fachkerns für die Seiten auf, `Infrastructure` liest Dateien und Kurse, `Api` liefert beides aus. Die Oberfläche rechnet keine Beträge.
- Aktuelle Kurse kommen immer für alle Coins auf einmal, damit niemand erfährt, welche im Bestand sind. Was Binance nicht handelt, ergänzt eine feste Liste von CoinGecko (`ErgaenzteKurse`); auch sie wird immer ganz abgefragt. Für Steuerbeträge zählen diese Kurse nicht.
- **Flussbild:** Jeder Faden sind dieselben Coins vom ersten Kauf bis zum Ziel, so breit wie die eingesetzten Euro und in der Farbe des Coins, in dem sie gerade stecken. Stehen mehr als sechs Kästen übereinander, werden gleichartige je Tag, je Monat und zuletzt ganz zusammengefasst. Wege unter einem halben Prozent sind ausgeblendet und lassen sich einblenden.
- **Zu klären** nennt nur, woran heute mindestens 5 € hängen. Der Rest steht zugeklappt darunter.
- **Offene Wege** (`OffeneWege`) sind die Stellen, an denen der Weg von Coins abreißt: Etwas liegt in einem Wallet, von dem es keine Liste gibt, oder es ging mehr weg, als da war. Die Person verbindet mit einem Wallet, sagt, dass es weg ist, oder bestätigt, dass es noch dort liegt. Von selbst geschieht nichts.

## Einlesen

- **Dateien** erkennt die Anwendung an ihren Spalten: Binance (Handel, Convert, Ein- und Auszahlungen, Kontoauszug), bitcoin.de (Kontoauszug je Coin), Bitpanda, Ledger Live und eine eigene Tabelle. Lässt sich eine Zeile nicht lesen, wird aus der Datei nichts übernommen.
- **Direkt von der Börse** (Binance, bitcoin.de, Bitpanda) geht es mit einem Schlüssel, der nur lesen darf. Darf er mehr, wird er abgelehnt. Es gibt nur lesende Abfragen; der geheime Teil liegt im Key Vault (am eigenen Rechner mit der Windows-Anmeldung verschlüsselt) und wird weder angezeigt noch mitgesichert. Der Kontostand laut Börse steht in der Vorschau neben dem berechneten Bestand.
- **Vorschau zuerst:** Jede Zeile ist neu, schon da, ausgelassen oder zu prüfen. Gespeichert wird nur, was angehakt ist; Unsicheres ist nicht vorgewählt.
- **Doppeltes** erkennt der Abgleich am Hash der Überweisung oder an Coin, Menge und Zeit. Jede vorhandene Zeile zählt nur einmal: Zwei gleiche Käufe bleiben zwei. Teilausführungen und ihre Summe gelten als dasselbe.
- **Selbst eintragen** lässt sich eine einzelne Bewegung, für die es keine Liste gibt, etwa weil die Börse nicht mehr besteht. Sie zählt wie ein eigener Import.
- **Ein nur genanntes Wallet** auf der anderen Seite einer Überweisung lässt sich ändern, und was als verloren galt, doch noch mit einem eigenen Wallet verbinden. Was durch zwei Listen belegt ist, bleibt.
- **Zurücknehmen** lässt sich jeder Import als Ganzes. Beides, Einlesen und Zurücknehmen, wird abgelehnt, wenn es ein festgeschriebenes Jahr ändern würde.
- Zugänge ordnet nur ein eindeutiger Text der Börse von selbst ein (Staking, Airdrop, Zinsen). Alles andere kommt nach „Zu klären“.
- Nach außen gehen beim Nachholen von Tageskursen nur Coin und Datum. Vor 2020 hat Binance keinen Eurokurs; dann kommt der Dollarkurs dazu, den die Europäische Zentralbank für diesen Tag (oder den letzten Werktag davor) nennt.
- **Kurse braucht auch ein Tausch vor März 2021:** Er war ein Verkauf und innerhalb eines Jahres ein Spekulationsgeschäft.
- **Berichtigen** lässt sich die abgegebene Menge eines Tauschs oder Verkaufs, wenn die Liste mehr nennt, als da war (`PUT /api/import/berichtigung/{vorgangId}`). Die Zeile selbst bleibt unverändert; am Vorgang steht, was in der Liste stand und warum es anders zählt. Ohne Menge gilt wieder die Liste.
- **Notierte Fragen** unter „Zu klären“ lassen sich abhaken und wieder öffnen.

Besonderheiten beim direkten Abruf: bitcoin.de gibt Bewegungen nur für begrenzte Zeit zurück und die von heute meist erst morgen; reicht der Abruf nicht so weit wie gewünscht, sagt es die Vorschau. Bei Bitpanda gibt es nur einen Schlüssel, er gilt höchstens ein Jahr. Aktien und Metalle von Bitpanda werden ausgelassen. Beide Anbindungen sind nach der Beschreibung der Börsen gebaut und noch nicht mit einem echten Konto geprüft.

Offen bei Binance: P2P-Käufe, Futures, Margin und Handelspaare, die Binance nicht mehr führt, werden nicht geholt. Ein Umtausch zwischen ETH und BETH über das Staking von Binance fehlt beim direkten Abruf; im Kontoauszug steht er.

**Was ist schon eingelesen?** Beim Speichern lässt sich angeben, dass aus einem Zeitraum damit alles da ist. Die Seite zeigt je Wallet alle Monate seit dem ersten Eintrag: vollständig laut Angabe, Einträge ohne Angabe oder gar nichts. Vollständig ist ein Zeitraum nur, wenn es jemand angegeben hat; aus den Einträgen allein lässt sich das nicht erkennen. Angaben sind wieder entfernbar. Ein Wallet ohne Export (zum Beispiel ein Ledger) lässt sich ausnehmen.

**Geprüfter Stand.** Je Wallet lässt sich festhalten, was an einem Tag wirklich da war (`Standdienst`, gespeichert im Importbuch und damit in der Sicherung). Verglichen wird mit dem Bestand, den die Anwendung für diesen Tag rechnet; ein Stand vom selben Tag gilt bis zu dem Moment, in dem er eingetragen wurde. Am Bestand ändert ein geprüfter Stand nichts.

- Eingetragen wird von Hand oder aus Bildschirmfotos. Bilder liest das Sprachmodell des Assistenten aus (`Bildleser`); das Ergebnis füllt nur die Felder, gespeichert wird erst nach dem Kontrollieren. Die Bilder werden weder gespeichert noch protokolliert.
- Bei einer Börse mit direktem Abruf hält jeder Abruf den Kontostand fest, auch wenn es keine neuen Zeilen gibt. Ein zweiter Abruf am selben Tag ersetzt den ersten.
- Coins ohne Angabe gelten als nicht nachgesehen, nicht als Abweichung. Nur bei einem direkt abgerufenen Stand heißt fehlend null.
- Anzeigen schneiden hintere Stellen ab. Das gilt als gleich, solange der Rest unter einem Hunderttausendstel der Menge liegt.

## Assistent

Beantwortet Fragen zu den eigenen Daten, prüft auf Unstimmigkeiten und erklärt steuerliche Möglichkeiten. Er ersetzt keine Steuerberatung und gibt keine Empfehlung, was man kaufen oder verkaufen soll.

- **Er liest nur.** Das Sprachmodell hat acht Werkzeuge (`Assistentwerkzeuge`), und keines ändert etwas. Zahlen und Steuern rechnet immer der Fachkern. Auffälligkeiten sucht `Plausibilitaet` mit festen Regeln; das Modell erklärt die Funde.
- **Was hinausgeht:** die Frage und die Ergebnisse der Werkzeuge mit Vornamen, Walletnamen, Coins, Mengen, Beträgen und Daten. Transaktionsnummern, Adressen, Notizen, E-Mail-Adressen und Schlüssel gibt kein Werkzeug heraus; ein Test prüft das. Fragen und Antworten kommen nie ins Protokoll.
- **Modell:** `gpt-6.2-sol` in Azure Foundry, Data Zone EU, angemeldet mit der Identität der Anwendung. Beim Dienst wird kein Gespräch gespeichert (`store: false`).
- **Kosten:** nur je Frage. Die Anwendung rechnet nach Listenpreis mit und hört beim Monatslimit auf (`Assistent:Kosten`, Vorgabe 10 €).
- **Gespräche** sieht nur, wer sie begonnen hat. Sie lassen sich löschen und stehen nicht in der Sicherung.
- Ohne `Assistent:Endpoint` ist er abgeschaltet und sagt das. Mit Beispieldaten antwortet ein festes Beispiel, nach außen geht nichts.

## Datenübernahme

Die Datenbank bleibt, neue Tabellen kommen dazu. Zu bereinigen ist:

1. **Uhrzeiten:** Eine Börse liefert Ortszeit, gespeichert ist sie als Weltzeit. Dadurch scheitert das automatische Verknüpfen von Ausgang und Eingang (Fenster heute: fünf Minuten, Menge exakt gleich).
2. **Gegenbuchungen:** Neu verknüpft wird über Transaktionskennung, Nettomenge mit Toleranz und Zeitfenster. Was unsicher ist, kommt nach „Zu klären“.
3. **Gebühren:** Je Import prüfen, ob die Menge vor oder nach der Gebühr steht.
4. **Arten von Zugängen:** Airdrop, Staking und Umstellung eines Coins aus dem Text des Imports ableiten statt sie als Transfer zu führen.

Fertig ist die Übernahme, wenn jeder berechnete Bestand mit dem echten Kontostand übereinstimmt oder die Abweichung erklärt ist.

Werkzeug dafür ist `tools/CryptoTracker.Uebernahme` (`holen`, `kurse`, `rechnen`). Es liest die Datenbank nur und schreibt in den Ordner `.lokal`, den Git ignoriert. Dort liegen auch die Entscheidungen, die sich aus den Daten allein nicht ergeben. Der Bericht vergleicht jeden Bestand mit der Summe der Rohzeilen.

Die Netzwerkgebühr eines Transfers wird zuletzt entnommen: Geht Altbestand in ein eigenes Wallet, zahlt nach Möglichkeit der Neubestand die Gebühr, und das Ziel bleibt sortenrein.

## Arbeitspakete

| Paket | Ergebnis |
|---|---|
| 1 Fachkern | Posten, Zuordnung, Töpfe, Durchschnittspreis, Steuer; Tests mit erfundenen Fällen |
| 2 Datenübernahme | Bereinigte Vorgänge, Abgleich aller Bestände |
| 3 Neue Oberfläche | React-Grundgerüst, Bestand, Herkunft, Vorgänge, Zu klären |
| 4 Zuordnen | Übersteuern, Sperre des Altbestands, Verkauf planen |
| 5 Finanzamt | Jahresergebnis, Excel, PDF, Festschreiben |
| 6 Sicherung | Verschlüsselter Abzug, Abholen durch die NAS, Probe der Wiederherstellung |
| 7 Buchhaltung | Schnittstelle für das Jahresergebnis, sobald dort die E 1 entsteht |

Fertig sind die Pakete 1 bis 6. Von Paket 7 gibt es die Seite des Cryptotrackers; das Einlesen in der Buchhaltung wartet auf deren E 1. Offen aus der Liste für das Finanzamt sind die Steuerdaten für eine Börse mit KESt-Abzug. Die alte Oberfläche bleibt erreichbar, bis Paket 5 abgenommen ist.

## Mit einer Steuerberatung zu klären

- ob ein kurzer Hin- und Rücktausch in einen Staking-Token den Altbestand beendet,
- wie eine frühere Übergabe an Angehörige am besten festgehalten wird.

## Quellen (gelesen am 30.12.2026)

- [§ 27b EStG 1988](https://www.ris.bka.gv.at/NormDokument.wxe?Abfrage=Bundesnormen&Gesetzesnummer=10004570&Paragraf=27b)
- [Kryptowährungsverordnung, BGBl. II 455/2022](https://www.ris.bka.gv.at/Dokumente/BgblAuth/BGBLA_2022_II_455/BGBLA_2022_II_455.html)
- [BMF: Steuerliche Behandlung von Kryptowährungen](https://www.bmf.gv.at/themen/steuern/sparen-veranlagen/steuerliche-behandlung-von-kryptowaehrungen.html)
- [BMF: Rechtsanfragen zum Kapitalertragsteuerabzug auf Kryptowährungen](https://www.bmf.gv.at/rechtsnews/steuern-rechtsnews/aktuelle-infos-und-erlaesse/fachinformationen---ertragsteuern/fachinformationen---est-kst/rechtsanfragen-betreffend-kapitalertragsteuerabzug-auf-kryptowaehrungen.html)
- [Erläuterungen zum Formular E 1kv 2025](https://finanzonline.bmf.gv.at/help/E1/E%20001kv_Erl_2025.pdf)
