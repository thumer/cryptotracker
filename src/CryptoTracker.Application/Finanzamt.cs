using System.Security.Cryptography;
using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <param name="Laeuft">Das Jahr ist noch nicht vorbei.</param>
/// <param name="Festgeschrieben">Wann zuletzt; <c>null</c>, wenn das Jahr offen ist.</param>
/// <param name="WeichtAb">Die Daten haben sich nach dem Festschreiben geändert.</param>
/// <param name="Verjaehrt">Seit wann die Person das Jahr als verjährt vermerkt hat.</param>
public sealed record Jahreszeile(
    string Person, int Jahr, bool Laeuft, Jahresergebnis Ergebnis, Erklaerungsbedarf Bedarf, int Veraeusserungen, DateTimeOffset? Festgeschrieben, bool WeichtAb,
    DateTimeOffset? Verjaehrt);

/// <param name="Gueltig">Die letzte Fassung, solange das Jahr nicht wieder geöffnet wurde.</param>
/// <param name="Grund">Warum das Jahr danach wieder geöffnet wurde.</param>
public sealed record Fassungszeile(int Fassung, DateTimeOffset Zeit, Jahresergebnis Ergebnis, bool Gueltig, DateTimeOffset? Geoeffnet, string? Grund);

/// <param name="Abweichung">Was sich seit dem Festschreiben geändert hat; <c>null</c>, wenn nichts oder nichts festgeschrieben ist.</param>
/// <param name="Sperrgrund">Warum sich das Jahr jetzt nicht festschreiben lässt; <c>null</c>, wenn es geht.</param>
/// <param name="Fassungen">Alle bisherigen, die neueste zuerst.</param>
/// <param name="Verjaehrt">Seit wann die Person das Jahr als verjährt vermerkt hat.</param>
/// <param name="Verjaehrbar">Das Jahr ist alt genug und wäre sonst zu erklären.</param>
public sealed record Jahresantwort(Nachweis Nachweis, string? Abweichung, string? Sperrgrund, IReadOnlyList<Fassungszeile> Fassungen,
    DateTimeOffset? Verjaehrt, bool Verjaehrbar);

public enum Dateiart { Excel, Pdf }

public sealed record Nachweisdatei(string Name, byte[] Inhalt);

/// <summary>Jahresergebnisse, Nachweise und das Festschreiben.</summary>
public sealed class Finanzamt(IGrundlagenquelle quelle, INachweisschreiber schreiber, INachweisablage ablage, TimeProvider uhr)
{
    /// <summary>So viele Jahre nach dem Ende des Jahres verjährt eine Steuer frühestens (§ 207 BAO). Hinterzogene Steuern brauchen länger.</summary>
    private const int Verjaehrungsfrist = 5;

    private readonly Lock _sperre = new();

    /// <summary>Alle Jahre, in denen eine Person etwas mit Coins getan hat, das neueste zuerst.</summary>
    public IReadOnlyList<Jahreszeile> Jahre()
    {
        var grundlage = quelle.Lade();
        return Vorhanden(grundlage).OrderByDescending(x => x.Jahr).Select(x =>
        {
            var nachweis = Nachweis.Erstelle(grundlage, x.Person, x.Jahr);
            var abschluss = grundlage.Buch.Abschluss(x.Person, x.Jahr);
            return new Jahreszeile(
                x.Person, x.Jahr, Laeuft(x.Jahr), nachweis.Ergebnis, nachweis.Einschaetzung.Bedarf, nachweis.Veraeusserungen.Count,
                abschluss is null ? null : grundlage.Buch.Jahre.Last(j => j.Person == x.Person && j.Jahr == x.Jahr).Zeit,
                abschluss is not null && abschluss.Pruefsumme != nachweis.Pruefsumme,
                grundlage.Buch.Verjaehrt(x.Person, x.Jahr));
        }).ToList();
    }

    public Jahresantwort? Zeige(string person, int jahr)
    {
        var grundlage = quelle.Lade();
        if (!Vorhanden(grundlage).Contains((person, jahr)))
            return null;
        var nachweis = Nachweis.Erstelle(grundlage, person, jahr);
        var abschluss = grundlage.Buch.Abschluss(person, jahr);
        return new Jahresantwort(
            nachweis, abschluss is null ? null : Abweichung(abschluss, nachweis), Sperrgrund(grundlage, nachweis), Fassungen(grundlage.Buch, person, jahr),
            grundlage.Buch.Verjaehrt(person, jahr),
            abschluss is null && AltGenug(jahr) && nachweis.Einschaetzung.Bedarf is Erklaerungsbedarf.Erklaeren or Erklaerungsbedarf.Unklar);
    }

