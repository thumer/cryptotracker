using System.Text;
using CryptoTracker.Infrastructure;

// pruefen <Sicherungen>                                          zeigt jede Sicherung und ob sie vollständig und unverändert ist
// wiederherstellen <Sicherungen> <Schlüssel> <Ordner> [<Name>]   spielt die neueste oder die genannte in einen neuen Ordner zurück
// packen <Datenordner> <Datei.zip>                               packt einen Ordner zum Einspielen in eine leere Anwendung; die Datei ist NICHT verschlüsselt
Console.OutputEncoding = Encoding.UTF8;
static string Zeit(DateTimeOffset zeit) => zeit.ToLocalTime().ToString("dd.MM.yyyy, HH:mm");

try
{
    switch (args)
    {
        case ["pruefen", var ordner]:
            var saetze = Wiederherstellung.Saetze(ordner);
            foreach (var s in saetze)
                Console.WriteLine($"{s.Name}  {Zeit(s.Zeit)}  " + (s.Fehler ?? $"in Ordnung, {s.Bytes:N0} Bytes, Schlüssel {s.Kennung[..16]}"));
            Console.WriteLine(saetze.Count == 0 ? "Es gibt noch keine Sicherung." : $"{saetze.Count(s => s.Fehler is null)} von {saetze.Count} in Ordnung.");
            return saetze.Count > 0 && saetze.All(s => s.Fehler is null) ? 0 : 1;

        case ["wiederherstellen", var ordner, var schluessel, var ziel, .. var rest] when rest.Length <= 1:
            var w = Wiederherstellung.Hole(ordner, File.ReadAllText(schluessel), ziel, rest.FirstOrDefault());
            Console.WriteLine($"Zurückgespielt: Stand {Zeit(w.Liste.Zeit)}, {w.Liste.Dateien.Count} Dateien nach {Path.GetFullPath(ziel)}");
            Console.WriteLine($"Nachgerechnet: {w.Liste.Jahre.Count - w.Abweichend.Count} von {w.Liste.Jahre.Count} Jahren gleich wie beim Sichern.");
            foreach (var j in w.Abweichend)
                Console.WriteLine($"  Anders: {j.Person}, {j.Jahr}. Gesichert wurde mit Version {w.Liste.Version}.");
            foreach (var n in w.FehlendeNachweise)
                Console.WriteLine($"  Fehlt oder verändert: {n}");
            return w.Gleich ? 0 : 1;

        case ["packen", var quelle, var paket]:
            if (File.Exists(paket))
                throw new Sicherungsfehler("Diese Datei gibt es schon.");
            var daten = new LokalerOrdner(quelle);
            if (!daten.Vorhanden)
                throw new Sicherungsfehler("Im Datenordner fehlen daten.json oder entscheidungen.json.");
            var inhalt = Sicherungspaket.Packe(daten.Abzug(), DateTimeOffset.UtcNow, "Werkzeug");
            var anzahl = Wiederherstellung.Pruefe(inhalt).Count;
            File.WriteAllBytes(paket, inhalt);
            Console.WriteLine($"Gepackt und nachgerechnet: {anzahl} Dateien, {inhalt.Length:N0} Bytes. Die Datei ist nicht verschlüsselt; nach dem Einspielen bitte löschen.");
            return 0;

        default:
            Console.Error.WriteLine("Aufruf: pruefen <Sicherungen>\n        wiederherstellen <Sicherungen> <Schlüsseldatei> <neuer Ordner> [<Name der Sicherung>]\n        packen <Datenordner> <Datei.zip>");
            return 2;
    }
}
catch (Exception e) when (e is Sicherungsfehler or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
