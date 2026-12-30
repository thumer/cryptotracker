using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <param name="Kosten"><c>null</c>, solange ein Kurs fehlt.</param>
/// <param name="Wert"><c>null</c> ohne aktuellen Kurs.</param>
/// <param name="Steuer">Was bei einem Verkauf heute anfiele, je Platz ohne Ausgleich mit Verlusten.</param>
public sealed record Platz(
    string Wallet, string Walletname, Topf Topf, decimal Menge, int Posten, decimal? Kosten, decimal Einstand, decimal? Wert, decimal? Steuer);

public sealed record Coin(string Symbol, decimal Menge, decimal? Kurs, decimal? Wert, decimal Einstand, IReadOnlyList<Platz> Plaetze);

/// <param name="Steuer">Bei einem Verkauf von allem heute, Verluste gegengerechnet; <c>null</c>, wenn Kosten fehlen.</param>
/// <param name="OhneKurs">Coins, die im Wert nicht enthalten sind.</param>
public sealed record Topfsumme(decimal Wert, decimal Einstand, decimal? Steuer, IReadOnlyList<string> OhneKurs);

public sealed record Personenbestand(string Person, decimal Wert, Topfsumme Altbestand, Topfsumme Neubestand, IReadOnlyList<Coin> Coins);

public sealed record Bestandsantwort(DateTimeOffset? Kursstand, IReadOnlyList<Personenbestand> Personen);

public static class Bestandsauskunft
{
    public static Bestandsantwort Erstelle(Grundlage grundlage, Kursliste kurse)
    {
        var namen = new Walletnamen(grundlage.Entscheidungen);
        var reihenfolge = grundlage.Entscheidungen.Wallets.Select(w => w.Person).Distinct().ToList();
        var personen = grundlage.Ergebnis.Bestand
            .GroupBy(p => namen.Person(p.Wallet))
            .Select(g => FuerPerson(g.Key, g.ToList(), namen, kurse))
            .OrderBy(p => reihenfolge.IndexOf(p.Person) is var i and >= 0 ? i : int.MaxValue)
            .ToList();
        return new Bestandsantwort(kurse.Stand, personen);
    }

    private static Personenbestand FuerPerson(string person, List<Posten> posten, Walletnamen namen, Kursliste kurse)
    {
        var coins = posten.GroupBy(p => p.Symbol)
            .Select(g =>
            {
                var kurs = kurse.Fuer(g.Key);
                var plaetze = g.GroupBy(p => (p.Wallet, p.Topf))
                    .Select(x => Platz(x.Key.Wallet, x.Key.Topf, x.ToList(), kurs, namen))
                    .OrderByDescending(p => p.Menge)
                    .ToList();
                var menge = g.Sum(p => p.Menge);
                return new Coin(g.Key, menge, kurs, Betrag(menge * kurs), Steuerregeln.AufCent(g.Sum(p => p.Einstand)), plaetze);
            })
            .OrderByDescending(c => c.Wert ?? 0m).ThenByDescending(c => c.Einstand).ThenBy(c => c.Symbol, StringComparer.Ordinal)
            .ToList();

        var (alt, neu) = (Summe(Topf.Altbestand, coins), Summe(Topf.Neubestand, coins));
        return new Personenbestand(person, alt.Wert + neu.Wert, alt, neu, coins);
    }

    internal static Platz Platz(string wallet, Topf topf, IReadOnlyList<Posten> posten, decimal? kurs, Walletnamen namen)
    {
        var menge = posten.Sum(p => p.Menge);
        var kosten = posten.Any(p => p.Anschaffungskosten is null) ? null : Betrag(posten.Sum(p => p.Anschaffungskosten));
        var wert = Betrag(menge * kurs);
        // Der Altbestand ist nur steuerfrei, weil die einjährige Frist für jeden Posten seit 2022 abgelaufen ist.
        decimal? steuer = topf == Topf.Altbestand ? 0m : wert - kosten is { } gewinn ? Steuer(gewinn) : null;
        return new Platz(wallet, namen.Name(wallet), topf, menge, posten.Count, kosten, Steuerregeln.AufCent(posten.Sum(p => p.Einstand)), wert, steuer);
    }

    private static Topfsumme Summe(Topf topf, List<Coin> coins)
    {
        var plaetze = coins.SelectMany(c => c.Plaetze.Select(p => (c.Symbol, Platz: p))).Where(x => x.Platz.Topf == topf).ToList();
        // Ohne Kurs lässt sich weder Wert noch Steuer sagen; diese Coins stehen eigens dabei.
        var bewertet = plaetze.Where(x => x.Platz.Wert is not null).Select(x => x.Platz).ToList();
        decimal? steuer = topf == Topf.Altbestand ? 0m
            : bewertet.Any(p => p.Kosten is null) ? null
            : Steuer(bewertet.Sum(p => p.Wert!.Value - p.Kosten!.Value));
        return new Topfsumme(
            bewertet.Sum(p => p.Wert!.Value), plaetze.Sum(x => x.Platz.Einstand), steuer,
            plaetze.Where(x => x.Platz.Wert is null).Select(x => x.Symbol).Distinct().Order(StringComparer.Ordinal).ToList());
    }

    private static decimal Steuer(decimal gewinn) => Steuerregeln.AufCent(Math.Max(0m, gewinn) * Steuerregeln.Steuersatz);

    private static decimal? Betrag(decimal? betrag) => betrag is { } b ? Steuerregeln.AufCent(b) : null;
}
