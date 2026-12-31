# Sicherung auf die NAS

Die Daten liegen in der Datenbank in Azure. Die NAS holt davon jeden Tag eine verschlüsselte Sicherung, genau wie bei der Buchhaltung.

## So funktioniert es

- **Verschlüsselt wird in der Anwendung**, bevor etwas hinausgeht. Sie kennt nur den öffentlichen Schlüssel. Lesen kann eine Sicherung nur, wer die Datei mit dem privaten Schlüssel hat; weder die Anwendung noch die NAS hat sie.
- **Die NAS holt ab** über `https`, die Anwendung schickt nichts. Sie meldet sich mit einem Zugangsschlüssel an, von dem die Anwendung nur den Hash behält. Er öffnet nur `/api/backup/plan`, `/database` und `/completed`. Am Router muss nichts geöffnet werden.
- **Eine Sicherung ist ein einziges Paket** mit allen Dateien in ihrer gültigen Fassung: Rohdaten, Entscheidungen, Kurse, Zuordnungen, eingelesene Originale, festgeschriebene Jahre und ihre Nachweise. Auf der NAS sind auch keine Dateinamen lesbar, in denen Personen vorkommen.
- **Nicht dabei** ist, was man neu anlegt: Zugänge und Passwörter, der Zugang der NAS und die Leseschlüssel für die Börsen. Auch ältere Fassungen derselben Datei bleiben nur in der Datenbank.

Das Abholprogramm und das Dateiformat sind die der Buchhaltung; dort steht auch die Beschreibung im Einzelnen. Hier läuft es als zweiter Container mit eigenem Ordner und eigenem Schlüssel. Aufgehoben werden die letzten 30 Tage, 12 Monate und jedes Jahr. Gezählt wird nur, wovon es eine Sicherung gibt.

```
sets/2026-11-29T19-00-00Z/     eine Sicherung: database.hbk, manifest.json, SHA256SUMS
incoming/                      nur während gerade abgeholt wird
```

## Einrichten

In der Anwendung ganz unten auf **Sicherung**. Das sehen nur Administratoren.

1. **Schlüssel erzeugen.** Die Datei `cryptotracker-sicherung-….privat.pem` an zwei Orten ablegen, zum Beispiel im Passwortmanager und auf einem USB-Stick. Nicht auf der NAS, nicht im Repository. **Ohne sie ist jede Sicherung wertlos.**
2. **Zugang anlegen.** Heraus kommt `cryptotracker-nas.zip` mit `docker-compose.yml` und `token`, fertig ausgefüllt.
3. **Auf der NAS** die Ordner `/volume1/docker/ct-backup` und `/volume2/Storage/Sicherungen/Cryptotracker` anlegen, die beiden Dateien in den ersten legen und die ZIP-Datei am Rechner löschen. Dann starten:

   ```bash
   cd /volume1/docker/ct-backup
   chmod 600 token
   docker-compose up -d
   docker logs ct-backup
   ```

   Die Dateien müssen vor dem ersten Start da sein, sonst legt Docker an ihrer Stelle Ordner an. Die Zahlen bei `user:` sind Benutzer und Gruppe der NAS (`id` zeigt sie); diesem Benutzer müssen `token` und der Ablageordner gehören. `docker` liegt unter `/usr/local/bin`.