    /// <summary>Vermerkt, dass die Person ein altes Jahr für verjährt hält, oder nimmt das zurück. Gerechnet wird wie bisher.</summary>
    /// <returns>Ein Satz, warum es nicht geht; <c>null</c>, wenn es geklappt hat.</returns>
    public string? Verjaehre(string person, int jahr, bool verjaehrt)
    {
        lock (_sperre)
        {
            var grundlage = quelle.Lade();
            if (!Vorhanden(grundlage).Contains((person, jahr)))
                return "Dieses Jahr gibt es nicht.";
            if (verjaehrt && grundlage.Buch.Abschluss(person, jahr) is not null)
                return "Dieses Jahr ist festgeschrieben.";
            if (verjaehrt && !AltGenug(jahr))
                return $"Das Jahr {jahr} kann noch nicht verjährt sein. Das geht frühestens ab 1. Jänner {jahr + Verjaehrungsfrist + 1}.";
            if (grundlage.Buch.Verjaehrt(person, jahr) is not null != verjaehrt)
                quelle.Aendere(b => b.Mit(new Verjaehrungseintrag(person, jahr, uhr.GetUtcNow(), verjaehrt)));
            return null;
        }
    }

    /// <summary>Hält das Ergebnis samt Excel und PDF fest. Danach lässt sich nichts mehr ändern, was es berührt.</summary>
    /// <returns>Ein Satz, warum es nicht geht; <c>null</c>, wenn es geklappt hat.</returns>
    public string? Schreibe(string person, int jahr)
    {
        lock (_sperre)
        {
            var grundlage = quelle.Lade();
            if (!Vorhanden(grundlage).Contains((person, jahr)))
                return "Dieses Jahr gibt es nicht.";
            var nachweis = Nachweis.Erstelle(grundlage, person, jahr);
            if (Sperrgrund(grundlage, nachweis) is { } grund)
                return grund;

            var stand = new Nachweisstand(uhr.GetUtcNow(), Fassungen(grundlage.Buch, person, jahr).Count + 1);
            // Zuerst die Dateien, dann der Eintrag: Bricht es dazwischen ab, ist nichts festgeschrieben.
            var excel = Lege(Dateiname(person, jahr, Dateiart.Excel, stand.Fassung), schreiber.Excel(nachweis, stand));
            var pdf = Lege(Dateiname(person, jahr, Dateiart.Pdf, stand.Fassung), schreiber.Pdf(nachweis, stand));
            quelle.Aendere(b => b.Mit(new Jahreseintrag(
                person, jahr, stand.Zeit, new Jahresabschluss(stand.Fassung!.Value, nachweis.Ergebnis, nachweis.Pruefsumme, excel, pdf), null)));
            return null;
        }
    }

    /// <summary>Gibt das Jahr zum Berichtigen frei. Die bisherige Fassung und ihre Dateien bleiben erhalten.</summary>
    public string? Oeffne(string person, int jahr, string? grund)
    {
        lock (_sperre)
        {
            if (quelle.Lade().Buch.Abschluss(person, jahr) is null)
                return "Dieses Jahr ist nicht festgeschrieben.";
            if (Planen.Text(grund) is not { } text)
                return "Bitte einen Grund angeben.";
            quelle.Aendere(b => b.Mit(new Jahreseintrag(person, jahr, uhr.GetUtcNow(), null, text)));
            return null;
        }
    }

    /// <summary>Bei einem festgeschriebenen Jahr die abgelegte Datei, sonst ein Entwurf nach heutigem Stand.</summary>
    /// <param name="fassung">Eine bestimmte festgeschriebene Fassung, auch eine frühere.</param>
    public (Nachweisdatei? Datei, string? Fehler) Lade(string person, int jahr, Dateiart art, int? fassung = null)
    {
        var grundlage = quelle.Lade();
        var abschluss = fassung is null
            ? grundlage.Buch.Abschluss(person, jahr)
            : grundlage.Buch.Jahre.Where(j => j.Person == person && j.Jahr == jahr).Select(j => j.Abschluss).FirstOrDefault(a => a?.Fassung == fassung);
        if (abschluss is not null)
        {
            var datei = art == Dateiart.Excel ? abschluss.Excel : abschluss.Pdf;
            return ablage.Hole(datei.Name) is { } inhalt && Pruefsumme(inhalt) == datei.Sha256
                ? (new Nachweisdatei(datei.Name, inhalt), null)
                : (null, $"Die festgeschriebene Datei „{datei.Name}“ fehlt oder wurde verändert. Bitte aus einer Sicherung zurückholen.");
        }

        if (fassung is not null || !Vorhanden(grundlage).Contains((person, jahr)))
            return (null, null);
        var nachweis = Nachweis.Erstelle(grundlage, person, jahr);
        var stand = new Nachweisstand(uhr.GetUtcNow(), null);
        return (new Nachweisdatei(Dateiname(person, jahr, art, null), art == Dateiart.Excel ? schreiber.Excel(nachweis, stand) : schreiber.Pdf(nachweis, stand)), null);
    }

