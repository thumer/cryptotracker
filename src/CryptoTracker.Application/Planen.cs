using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <param name="Teile">Eigene Auswahl über die ganze Menge; <c>null</c> für die Standardregel.</param>
public sealed record Planauftrag(
    string Wallet, string Symbol, decimal Menge, decimal Kurs, bool AltbestandFreigegeben = false, IReadOnlyList<Zuordnung>? Teile = null);

/// <param name="Frei">So viel lässt sich ohne Altbestand verkaufen, mit Freigabe alles.</param>
/// <param name="Gesperrt">So viel Altbestand liegt hier und bleibt unangetastet.</param>
/// <param name="Fehlmenge">So viel fehlt, weil es gesperrt oder nicht da ist.</param>
/// <param name="ImJahrBisher">Gewinne minus Verluste derselben Person aus demselben Jahr ohne diesen Verkauf.</param>
/// <param name="ZusaetzlicheSteuer">Was dieser Verkauf samt den bisherigen des Jahres mehr kostet; <c>null</c>, wenn Kosten fehlen.</param>
public sealed record Planantwort(
    string Person, string Walletname, decimal Frei, decimal Gesperrt, bool NurHerkunft, IReadOnlyList<Postenwahl> Posten, IReadOnlyList<Ergebnisteil> Teile,
    decimal Fehlmenge, decimal Erloes, decimal? Kosten, decimal? Gewinn, decimal? Steuer, int Jahr, decimal ImJahrBisher, decimal? ZusaetzlicheSteuer)
{
    public decimal? Bleibt => Erloes - ZusaetzlicheSteuer;
}

/// <param name="PassenderVorgang">Ein späterer Verkauf derselben Person, bei dem genau diese Coins da waren.</param>
public sealed record Vormerkungsansicht(Vormerkung Vormerkung, string Person, string Walletname, DateOnly Tag, Vorgangszeile? PassenderVorgang);

/// <summary>Rechnet einen Verkauf vorab durch, ohne etwas zu buchen.</summary>
public static class Planen
{
    public static (Planantwort? Antwort, string? Fehler) Berechne(Grundlage grundlage, Planauftrag auftrag, DateTimeOffset jetzt)
    {
        var (plan, fehler) = Plane(grundlage, auftrag, jetzt);
        if (plan is null)
            return (null, fehler);

        var namen = new Walletnamen(grundlage.Entscheidungen);
        var da = Da(grundlage, auftrag);
        var standard = auftrag.Teile is null ? plan : Plane(grundlage, auftrag with { Teile = null }, jetzt).Plan!;
        var gesperrt = auftrag.AltbestandFreigegeben ? 0m : da.Where(p => p.Topf == Topf.Altbestand).Sum(p => p.Menge);
        var jahr = Jahresergebnis.Berechne(grundlage.Ergebnis, namen.Person(auftrag.Wallet), Steuerregeln.Tag(jetzt).Year);
        var bisher = jahr.Kz172 + jahr.Kz174 - jahr.Kz176;
        var kosten = plan.Teile.Any(t => t.Anschaffungskosten is null) ? null : plan.Teile.Sum(t => t.Anschaffungskosten);

        static Dictionary<string, decimal> Mengen(Verkaufsplan p) => p.Teile.ToDictionary(t => t.PostenId, t => t.Menge);
        return (new Planantwort(
            namen.Person(auftrag.Wallet), namen.Name(auftrag.Wallet), da.Sum(p => p.Menge) - gesperrt, gesperrt,
            da.Count(p => p.Topf == Topf.Neubestand) > 1,
            Postenwahl.Liste(grundlage.Ergebnis, namen, da, Mengen(plan), Mengen(standard)),
            plan.Teile.Select(t => new Ergebnisteil(t.PostenId, t.Topf, t.Angeschafft, t.Menge, t.Erloes, t.Anschaffungskosten, t.Gewinn, t.Behandlung)).ToList(),
            plan.Fehlmenge, plan.Teile.Sum(t => t.Erloes), kosten, plan.SteuerpflichtigerGewinn, plan.Steuer, jahr.Jahr, bisher,
            plan.SteuerpflichtigerGewinn is { } g
                ? Steuerregeln.AufCent(Math.Max(0m, bisher + g) * Steuerregeln.Steuersatz) - jahr.OffeneSteuer
                : null), null);
    }

