using CryptoTracker.Application.Import;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application;

public enum KlaerungArt { NichtEingeordnet, BestandReichtNicht, HerkunftUnbelegt, VerbleibUnbekannt, KursFehlt, ZuordnungPasstNicht, AltbestandVerwendet }

/// <param name="Betroffen">So viele Euro hängen heute daran; <c>null</c>, wenn es sich nicht sagen lässt.</param>
public sealed record Klaerpunkt(
    KlaerungArt Art, string VorgangId, DateOnly Tag, string Person, string Walletname, string Symbol, decimal Menge, decimal? Betroffen, string? Notiz)
{
    /// <summary>Nur bei <see cref="KlaerungArt.NichtEingeordnet"/>: Es kam etwas dazu, sonst ging etwas weg.</summary>
    public bool? Eingang { get; init; }
}

/// <summary>Ein Ein- oder Ausgang, den die Person hier eingeordnet hat.</summary>
/// <param name="Gegenwallet">Statt einer Einstufung: das eigene Wallet auf der anderen Seite.</param>
public sealed record Einordnung(
    string VorgangId, DateOnly Tag, string Person, string Walletname, string Symbol, decimal Menge, bool Eingang, Einstufung? Einstufung, string? Gegenwallet);

public sealed record Notizpunkt(string Titel, string Text);

/// <param name="Notizen">Von einer Person festgehalten.</param>
/// <param name="Offen">Davon hängt merklich etwas ab: ein heutiger Bestand oder eine Steuer.</param>
/// <param name="Eingeordnet">Eigene Entscheidungen; sie lassen sich wieder öffnen.</param>
/// <param name="OffeneWege">Was hier steht, steht nicht zugleich bei <paramref name="Offen"/> oder <paramref name="Erledigt"/>.</param>
/// <param name="Erledigt">Ohne Folgen; steht nur da, damit nichts verschwiegen wird.</param>
public sealed record Klaerungsantwort(
    IReadOnlyList<Notizpunkt> Notizen, IReadOnlyList<Klaerpunkt> Offen, IReadOnlyList<Klaerpunkt> Erledigt, IReadOnlyList<string> FehlendeKurse, IReadOnlyList<Einordnung> Eingeordnet,
    IReadOnlyList<OffenerWeg> OffeneWege)
{
    /// <summary>Von einer Person abgehakt.</summary>
    public IReadOnlyList<Notizpunkt> ErledigteNotizen { get; init; } = [];
}

public static class Klaerung
{
    /// <summary>Darunter ist es eine Kleinigkeit, um die sich niemand kümmern muss.</summary>
    public const decimal Kleinigkeit = 5m;

