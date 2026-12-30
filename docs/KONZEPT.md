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

**Verkauf planen:** Dieselbe Auswahl vor dem Verkauf, ohne etwas zu buchen. Das Ergebnis lässt sich merken. Kommt später ein passender Verkauf dazu, schlägt die Anwendung dort genau diese Coins vor; übernommen werden sie erst nach Bestätigung.

## Sonderfälle

- **Vorgang ausblenden:** Ein Hin- und Rücktausch, der wirtschaftlich nichts geändert hat, lässt sich als „technischer Fehltausch“ einstufen. Er verschwindet aus Bestand, Weg und Listen, und die Posten behalten ihren Topf. Im Nachweis steht dazu ein Hinweis, sobald verkaufte Coins davon betroffen sind. Die Einstufung ist eine Rechtsansicht der Person; der Nachweis legt sie offen.
- **Zwei Personen:** Jedes Wallet gehört einer Person. Bestand, Ergebnis und Nachweis gibt es je Person. Eine Übergabe hat ein Datum, einen Grund (Schenkung, Treuhand) und auf Wunsch eine Bestätigung zum Unterschreiben.
- **Verbleib unbekannt:** Coins, die an eine nicht mehr zugängliche Börse gingen, werden als Abgang ohne Nachweis ausgebucht. Ein Verlust wird dafür nicht angesetzt.
- **Kleinbeträge:** Zahlungen mit Coins werden gerechnet, erzeugen aber keine Aufgaben. In einem Jahr mit einer Erklärung gehören sie in die Jahressumme und stehen dort als eigene Zeile.

## Seiten

1. **Bestand** – je Person zwei Töpfe mit Wert, Anschaffungskosten und möglicher Steuer; darunter Coins und Wallets.
2. **Herkunft** – der Weg eines Bestands als Flussbild vom Euro bis zum heutigen Wallet. Ein Klick auf einen Abschnitt öffnet die Buchungen dahinter.
3. **Vorgänge** – alle Käufe, Tausche, Transfers und Verkäufe mit ihrer Zuordnung.
4. **Verkauf planen** – Coin, Menge und Topf wählen, Steuer sehen, vormerken.
5. **Zu klären** – fehlende Gegenbuchungen, fehlende Kurse, unbekannter Verbleib.
6. **Finanzamt** – je Person und Jahr das Ergebnis, die Kennzahlen und der Nachweis.
7. **Import und Sicherung.**

### Das Flussbild

Das Flussbild ist das Herzstück der Oberfläche und bekommt eigene Zeit für Gestaltung. Es hat zwei Einstiege:

- **Klick auf einen Bestand**, etwa ETH auf einem Ledger: In wie vielen Käufen kam er zusammen, lief etwas davon vorher über Bitcoin, über welche Wallets kam er her?
- **Klick auf einen Verkauf:** der Weg genau der verkauften Coins vom ersten Kauf bis zum Verkauf, mit Transfers dazwischen.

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
- Zum Berichtigen lässt sich ein Jahr mit einem Grund wieder öffnen. Die alte Fassung bleibt erhalten; das nächste Festschreiben ergibt die nächste Fassung.
- Kommen nachträglich Daten dazu, die das Jahr verändern, bleibt die Fassung gültig und die Seite meldet die Abweichung. Erkannt wird das an einer Prüfsumme über das Ergebnis und alle Bewegungen der Person bis zum Jahresende.

## Buchhaltung

Die Buchhaltung kennt heute nur die Arbeitnehmerveranlagung (L 1). Ein Verkauf mit steuerpflichtigem Gewinn verlangt die Einkommensteuererklärung (E 1 mit E 1kv). Der Cryptotracker liefert dafür ein festgeschriebenes Jahresergebnis als Datei: Person, Jahr, sechs Kennzahlen, Prüfsumme und die Prüfsummen der Nachweise. Aufbau und Regeln stehen in [BUCHHALTUNG.md](BUCHHALTUNG.md). Die Buchhaltung übernimmt es erst, wenn es dort die E 1 gibt; bis dahin genügt der Export. Einzelne Vorgänge verlassen den Cryptotracker nicht.

## Technik

- .NET-API und React (Vite, TanStack Query und Router, Tailwind) mit den Bausteinen und Farben der Buchhaltung. Die Blazor-Oberfläche entfällt am Ende.
- Schichten: `Domain` (Posten, Zuordnung, Steuerregeln; ohne Datenbank), `Application`, `Infrastructure`, `Api`, `Web`.
- Die bestehenden Importe bleiben. Rohdaten der Importe werden nie verändert; Posten und Wege entstehen daraus und lassen sich jederzeit neu berechnen.
- Anmeldung bleibt die vorgeschaltete Microsoft-Anmeldung von Azure App Service. Ausgenommen ist nur der Abruf der Sicherung mit eigenem Zugangsschlüssel.