    /// <summary>Hält die Planung mit genau den gewählten Coins und dem heutigen Ergebnis fest.</summary>
    public static (Vormerkung? Vormerkung, string? Fehler) Merke(Grundlage grundlage, Planauftrag auftrag, string? notiz, DateTimeOffset jetzt)
    {
        var (plan, fehler) = Plane(grundlage, auftrag, jetzt);
        if (plan is null)
            return (null, fehler);
        if (plan.Fehlmenge > 0m)
            return (null, "Es sind nicht genug freie Coins da.");
        return (new Vormerkung(
            Guid.NewGuid().ToString("N"), jetzt, auftrag.Wallet, auftrag.Symbol, plan.Teile.Sum(t => t.Menge), auftrag.Kurs,
            plan.Teile.Select(t => new Zuordnung(t.PostenId, t.Menge)).ToList(), auftrag.AltbestandFreigegeben,
            plan.Teile.Sum(t => t.Erloes), plan.SteuerpflichtigerGewinn, plan.Steuer, Text(notiz)), null);
    }

    public static IReadOnlyList<Vormerkungsansicht> Vormerkungen(Grundlage grundlage)
    {
        var namen = new Walletnamen(grundlage.Entscheidungen);
        return grundlage.Buch.Vormerkungen.OrderByDescending(v => v.Zeit).Select(v =>
        {
            var tag = Steuerregeln.Tag(v.Zeit);
            var passend = grundlage.Uebernahme.Vorgaenge.OfType<Verkauf>()
                .Where(k => k.Symbol == v.Symbol && Steuerregeln.Tag(k.Zeit) >= tag && grundlage.Ergebnis.Entnahmen[k.Id].Verfuegbar
                    .Any(p => v.Teile.Any(t => Weg.StammtAus(p.Id, t.PostenId))))
                .MinBy(k => k.Zeit);
            return new Vormerkungsansicht(v, namen.Person(v.Wallet), namen.Name(v.Wallet), tag, passend is null ? null : Vorgangsliste.Finde(grundlage, passend.Id));
        }).ToList();
    }

    internal static string? Text(string? eingabe) => string.IsNullOrWhiteSpace(eingabe) ? null : eingabe.Trim();

    private static List<Posten> Da(Grundlage grundlage, Planauftrag auftrag)
        => Verkaufsplan.Verfuegbar(grundlage.Ergebnis.Bestand, auftrag.Wallet, auftrag.Symbol);

    private static (Verkaufsplan? Plan, string? Fehler) Plane(Grundlage grundlage, Planauftrag auftrag, DateTimeOffset jetzt)
    {
        if (auftrag.Menge <= 0m)
            return (null, "Bitte eine Menge über null eingeben.");
        if (auftrag.Kurs <= 0m)
            return (null, "Bitte einen Kurs über null eingeben.");
        var da = Da(grundlage, auftrag);
        if (da.Count == 0)
            return (null, "In diesem Wallet liegt nichts von diesem Coin.");

        // „Alles“ aus dem Browser kann um einen Hauch über dem genauen Bestand liegen.
        var frei = da.Where(p => auftrag.AltbestandFreigegeben || p.Topf == Topf.Neubestand).Sum(p => p.Menge);
        var menge = Wahlpruefung.Gleich(auftrag.Menge, frei) ? frei : auftrag.Menge;
        IReadOnlyList<Zuordnung>? teile = null;
        if (auftrag.Teile is not null)
        {
            (teile, var fehler) = Wahlpruefung.Pruefe(da, menge, auftrag.Teile, auftrag.AltbestandFreigegeben);
            if (fehler is not null)
                return (null, fehler);
        }

        return (Verkaufsplan.Berechne(
            grundlage.Ergebnis.Bestand, auftrag.Wallet, auftrag.Symbol, menge, auftrag.Kurs, jetzt,
            altbestandFreigegeben: auftrag.AltbestandFreigegeben, zuordnung: teile), null);
    }
}
