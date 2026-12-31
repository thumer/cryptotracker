using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application.Import;

/// <summary>
/// Eine Person sagt: Aus diesem Zeitraum ist alles da. Aus den Zeilen allein lässt sich das nicht ablesen,
/// denn eine Liste über drei Jahre kann aus einem einzigen Eintrag bestehen.
/// </summary>
/// <param name="ImportId">Der Import, bei dem es angegeben wurde; <c>null</c>, wenn es nachgetragen ist.</param>
public sealed record Zeitraumangabe(string Id, string Wallet, DateOnly Von, DateOnly Bis, string? ImportId);

public sealed record Zeitraum(DateOnly Von, DateOnly Bis);

/// <param name="Eintraege">So viele Einträge gibt es aus dieser Zeit schon; ob es alle sind, hat noch niemand gesagt.</param>
public sealed record Luecke(DateOnly Von, DateOnly Bis, int Eintraege);

/// <param name="Monat">Der erste Tag des Monats.</param>
public sealed record Monatszahl(DateOnly Monat, int Eintraege);

/// <summary>Was von einem Wallet schon da ist und was noch fehlt.</summary>
/// <param name="Beginn">Ab hier wird gezählt: der erste Eintrag oder die früheste Angabe. <c>null</c>, wenn es beides nicht gibt.</param>
/// <param name="OhneListe">Für dieses Wallet gibt es nichts zum Einlesen, etwa bei einem Ledger; Lücken zählen dann nicht.</param>
/// <param name="Monate">Nur Monate mit Einträgen.</param>
public sealed record Walletabdeckung(
    string Wallet, string Anzeige, string Person, DateOnly? Beginn, bool OhneListe,
    IReadOnlyList<Zeitraum> Vollstaendig, IReadOnlyList<Luecke> Luecken, IReadOnlyList<Monatszahl> Monate, IReadOnlyList<Zeitraumangabe> Angaben);

/// <param name="Beginn">Der früheste Beginn aller Wallets.</param>
public sealed record Abdeckung(DateOnly? Beginn, DateOnly Heute, IReadOnlyList<Walletabdeckung> Wallets);

/// <summary>Welche Zeiträume eingelesen sind und wo etwas fehlt.</summary>
public static class Zeitraeume
{
    public static Abdeckung Uebersicht(Entscheidungen e, Daten zeilen, Importbuch buch, DateOnly heute)
    {
        var namen = new Walletnamen(e);
        var tage = zeilen.Handel.Select(h => (h.Wallet, Tag: Steuerregeln.Tag(h.Zeit))).Concat(zeilen.Transaktionen.Select(t => (t.Wallet, Tag: Steuerregeln.Tag(t.Zeit))))
            .ToLookup(x => x.Wallet, x => x.Tag);
        var wallets = e.Wallets.Select(w =>
        {
            var eintraege = tage[w.Name].Order().ToList();
            var angaben = buch.Zeitraeume.Where(z => z.Wallet == w.Name).OrderBy(z => z.Von).ThenBy(z => z.Bis).ToList();
            var vollstaendig = Vereine(angaben.Select(a => new Zeitraum(a.Von, a.Bis)));
            DateOnly? beginn = eintraege.Count == 0 && angaben.Count == 0 ? null : eintraege.Take(1).Concat(angaben.Take(1).Select(a => a.Von)).Min();
            var ohneListe = buch.OhneListe.Contains(w.Name);
            return new Walletabdeckung(w.Name, namen.Name(w.Name), w.Person, beginn, ohneListe, vollstaendig,
                beginn is { } b && !ohneListe ? Luecken(b, heute, vollstaendig, eintraege) : [],
                eintraege.GroupBy(t => new DateOnly(t.Year, t.Month, 1)).Select(g => new Monatszahl(g.Key, g.Count())).ToList(), angaben);
        }).ToList();
        return new Abdeckung(wallets.Select(w => w.Beginn).Min(), heute, wallets);
    }

    /// <summary>Fasst zusammen, was sich überschneidet oder Tag an Tag anschließt.</summary>
    public static IReadOnlyList<Zeitraum> Vereine(IEnumerable<Zeitraum> zeitraeume)
    {
        var ergebnis = new List<Zeitraum>();
        foreach (var z in zeitraeume.OrderBy(z => z.Von))
            if (ergebnis.Count > 0 && z.Von <= ergebnis[^1].Bis.AddDays(1))
                ergebnis[^1] = ergebnis[^1] with { Bis = z.Bis > ergebnis[^1].Bis ? z.Bis : ergebnis[^1].Bis };
            else
                ergebnis.Add(z);
        return ergebnis;
    }

    private static List<Luecke> Luecken(DateOnly beginn, DateOnly heute, IReadOnlyList<Zeitraum> vollstaendig, List<DateOnly> eintraege)
    {
        var luecken = new List<Luecke>();
        var ab = beginn;
        foreach (var z in vollstaendig)
        {
            Merke(ab, z.Von.AddDays(-1));
            ab = z.Bis.AddDays(1);
        }
        Merke(ab, heute);
        return luecken;

        void Merke(DateOnly von, DateOnly bis)
        {
            if (von <= bis)
                luecken.Add(new Luecke(von, bis, eintraege.Count(t => t >= von && t <= bis)));
        }
    }
}