## Sicherung

Wie in der Buchhaltung: Die NAS holt jeden Tag einen vollständigen Abzug, dasselbe Abholprogramm in einem zweiten Container. Er ist verschlüsselt, bevor er den Rechner verlässt, und nur mit dem privaten Schlüssel lesbar. Einrichten, Zurückspielen und was dabei im Heimnetz offen ist, steht in [SICHERUNG.md](SICHERUNG.md).

## Die neue Oberfläche

Läuft bis zur Abnahme nur auf dem eigenen Rechner, neben der alten Oberfläche. Sie liest den Ordner `.lokal` und schreibt dort nur `zuordnungen.json` (eigene Zuordnungen, gemerkte Planungen, festgeschriebene Jahre) und den Ordner `finanzamt/` mit den festgeschriebenen Nachweisen. Beides lässt sich nicht neu erzeugen. Der Zugang der NAS steht in `sicherung.json`. Alles andere in dem Ordner gehört zur [Sicherung](SICHERUNG.md). Im Profil `beispiel` bleibt alles nur im Speicher.

```powershell
npm --prefix src/CryptoTracker.Web ci
npm --prefix src/CryptoTracker.Web run build
dotnet run --project src/CryptoTracker.Api --launch-profile lokal
```

Danach ist sie unter `http://localhost:5390` erreichbar. Das Profil `beispiel` zeigt auf Port 5391 erfundene Daten; nur daraus dürfen Bilder in dieses Repository.

- `Application` bereitet das Ergebnis des Fachkerns für die Seiten auf, `Infrastructure` liest Dateien und Kurse, `Api` liefert beides aus. Die Oberfläche rechnet keine Beträge.
- Aktuelle Kurse kommen immer für alle Coins auf einmal, damit niemand erfährt, welche im Bestand sind.
- **Flussbild:** Jeder Faden sind dieselben Coins vom ersten Kauf bis zum Ziel, so breit wie die eingesetzten Euro und in der Farbe des Coins, in dem sie gerade stecken. Stehen mehr als sechs Kästen übereinander, werden gleichartige je Tag, je Monat und zuletzt ganz zusammengefasst. Wege unter einem halben Prozent sind ausgeblendet und lassen sich einblenden.
- **Zu klären** nennt nur, woran heute mindestens 5 € hängen. Der Rest steht zugeklappt darunter.
- Eine Anmeldung gibt es noch nicht. Die Schnittstelle antwortet deshalb nur unter `localhost` und darf so nicht ins Netz. Im Heimnetz erreichbar ist nur der eigene, kleine Server für die Sicherung. Ändernde Anfragen brauchen den Kopf `X-Cryptotracker`, damit keine fremde Webseite im selben Browser etwas speichern kann.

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

Fertig sind die Pakete 1 bis 6. Von Paket 7 gibt es die Seite des Cryptotrackers; das Einlesen in der Buchhaltung wartet auf deren E 1. Offen aus der Liste für das Finanzamt sind die Steuerdaten für eine Börse mit KESt-Abzug und Tageskurse vor 2020: Binance hat dafür keinen Eurokurs. Die alte Oberfläche bleibt erreichbar, bis Paket 5 abgenommen ist.

## Mit einer Steuerberatung zu klären

- ob ein kurzer Hin- und Rücktausch in einen Staking-Token den Altbestand beendet,
- wie eine frühere Übergabe an Angehörige am besten festgehalten wird.

## Quellen (gelesen am 30.12.2026)

- [§ 27b EStG 1988](https://www.ris.bka.gv.at/NormDokument.wxe?Abfrage=Bundesnormen&Gesetzesnummer=10004570&Paragraf=27b)
- [Kryptowährungsverordnung, BGBl. II 455/2022](https://www.ris.bka.gv.at/Dokumente/BgblAuth/BGBLA_2022_II_455/BGBLA_2022_II_455.html)
- [BMF: Steuerliche Behandlung von Kryptowährungen](https://www.bmf.gv.at/themen/steuern/sparen-veranlagen/steuerliche-behandlung-von-kryptowaehrungen.html)
- [BMF: Rechtsanfragen zum Kapitalertragsteuerabzug auf Kryptowährungen](https://www.bmf.gv.at/rechtsnews/steuern-rechtsnews/aktuelle-infos-und-erlaesse/fachinformationen---ertragsteuern/fachinformationen---est-kst/rechtsanfragen-betreffend-kapitalertragsteuerabzug-auf-kryptowaehrungen.html)
- [Erläuterungen zum Formular E 1kv 2025](https://finanzonline.bmf.gv.at/help/E1/E%20001kv_Erl_2025.pdf)
