using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <summary>Eine abgelegte Datei; die Prüfsumme zeigt, ob sie noch dieselbe ist.</summary>
public sealed record Ablagedatei(string Name, string Sha256);

/// <summary>Was für ein Jahr festgeschrieben wurde, samt den damals erzeugten Nachweisen.</summary>
/// <param name="Fassung">Die erste ist 1; nach jedem Wiederöffnen kommt eine neue dazu.</param>
/// <param name="Pruefsumme">Über alles, was in das Jahr eingeflossen ist, siehe <see cref="Jahressperre.Pruefsumme"/>.</param>
public sealed record Jahresabschluss(int Fassung, Jahresergebnis Ergebnis, string Pruefsumme, Ablagedatei Excel, Ablagedatei Pdf);

/// <param name="Abschluss"><c>null</c> heißt: Das Jahr wurde wieder geöffnet.</param>
/// <param name="Grund">Beim Wiederöffnen immer angegeben.</param>
public sealed record Jahreseintrag(string Person, int Jahr, DateTimeOffset Zeit, Jahresabschluss? Abschluss, string? Grund);

/// <summary>Die Person hält ein altes Jahr für verjährt. An den Beträgen ändert das nichts.</summary>
/// <param name="Verjaehrt"><c>false</c> heißt: Der Vermerk wurde zurückgenommen.</param>
public sealed record Verjaehrungseintrag(string Person, int Jahr, DateTimeOffset Zeit, bool Verjaehrt);

/// <summary>
/// Ein festgeschriebenes Jahr liegt einer Erklärung zugrunde. Keine Zuordnung darf es danach noch ändern,
/// auch keine zu einem früheren Vorgang, dessen Coins darin vorkommen.
/// </summary>
public static class Jahressperre
{
    /// <summary>Warum für diesen Vorgang nichts mehr festgelegt werden kann; <c>null</c>, wenn er frei ist.</summary>
    public static string? FuerVorgang(Grundlage grundlage, string id)
    {
        if (grundlage.Uebernahme.Vorgaenge.FirstOrDefault(v => v.Id == id) is not { } vorgang)
            return null;
        var jahr = Steuerregeln.Tag(vorgang.Zeit).Year;
        return Personen(grundlage, vorgang).FirstOrDefault(p => grundlage.Buch.Abschluss(p, jahr) is not null) is { } person
            ? $"Das Jahr {jahr} von {person} ist festgeschrieben. Zum Ändern musst du es unter „Finanzamt“ wieder öffnen."
            : null;
    }

    /// <summary>Welches festgeschriebene Jahr eine Änderung berühren würde; <c>null</c>, wenn keines.</summary>
    public static string? Beruehrt(Grundlage vorher, Grundlage nachher)
        => vorher.Buch.Abschluesse()
            .OrderBy(a => a.Jahr).ThenBy(a => a.Person, StringComparer.Ordinal)
            .Where(a => Pruefsumme(vorher, a.Person, a.Jahr) != Pruefsumme(nachher, a.Person, a.Jahr))
            .Select(a => $"Das würde das festgeschriebene Jahr {a.Jahr} von {a.Person} ändern. Dafür musst du es unter „Finanzamt“ zuerst wieder öffnen.")
            .FirstOrDefault();

    /// <summary>
    /// Umfasst das Ergebnis des Jahres und jede Bewegung bis zu seinem Ende: Ist sie gleich, sind auch Herkunft,
    /// Zuordnung und Bestand am Jahresende gleich. Was danach geschieht, zählt nicht mit.
    /// </summary>
    public static string Pruefsumme(Grundlage grundlage, string person, int jahr)
    {
        var namen = new Walletnamen(grundlage.Entscheidungen);
        var ergebnis = grundlage.Ergebnis;
        var text = new StringBuilder();
        void Zeile(params object?[] werte) => text.AppendJoin('|', werte.Select(Wert)).Append('\n');

        foreach (var r in ergebnis.Realisierungen.Where(r => r.Person == person && r.Tag.Year == jahr))
            Zeile("R", r.VorgangId, r.PostenId, r.Tag, r.Art, r.Symbol, r.Menge, r.Topf, r.Angeschafft, r.Erloes, r.Anschaffungskosten, r.Behandlung, r.KestAbgezogen);
        foreach (var l in ergebnis.LaufendeEinkuenfte.Where(l => l.Person == person && l.Tag.Year == jahr))
            Zeile("L", l.VorgangId, l.Tag, l.Symbol, l.Menge, l.Wert);
        foreach (var b in ergebnis.Bewegungen.Where(b => Steuerregeln.Tag(b.Zeit).Year <= jahr))
        {
            var von = b.VonPostenId is { } v ? ergebnis.Entstanden[v] : null;
            var nach = b.NachPostenId is { } n ? ergebnis.Entstanden[n] : null;
            if ((von is not null && namen.Person(von.Wallet) == person) || (nach is not null && namen.Person(nach.Wallet) == person))
                Zeile("B", b.VorgangId, Steuerregeln.Tag(b.Zeit), b.Art, b.VonPostenId, b.VonMenge, b.NachPostenId, b.NachMenge,
                    nach?.Topf, nach?.Anschaffungskosten is { } k ? Steuerregeln.AufCent(k) : null);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))).ToLowerInvariant();
    }

    // Zwölf Stellen reichen für jeden Coin; ein Hauch aus einer Division soll nicht als Änderung gelten.
    private static string Wert(object? wert) => wert switch
    {
        null => "-",
        decimal d => Math.Round(d, 12).ToString("0.############", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(wert is DateOnly ? "yyyy-MM-dd" : null, CultureInfo.InvariantCulture),
        _ => wert.ToString()!
    };

    public static IEnumerable<string> Personen(Grundlage grundlage, Vorgang vorgang)
    {
        var namen = new Walletnamen(grundlage.Entscheidungen);
        IEnumerable<string> wallets = vorgang switch
        {
            Transfer t => [t.VonWallet, t.NachWallet],
            Kauf k => [k.Wallet],
            Verkauf v => [v.Wallet],
            Tausch t => [t.Wallet],
            Zugang z => [z.Wallet],
            Abgang a => [a.Wallet],
            _ => []
        };
        return wallets.Select(namen.Person).Distinct();
    }
}
