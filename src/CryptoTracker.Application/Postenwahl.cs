using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <summary>Womit alles begann und in welchen Coins das Geld seither steckte.</summary>
/// <param name="Symbole">In der Reihenfolge des Wegs, der heutige Coin zuletzt.</param>
public sealed record Postenherkunft(BewegungArt Art, DateOnly Tag, string Walletname, IReadOnlyList<string> Symbole);

/// <summary>Ein Posten, aus dem genommen werden kann.</summary>
/// <param name="Angeschafft">Steuerlicher Tag; nach einem Tausch von Altbestand ist das der Tag des Tauschs.</param>
/// <param name="Gewaehlt">So viel geht derzeit daraus.</param>
/// <param name="Standard">So viel ginge ohne Eingriff daraus.</param>
/// <param name="Kosten">Steuerliche Kosten des ganzen Postens; <c>null</c>, solange ein Kurs fehlt.</param>
/// <param name="Einstand">Ursprünglich eingesetzte Euro des ganzen Postens.</param>
public sealed record Postenwahl(
    string Id, Topf Topf, DateOnly Angeschafft, decimal Menge, decimal Gewaehlt, decimal Standard, decimal? Kosten, decimal Einstand, Postenherkunft Herkunft)
{
    internal static IReadOnlyList<Postenwahl> Liste(
        Ergebnis ergebnis, Walletnamen namen, IEnumerable<Posten> posten,
        IReadOnlyDictionary<string, decimal> gewaehlt, IReadOnlyDictionary<string, decimal> standard)
        => posten
            .OrderBy(p => p.Topf == Topf.Neubestand ? 0 : 1).ThenBy(p => p.Angeschafft).ThenBy(p => p.Id, StringComparer.Ordinal)
            .Select(p => new Postenwahl(
                p.Id, p.Topf, Steuerregeln.Tag(p.Angeschafft), p.Menge, gewaehlt.GetValueOrDefault(p.Id), standard.GetValueOrDefault(p.Id),
                p.Anschaffungskosten is { } k ? Steuerregeln.AufCent(k) : null, Steuerregeln.AufCent(p.Einstand), Anfang(ergebnis, namen, p)))
            .ToList();

    private static Postenherkunft Anfang(Ergebnis ergebnis, Walletnamen namen, Posten posten)
    {
        var symbole = new List<string> { posten.Symbol };
        var anfang = posten;
        while (anfang.VorgaengerId is { } vorher)
        {
            anfang = ergebnis.Entstanden[vorher];
            if (symbole[0] != anfang.Symbol)
                symbole.Insert(0, anfang.Symbol);
        }

        // Der erste Posten entsteht in seinem Vorgang; dessen Art steht in der Bewegung ohne Vorgänger.
        var beginn = ergebnis.Bewegungen.First(b => b.NachPostenId == anfang.Id);
        return new Postenherkunft(beginn.Art, Steuerregeln.Tag(beginn.Zeit), namen.Name(anfang.Wallet), symbole);
    }
}

/// <summary>Prüft, was eine Person eingetragen hat, bevor damit gerechnet oder gespeichert wird.</summary>
internal static class Wahlpruefung
{
    /// <summary>
    /// Der Browser rechnet mit weniger Stellen als die Anwendung. Weicht eine Menge nur um einen Hauch vom ganzen Posten
    /// oder vom Rest ab, ist genau dieser gemeint.
    /// </summary>
    internal static bool Gleich(decimal a, decimal b) => Math.Abs(a - b) <= Math.Max(0.000000001m, Math.Abs(b) * 0.000000000001m);

    /// <returns>Die genauen Teile oder ein Satz, was nicht stimmt.</returns>
    internal static (IReadOnlyList<Zuordnung> Teile, string? Fehler) Pruefe(
        IReadOnlyList<Posten> verfuegbar, decimal gesucht, IReadOnlyList<Zuordnung> eingabe, bool altbestandErlaubt, Topf zuerst = Topf.Neubestand)
    {
        var posten = verfuegbar.ToDictionary(p => p.Id);
        var teile = new List<Zuordnung>();
        foreach (var gruppe in eingabe.GroupBy(z => z.PostenId))
        {
            if (gruppe.Any(z => z.Menge < 0m))
                return ([], "Eine Menge kann nicht negativ sein.");
            var menge = gruppe.Sum(z => z.Menge);
            if (menge == 0m)
                continue;
            if (!posten.TryGetValue(gruppe.Key, out var p))
                return ([], "Die Coins haben sich inzwischen geändert. Bitte die Seite neu laden.");
            if (Gleich(menge, p.Menge))
                menge = p.Menge;
            if (menge > p.Menge)
                return ([], $"Aus dem Kauf vom {Steuerregeln.Tag(p.Angeschafft):dd.MM.yyyy} ist weniger da, als eingetragen ist.");
            if (p.Topf == Topf.Altbestand && !altbestandErlaubt)
                return ([], "Der Altbestand ist gesperrt. Er geht nur, wenn du ihn ausdrücklich freigibst.");
            teile.Add(new Zuordnung(p.Id, menge));
        }

        var summe = teile.Sum(t => t.Menge);
        if (!Gleich(summe, gesucht))
            return ([], summe < gesucht ? "Es ist noch nicht die ganze Menge verteilt." : "Es ist mehr verteilt, als gegangen ist.");

        // Der Hauch Unterschied gehört zu einem Teil, der ihn noch hergibt; sonst holte ihn die Standardregel aus einem fremden Posten.
        if (summe != gesucht && teile.FindIndex(t => t.Menge + gesucht - summe is var m && m > 0m && m <= posten[t.PostenId].Menge) is var i and >= 0)
            teile[i] = teile[i] with { Menge = teile[i].Menge + gesucht - summe };
        // Dieselbe Reihenfolge wie bei der Standardregel: Die zuletzt gewählten Coins tragen die Netzwerkgebühr.
        return (teile.OrderBy(t => posten[t.PostenId].Topf == zuerst ? 0 : 1).ThenBy(t => posten[t.PostenId].Angeschafft)
            .ThenBy(t => t.PostenId, StringComparer.Ordinal).ToList(), null);
    }
}