    /// <summary>Das gültige festgeschriebene Ergebnis als Datei für die Buchhaltung. Einen Entwurf gibt es dafür nicht.</summary>
    public (Nachweisdatei? Datei, string? Fehler) FuerBuchhaltung(string person, int jahr)
    {
        var grundlage = quelle.Lade();
        if (grundlage.Buch.Jahre.LastOrDefault(j => j.Person == person && j.Jahr == jahr) is { Abschluss: { } abschluss } eintrag)
            return (new Nachweisdatei(Dateiname("Krypto-Jahresergebnis", person, jahr, abschluss.Fassung, "json"), Buchhaltungsuebergabe.Aus(eintrag, abschluss).AlsJson()), null);
        return (null, Vorhanden(grundlage).Contains((person, jahr)) ? "Dieses Jahr ist nicht festgeschrieben. Die Buchhaltung bekommt nur festgeschriebene Jahre." : null);
    }

    private static HashSet<(string Person, int Jahr)> Vorhanden(Grundlage grundlage)
        => grundlage.Uebernahme.Vorgaenge.SelectMany(v => Jahressperre.Personen(grundlage, v).Select(p => (p, Steuerregeln.Tag(v.Zeit).Year))).ToHashSet();

    private bool Laeuft(int jahr) => jahr >= Steuerregeln.Tag(uhr.GetUtcNow()).Year;

    private bool AltGenug(int jahr) => jahr + Verjaehrungsfrist < Steuerregeln.Tag(uhr.GetUtcNow()).Year;

    private string? Sperrgrund(Grundlage grundlage, Nachweis nachweis)
        => grundlage.Buch.Abschluss(nachweis.Person, nachweis.Jahr) is not null ? "Dieses Jahr ist schon festgeschrieben."
            : Laeuft(nachweis.Jahr) ? "Das Jahr läuft noch. Festschreiben geht ab 1. Jänner."
            : !nachweis.Ergebnis.Vollstaendig ? "Es fehlt noch ein Tageskurs, deshalb steht das Ergebnis nicht fest."
            : null;

    private static string? Abweichung(Jahresabschluss abschluss, Nachweis heute)
        => abschluss.Pruefsumme == heute.Pruefsumme ? null
            : abschluss.Ergebnis == heute.Ergebnis
                ? "Die Daten haben sich seit dem Festschreiben geändert. Das Ergebnis ist gleich geblieben, aber Herkunft oder Bestand sind anders."
                : "Die Daten haben sich seit dem Festschreiben geändert, und das Ergebnis wäre jetzt ein anderes. Gültig bleibt die festgeschriebene Fassung.";

    private static List<Fassungszeile> Fassungen(Zuordnungsbuch buch, string person, int jahr)
    {
        var fassungen = new List<Fassungszeile>();
        foreach (var e in buch.Jahre.Where(j => j.Person == person && j.Jahr == jahr))
            if (e.Abschluss is { } a)
                fassungen.Insert(0, new Fassungszeile(a.Fassung, e.Zeit, a.Ergebnis, true, null, null));
            else if (fassungen.Count > 0)
                fassungen[0] = fassungen[0] with { Gueltig = false, Geoeffnet = e.Zeit, Grund = e.Grund };
        return fassungen;
    }

    private Ablagedatei Lege(string name, byte[] inhalt)
    {
        ablage.Lege(name, inhalt);
        return new Ablagedatei(name, Pruefsumme(inhalt));
    }

    private static string Dateiname(string person, int jahr, Dateiart art, int? fassung)
        => Dateiname("Krypto-Nachweis", person, jahr, fassung, art == Dateiart.Excel ? "xlsx" : "pdf");

    private static string Dateiname(string was, string person, int jahr, int? fassung, string endung)
    {
        var sicher = string.Concat(person.Select(z => char.IsLetterOrDigit(z) || z is ' ' or '-' ? z : '_'));
        return $"{was} {jahr} {sicher} {(fassung is { } f ? $"Fassung {f}" : "Entwurf")}.{endung}";
    }

    private static string Pruefsumme(byte[] inhalt) => Convert.ToHexString(SHA256.HashData(inhalt)).ToLowerInvariant();
}