    public static Klaerungsantwort Erstelle(Grundlage grundlage, Kursliste kurse, Importbuch? buch = null, Daten? zeilen = null)
    {
        var namen = new Walletnamen(grundlage.Entscheidungen);
        var ergebnis = grundlage.Ergebnis;
        var vorgaenge = grundlage.Uebernahme.Vorgaenge.ToDictionary(v => v.Id);

        // Je Anfang ohne Beleg: der heutige Wert der Coins, die genau daraus stammen, und was davon zu versteuern war.
        // Belegte Coins, die im selben Vorgang mitgegangen sind, haben einen anderen Anfang und zählen nicht.
        var betroffen = new Dictionary<string, decimal?>();
        foreach (var (postenId, betrag) in ergebnis.Bestand.Select(p => (p.Id, p.Menge * kurse.Fuer(p.Symbol)))
                     .Concat(ergebnis.Realisierungen.Where(r => r.Behandlung != Behandlung.Steuerfrei)
                         .Select(r => (r.PostenId, r.Gewinn is { } g ? Math.Abs(g) : (decimal?)null))))
        {
            var vorgangId = Anfang(ergebnis, postenId).VorgangId;
            betroffen[vorgangId] = betroffen.TryGetValue(vorgangId, out var bisher) ? bisher + betrag : betrag;
        }
        var ohneErgebnis = ergebnis.Realisierungen
            .Where(r => r.Behandlung == Behandlung.Kryptoeinkunft && r.Gewinn is null).Select(r => r.VorgangId)
            .Concat(ergebnis.Bestand.Where(p => p.Topf == Topf.Neubestand && p.Anschaffungskosten is null).Select(p => p.VorgangId))
            .ToHashSet();

        var klaerfaelle = grundlage.Uebernahme.Klaerfaelle.Select(k => Uebernehmer.TransaktionId(k.Zeile.Id)).ToHashSet();
        var offen = new List<Klaerpunkt>();
        var erledigt = new List<Klaerpunkt>();

        foreach (var k in grundlage.Uebernahme.Klaerfaelle)
            offen.Add(new Klaerpunkt(
                KlaerungArt.NichtEingeordnet, Uebernehmer.TransaktionId(k.Zeile.Id), Steuerregeln.Tag(k.Zeile.Zeit),
                namen.Person(k.Zeile.Wallet), namen.Name(k.Zeile.Wallet), k.Zeile.Symbol, k.Zeile.Menge, null, k.Zeile.Kommentar) { Eingang = k.Zeile.Eingang });

        // Ein Verkauf gegen Euro, für den die Standardregel an den Altbestand musste, wartet auf eine Bestätigung.
        // Tausche und Zahlungen sind geschehen und zu klein, um dafür Aufgaben zu erzeugen.
        var altVerkauft = ergebnis.Realisierungen.Where(r => r.Topf == Topf.Altbestand && r.Art == RealisierungArt.Verkauf)
            .GroupBy(r => r.VorgangId).ToDictionary(g => g.Key, g => g.Sum(r => r.Erloes ?? 0m));

        foreach (var h in ergebnis.Hinweise.Where(h => !klaerfaelle.Contains(h.VorgangId)))
        {
            var punkt = new Klaerpunkt(
                Art(h.Code), h.VorgangId, Steuerregeln.Tag(h.Zeit), namen.Person(h.Wallet), namen.Name(h.Wallet), h.Symbol, h.Menge,
                h.Code == HinweisCode.AltbestandVerwendet ? altVerkauft.GetValueOrDefault(h.VorgangId)
                    : betroffen.TryGetValue(h.VorgangId, out var b) ? b is { } wert ? Steuerregeln.AufCent(wert) : null : 0m,
                vorgaenge.GetValueOrDefault(h.VorgangId)?.Notiz);
            var zaehlt = h.Code switch
            {
                HinweisCode.BestandReichtNicht or HinweisCode.HerkunftUnbelegt
                    // Hat der heutige Coin keinen Kurs, entscheidet der Wert dessen, was gefehlt hat.
                    => (punkt.Betroffen ?? h.Menge * kurse.Fuer(h.Symbol)) is null or >= Kleinigkeit,
                HinweisCode.KursFehlt => ohneErgebnis.Contains(h.VorgangId),
                HinweisCode.ZuordnungPasstNicht => true,
                HinweisCode.AltbestandVerwendet => punkt.Betroffen >= Kleinigkeit,
                _ => false
            };
            (zaehlt ? offen : erledigt).Add(punkt);
        }

        var wege = buch is null || zeilen is null ? [] : OffeneWege.Finde(grundlage, kurse, buch, zeilen);
        var fehlt = wege.Select(w => w.VorgangId).OfType<string>().ToHashSet();
        foreach (var liste in new[] { offen, erledigt })
            liste.RemoveAll(p => p.Art == KlaerungArt.BestandReichtNicht && fehlt.Contains(p.VorgangId));

        return new Klaerungsantwort(
            grundlage.Entscheidungen.OffenePunkte.Select(o => new Notizpunkt(o.Titel, o.Text)).ToList(),
            offen.OrderByDescending(p => p.Tag).ToList(), erledigt.OrderByDescending(p => p.Tag).ToList(),
            grundlage.FehlendeKurse.Select(f => $"{f.Symbol} am {f.Tag:dd.MM.yyyy}").ToList(),
            buch is null || zeilen is null ? [] : zeilen.Transaktionen.Where(t => buch.Einstufungen.ContainsKey(t.Id) || buch.Gegenwallets.ContainsKey(t.Id))
                .OrderByDescending(t => t.Zeit)
                .Select(t => new Einordnung(
                    Uebernehmer.TransaktionId(t.Id), Steuerregeln.Tag(t.Zeit), namen.Person(t.Wallet), namen.Name(t.Wallet), t.Symbol, t.Menge, t.Eingang,
                    buch.Einstufungen.TryGetValue(t.Id, out var e) ? e : null, buch.Gegenwallets.GetValueOrDefault(t.Id) is { } w ? $"{namen.Name(w)} ({namen.Person(w)})" : null))
                .ToList(), wege)
        {
            ErledigteNotizen = grundlage.Entscheidungen.ErledigtePunkte.Select(o => new Notizpunkt(o.Titel, o.Text)).ToList()
        };
    }

    private static Posten Anfang(Ergebnis ergebnis, string postenId)
    {
        var posten = ergebnis.Entstanden[postenId];
        while (posten.VorgaengerId is { } vorher)
            posten = ergebnis.Entstanden[vorher];
        return posten;
    }

    private static KlaerungArt Art(HinweisCode code) => code switch
    {
        HinweisCode.BestandReichtNicht => KlaerungArt.BestandReichtNicht,
        HinweisCode.AltbestandVerwendet => KlaerungArt.AltbestandVerwendet,
        HinweisCode.KursFehlt => KlaerungArt.KursFehlt,
        HinweisCode.ZuordnungPasstNicht => KlaerungArt.ZuordnungPasstNicht,
        HinweisCode.HerkunftUnbelegt => KlaerungArt.HerkunftUnbelegt,
        _ => KlaerungArt.VerbleibUnbekannt
    };
}
