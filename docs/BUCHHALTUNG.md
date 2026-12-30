# Jahresergebnis für die Buchhaltung

Der Cryptotracker gibt ein festgeschriebenes Jahr als Datei heraus. Die Buchhaltung kann sie noch nicht einlesen: Dort gibt es bisher nur die Arbeitnehmerveranlagung (L 1). Die Einkommensteuererklärung (E 1 mit Beilage E 1kv) gehört zu ihrer Stufe 5, die noch nicht begonnen ist (Stand 30.12.2026). Bis dahin genügen Excel und PDF.

Es ist eine Datei und keine Verbindung, weil die Buchhaltung in Azure läuft und der Cryptotracker nur auf dem eigenen Rechner. Eine Person holt sie hier und lädt sie dort hoch.

## Abholen

```
GET http://localhost:5390/api/finanzamt/{Person}/{Jahr}/buchhaltung
```

| Antwort | Bedeutung |
|---|---|
| 200 | die gültige Fassung als `Krypto-Jahresergebnis 2024 Anna Fassung 1.json` |
| 409 | das Jahr ist nicht festgeschrieben oder wieder geöffnet; einen Entwurf gibt es nicht |
| 404 | für diese Person und dieses Jahr gibt es nichts |

In der Oberfläche fehlt der Knopf dazu, bis die Buchhaltung die Datei einlesen kann.

## Aufbau (Version 1)

Erfundene Werte:

```json
{
  "art": "cryptotracker-jahresergebnis",
  "version": 1,
  "person": "Anna",
  "jahr": 2024,
  "fassung": 1,
  "festgeschrieben": "2025-12-30T12:00:00+00:00",
  "kennzahlen": { "171": 0.00, "172": 0.00, "173": 0.00, "174": 20000.00, "175": 0.00, "176": 0.00 },
  "spekulation": 0.00,
  "einbehalteneSteuerFehlt": false,
  "pruefsumme": "…",
  "nachweise": [
    { "name": "Krypto-Nachweis 2024 Anna Fassung 1.pdf", "sha256": "…" },
    { "name": "Krypto-Nachweis 2024 Anna Fassung 1.xlsx", "sha256": "…" }
  ]
}
```

| Feld | Bedeutung |
|---|---|
| `kennzahlen` | des Formulars E 1kv, in Euro mit zwei Stellen. Verluste (175, 176) stehen ohne Minus. Vor 2022 `null`. |
| `spekulation` | Gewinn oder Verlust (mit Minus) nach § 31 EStG. Er gehört in die E 1 selbst, nicht in die E 1kv. |
| `einbehalteneSteuerFehlt` | `true`, wenn es Einkünfte mit KESt-Abzug gibt. Die einbehaltene Steuer (Kennzahl 899) kennt der Cryptotracker nicht; eine Person trägt sie nach. |
| `fassung` | ab 2 ist es eine Berichtigung der vorigen. |
| `pruefsumme` | über den Datenstand beim Festschreiben. Sie ändert sich, wenn sich an den Daten des Jahres etwas ändert, auch bei gleichem Ergebnis. |
| `nachweise` | Name und SHA-256 der festgeschriebenen Dateien. Sie sind nicht enthalten, weil einzelne Vorgänge den Cryptotracker nur verlassen, wenn eine Person sie selbst weitergibt. |

Wer ein Feld umbenennt oder seine Bedeutung ändert, erhöht `version`. Der Test `FuerBuchhaltung_LiefertGenauDasVereinbarteFormat` hält die Form fest.

## Was die Buchhaltung beim Einlesen beachten muss

- Nur `art` und `version` annehmen, die sie kennt.
- Den Mandanten wählt die Person beim Hochladen. `person` dient zum Vergleichen und Anzeigen, nicht zum Zuordnen.
- Die Datei ist ein Vorschlag; übernommen wird erst nach Bestätigung. Sie ist nicht unterschrieben: Die Prüfsummen erkennen eine falsche oder veränderte Nachweisdatei, nicht eine von Hand geänderte Übergabe.
- Eine neue Fassung ersetzt eine schon gemeldete nicht, sondern wird eine eigene Berichtigung.
- Die Freigrenze von 22 € und der Ausgleich mit Verlusten gelten für alle Kapitaleinkünfte zusammen, also auch für Zinsen und Dividenden. Das rechnet deshalb erst die Buchhaltung.
- Die Datei enthält einen Namen und Steuerdaten: nicht ins Repository, nicht ins Protokoll.
