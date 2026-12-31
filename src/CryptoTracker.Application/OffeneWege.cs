using CryptoTracker.Application.Import;
using CryptoTracker.Domain;

namespace CryptoTracker.Application;

public enum OffenerWegArt
{
    /// <summary>Coins liegen laut Rechnung in einem Wallet, von dem es keine Liste gibt. Niemand weiß, ob das stimmt.</summary>
    Rest,
    /// <summary>Es ging mehr weg, als da war: Ein Eingang fehlt.</summary>
    Fehlt
}

/// <param name="VorgangId">Bei <see cref="OffenerWegArt.Fehlt"/> der Vorgang, dem die Coins fehlten.</param>
/// <param name="Tag">Tag und Uhrzeit, zu der ein Eintrag die Lücke schließt, in österreichischer Zeit.</param>
/// <param name="Wert">Heute, in Euro; <c>null</c> ohne Kurs.</param>
public sealed record OffenerWeg(
    OffenerWegArt Art, string? VorgangId, DateOnly Tag, TimeOnly Uhrzeit, string Person, string Wallet, string Walletname, string Symbol, decimal Menge, decimal? Wert);

/// <summary>Wo der Weg von Coins abreißt. Ein eigener Eintrag schließt ihn: verbunden mit einem anderen Wallet oder als weg.</summary>
public static class OffeneWege
{
    private static readonly TimeZoneInfo Wien = TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    public static IReadOnlyList<OffenerWeg> Finde(Grundlage grundlage, Kursliste kurse, Importbuch buch, Daten zeilen)
    {
        var namen = new Walletnamen(grundlage.Entscheidungen);
        var ergebnis = grundlage.Ergebnis;
        // Ein von Hand eingetragener Vorgang ist keine Liste.
        var eigene = buch.Importe.Where(i => i.Quelle == Importdienst.SelbstEingetragen).SelectMany(i => i.Transaktionen).Select(t => t.Id).ToHashSet();
        var mitListe = zeilen.Handel.Select(h => h.Wallet).Concat(zeilen.Transaktionen.Where(t => !eigene.Contains(t.Id)).Select(t => t.Wallet)).ToHashSet();

        OffenerWeg? Punkt(OffenerWegArt art, string? vorgangId, DateTimeOffset zeit, string wallet, string symbol, decimal menge)
        {
            var wert = menge * kurse.Fuer(symbol);
            if (wert < Klaerung.Kleinigkeit)
                return null;
            var ortszeit = TimeZoneInfo.ConvertTime(zeit, Wien).DateTime;
            return new(art, vorgangId, DateOnly.FromDateTime(ortszeit), new TimeOnly(ortszeit.Hour, ortszeit.Minute), namen.Person(wallet), wallet, namen.Name(wallet), symbol, menge,
                wert is { } w ? Steuerregeln.AufCent(w) : null);
        }

        var reste = ergebnis.Bestand.Where(p => !mitListe.Contains(p.Wallet)).GroupBy(p => (p.Wallet, p.Symbol)).Select(g =>
        {
            var hier = ergebnis.Entstanden.Values.Where(p => p.Wallet == g.Key.Wallet && p.Symbol == g.Key.Symbol).Select(p => p.Id).ToHashSet();
            var zuletzt = ergebnis.Bewegungen.Where(b => (b.VonPostenId is { } v && hier.Contains(v)) || (b.NachPostenId is { } n && hier.Contains(n))).Max(b => b.Zeit);
            var menge = g.Sum(p => p.Menge);
            return Bestaetigt(buch, g.Key.Wallet, g.Key.Symbol, menge, Steuerregeln.Tag(zuletzt)) ? null
                : Punkt(OffenerWegArt.Rest, null, zuletzt.AddMinutes(1), g.Key.Wallet, g.Key.Symbol, menge);
        });
        var fehlt = ergebnis.Hinweise.Where(h => h.Code == HinweisCode.BestandReichtNicht)
            .Select(h => Punkt(OffenerWegArt.Fehlt, h.VorgangId, h.Zeit.AddMinutes(-1), h.Wallet, h.Symbol, h.Menge));
        return reste.Concat(fehlt).OfType<OffenerWeg>().OrderByDescending(w => w.Wert ?? decimal.MaxValue).ThenBy(w => w.Tag).ToList();
    }

    /// <summary>Die Person hat nach der letzten Bewegung nachgesehen, und die Coins waren da.</summary>
    private static bool Bestaetigt(Importbuch buch, string wallet, string symbol, decimal menge, DateOnly zuletzt)
        => buch.Staende.Where(s => s.Wallet == wallet && s.Tag >= zuletzt && s.Mengen.ContainsKey(symbol)).OrderBy(s => s.Tag).ThenBy(s => s.Zeit).LastOrDefault() is { } stand
            && Standdienst.Stimmt(stand.Mengen[symbol], menge);
}