Danach steht in der Anwendung „Alles gesichert“. Zuletzt einmal die [Wiederherstellung proben](#wiederherstellen).

Abgeholt wird um 20 Uhr (`HB_TIME`). Klappt es nicht, versucht es die NAS alle 30 Minuten wieder.

## Wenn etwas nicht stimmt

Die Anwendung warnt oben auf jeder Seite, wenn seit einer Änderung 36 Stunden vergangen sind, ohne dass gesichert wurde, und in jedem Fall nach 7 Tagen.

| Im Protokoll oder in der Anwendung | Was tun |
|---|---|
| keine Verbindung | Ist die Anwendung erreichbar? Stimmt die Adresse in `docker-compose.yml`? |
| Adresse der Anwendung geändert | Zugang neu anlegen: Die neuen Dateien müssen auf die NAS, danach `docker-compose up -d --force-recreate`. |
| Zugangsschlüssel abgelehnt | Der Zugang wurde gesperrt oder neu angelegt, wie oben. |
| Schlüsseldatei verloren | Sofort einen neuen Schlüssel erzeugen. Die alten Sicherungen bleiben unlesbar. |
| NAS gestohlen | „Zugang sperren“. Die Sicherungen darauf sind ohne Schlüsseldatei nicht lesbar. |

## Wiederherstellen

Das Werkzeug braucht nur dieses Repository, die Schlüsseldatei und den Ordner auf der NAS. Es schreibt ausschließlich in einen neuen oder leeren Ordner, und erst, wenn alles entschlüsselt und geprüft ist.

Alle Sicherungen auflisten und prüfen, dafür braucht es keinen Schlüssel:

```powershell
dotnet run --project tools/CryptoTracker.Sicherung -- pruefen "\\<NAS>\Storage\Sicherungen\Cryptotracker"
```

Die neueste zurückspielen (mit einem Namen aus der Liste am Ende eine ältere):

```powershell
dotnet run --project tools/CryptoTracker.Sicherung -- wiederherstellen "\\<NAS>\Storage\Sicherungen\Cryptotracker" "<Schlüsseldatei>" "D:\Probe"
```

Danach rechnet es jedes Jahr jeder Person neu und vergleicht mit dem, was beim Sichern herauskam. Bei den festgeschriebenen Jahren prüft es, ob Excel und PDF noch genau die Dateien von damals sind. „… von … Jahren gleich“ mit derselben Zahl heißt: alles da.

Ansehen, ohne die laufende Anwendung zu berühren:

```powershell
dotnet run --project src/CryptoTracker.Api --launch-profile lokal -- --Daten:Ordner=D:\Probe --urls=http://localhost:5392
```

**Im Ernstfall** in einen neuen Ordner zurückspielen und ihn in eine leere Anwendung [einspielen](#daten-einspielen). **Nach einer Probe** den Probeordner löschen: Er enthält alles unverschlüsselt.

Einmal im Jahr proben, am besten nach dem Festschreiben.

## Daten einspielen

Für den Umzug vom eigenen Rechner und für den Ernstfall. Das geht nur, solange die Anwendung noch keine Daten hat; Bestehendes überschreibt sie nie.

1. Den Ordner packen. Das Werkzeug rechnet dabei jedes Jahr nach:

   ```powershell
   dotnet run --project tools/CryptoTracker.Sicherung -- packen .lokal "<Ordner>\cryptotracker.zip"
   ```

   Nicht auf den Desktop oder in einen Ordner legen, den OneDrive abgleicht.

2. In der Anwendung unter **Sicherung** bei „Daten einspielen“ auswählen. Sie rechnet noch einmal nach und übernimmt alles oder nichts.
3. Die ZIP-Datei löschen, auch aus dem Papierkorb: **Sie ist nicht verschlüsselt.**
4. Sicherung und Leseschlüssel der Börsen neu einrichten.

## Für Entwickler

- `Verschluesselung` (Format HBK1), `Sicherungspaket` (Inhalt), `Wiederherstellung` in `Infrastructure`; `Sicherungsregel` in `Application`; `Sicherungsdienst`, `Abholzugang` und `AbholController` in `Api`.
- Der Zugangsschlüssel gilt nur für Aktionen mit `AuthPolicies.Backup`. Alles andere verlangt eine Anmeldung mit zweitem Faktor.
- Eine neue Datei in der Datenablage gehört ohne Zutun zur Sicherung. Einstellungen (`core.Einstellungen`) gehören nicht dazu.
