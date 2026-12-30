# Sicherung auf die NAS

Alle Daten der neuen Anwendung liegen in einem Ordner auf dem eigenen Rechner (`.lokal`). Die NAS holt davon jeden Tag eine verschlüsselte Sicherung.

## So funktioniert es

- **Verschlüsselt wird am Rechner**, bevor etwas hinausgeht. Die Anwendung kennt nur den öffentlichen Schlüssel. Lesen kann eine Sicherung nur, wer die Datei mit dem privaten Schlüssel hat; weder die Anwendung noch die NAS hat sie.
- **Die NAS holt ab**, die Anwendung schickt nichts. Sie meldet sich mit einem Zugangsschlüssel an, von dem die Anwendung nur den Hash behält.
- **Eine Sicherung ist ein einziges Paket** mit allen Dateien aus `.lokal`: Rohdaten, Entscheidungen, Kurse, Zuordnungen, festgeschriebene Jahre und ihre Nachweise. Auf der NAS sind auch keine Dateinamen lesbar, in denen Personen vorkommen.
- **Nicht dabei** ist nur `sicherung.json`, der Zugang der NAS zu diesem Rechner. Auf einem neuen Rechner legt man ihn neu an.

Im Heimnetz ist dafür ein eigener Anschluss offen (5395, verschlüsselt mit eigenem Zertifikat). Er beantwortet nur `/api/backup/plan`, `/database` und `/completed`, und auch das nur mit Zugangsschlüssel. Die übrige Anwendung hat noch keine Anmeldung und bleibt auf `localhost`. Ohne eingerichteten Zugang ist der Anschluss zu.

Das Abholprogramm und das Dateiformat sind die der Buchhaltung; dort steht auch die Beschreibung im Einzelnen. Hier läuft es als zweiter Container mit eigenem Ordner und eigenem Schlüssel. Aufgehoben werden die letzten 30 Tage, 12 Monate und jedes Jahr. Gezählt wird nur, wovon es eine Sicherung gibt.

```
sets/2026-11-29T19-00-00Z/     eine Sicherung: database.hbk, manifest.json, SHA256SUMS
incoming/                      nur während gerade abgeholt wird
```

## Einrichten

In der Anwendung ganz unten auf **Sicherung**.

1. **Schlüssel erzeugen.** Die Datei `cryptotracker-sicherung-….privat.pem` an zwei Orten ablegen, zum Beispiel im Passwortmanager und auf einem USB-Stick. Nicht auf der NAS, nicht im Repository. **Ohne sie ist jede Sicherung wertlos.**
2. **Zugang anlegen.** Die Adresse des Rechners im Heimnetz soll gleich bleiben; das stellt man im Router ein (feste Zuordnung). Heraus kommt `cryptotracker-nas.zip` mit `docker-compose.yml`, `token` und `zertifikat.pem`, fertig ausgefüllt.
3. **Firewall öffnen**, einmal in einer PowerShell als Administrator. Die Regel gilt nur für das eigene Heimnetz, und nur wenn Windows es als privates Netzwerk führt:

   ```powershell
   New-NetFirewallRule -DisplayName "Cryptotracker Sicherung" -Direction Inbound -Protocol TCP -LocalPort 5395 -RemoteAddress LocalSubnet -Profile Private -Action Allow
   ```

4. **Auf der NAS** die Ordner `/volume1/docker/ct-backup` und `/volume2/Storage/Sicherungen/Cryptotracker` anlegen, die drei Dateien in den ersten legen und die ZIP-Datei am Rechner löschen. Dann starten:

   ```bash
   cd /volume1/docker/ct-backup
   chmod 600 token
   docker-compose up -d
   docker logs ct-backup
   ```

   Die Dateien müssen vor dem ersten Start da sein, sonst legt Docker an ihrer Stelle Ordner an. Die Zahlen bei `user:` sind Benutzer und Gruppe der NAS (`id` zeigt sie); diesem Benutzer müssen `token` und der Ablageordner gehören. `docker` liegt unter `/usr/local/bin`.

Danach steht in der Anwendung „Alles gesichert“. Zuletzt einmal die [Wiederherstellung proben](#wiederherstellen).

Abgeholt wird um 20 Uhr (`HB_TIME`), weil der Rechner dann eher an ist als in der Nacht. Ist er aus oder läuft die Anwendung nicht, versucht es die NAS alle 30 Minuten wieder.

## Wenn etwas nicht stimmt

Die Anwendung warnt oben auf jeder Seite, wenn seit einer Änderung 36 Stunden vergangen sind, ohne dass gesichert wurde, und in jedem Fall nach 7 Tagen.

| Im Protokoll oder in der Anwendung | Was tun |
|---|---|
| keine Verbindung | Ist der Rechner an und die Anwendung gestartet? Stimmt die Adresse in `docker-compose.yml`, gibt es die Firewall-Regel? |
| Zertifikat abgelehnt | Adresse geändert oder Zugang neu angelegt: Die neuen drei Dateien müssen auf die NAS, danach `docker-compose up -d --force-recreate`. |
| Zugangsschlüssel abgelehnt | Der Zugang wurde gesperrt oder neu angelegt, wie oben. |
| Anschluss belegt | Die Anwendung läuft schon einmal. |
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

**Im Ernstfall** in einen neuen Ordner `.lokal` zurückspielen (den alten vorher umbenennen, nicht löschen) und die Sicherung neu einrichten. **Nach einer Probe** den Probeordner löschen: Er enthält alles unverschlüsselt.

Einmal im Jahr proben, am besten nach dem Festschreiben.

## Für Entwickler

- `Verschluesselung` (Format HBK1), `Sicherungspaket` (Inhalt), `Wiederherstellung` in `Infrastructure`; `Sicherungsregel` in `Application`; `Sicherungsdienst` und `Abholdienst` in `Api`.
- Der `Abholdienst` ist ein eigener kleiner Server. Neue Endpunkte der Anwendung sind dort von selbst nicht erreichbar.
- Eine neue Datei in `.lokal` gehört ohne Zutun zur Sicherung.
- Im Profil `beispiel` lauscht der Abholdienst nur auf dem eigenen Rechner (Port 5396). `Sicherung:NurLokal=true` macht dasselbe für eine Probe mit anderen Daten.
