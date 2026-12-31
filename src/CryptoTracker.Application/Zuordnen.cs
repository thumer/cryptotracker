using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <summary>Eine Auswahl aus der Verkaufsplanung, die zu diesem Vorgang passt.</summary>
public sealed record Vorschlag(string VormerkungId, DateOnly Tag, IReadOnlyList<Zuordnung> Teile);

/// <param name="Gesucht">So viel ist zu verteilen; weniger als die Menge des Vorgangs, wenn Coins gefehlt haben.</param>
/// <param name="Freigabe">Altbestand darf hier nur mit ausdrücklicher Bestätigung gehen.</param>
/// <param name="NurHerkunft">Im Neubestand gilt der Durchschnittspreis: Eine andere Wahl darin ändert die Herkunft, nicht die Steuer.</param>
/// <param name="Eintrag">Die gültige Entscheidung; <c>null</c> bei der Standardregel.</param>
/// <param name="Verlauf">Alle Entscheidungen zu diesem Vorgang, die neueste zuerst.</param>
/// <param name="Festgeschrieben">Warum sich hier nichts mehr ändern lässt; <c>null</c>, wenn das Jahr offen ist.</param>
public sealed record Zuordnungsantwort(
    Vorgangszeile Vorgang, string Symbol, decimal Gesucht, bool Freigabe, bool NurHerkunft, IReadOnlyList<Postenwahl> Posten,
    Zuordnungseintrag? Eintrag, IReadOnlyList<Zuordnungseintrag> Verlauf, Vorschlag? Vorschlag, string? Festgeschrieben);

/// <param name="Gewinn">Nach § 27b, mit Verlusten ausgeglichen; <c>null</c>, wenn Kosten oder ein Kurs fehlen.</param>
public sealed record Jahreswirkung(string Person, int Jahr, decimal? GewinnVorher, decimal? GewinnNachher, decimal SteuerVorher, decimal SteuerNachher);

/// <summary>Wie sich der heutige Bestand verschiebt.</summary>
public sealed record Bestandswirkung(string Person, string Symbol, Topf Topf, decimal Vorher, decimal Nachher);

/// <param name="Teile">Nur bei einem Verkauf, einer Zahlung oder einem Tausch, der als Verkauf zählt.</param>
/// <param name="PasstNichtMehr">Spätere eigene Zuordnungen, deren Coins dann nicht mehr da wären.</param>
/// <param name="Festgeschrieben">Warum sich das nicht speichern lässt, weil es ein festgeschriebenes Jahr ändern würde; sonst <c>null</c>.</param>
public sealed record Wirkung(
    IReadOnlyList<Ergebnisteil> Teile, decimal? Gewinn, IReadOnlyList<Jahreswirkung> Jahre, IReadOnlyList<Bestandswirkung> Bestand,
    IReadOnlyList<Vorgangszeile> PasstNichtMehr, string? Festgeschrieben);

/// <summary>Zeigt, prüft und berechnet, welche Coins bei einem vergangenen Vorgang gegangen sind.</summary>
public static class Zuordnen
{
    public static Zuordnungsantwort? Zeige(Grundlage grundlage, string id)
    {
        if (!Waehlbar(grundlage, id) || Vorgangsliste.Finde(grundlage, id) is not { } zeile)
            return null;

        var lage = grundlage.Ergebnis.Entnahmen[id];
        var standard = grundlage.Buch.Gueltig(id) is null ? lage : grundlage.MitZuordnung(id, null).Ergebnis.Entnahmen[id];
        return new Zuordnungsantwort(
            zeile, lage.Symbol, Gesucht(lage), Freigabe(grundlage, id),
            Steuerregeln.Tag(zeile.Zeit) >= Steuerregeln.ErsterTagDurchschnittspreis && lage.Verfuegbar.Count(p => p.Topf == Topf.Neubestand) > 1,
            Postenwahl.Liste(grundlage.Ergebnis, new Walletnamen(grundlage.Entscheidungen), lage.Verfuegbar, Mengen(lage), Mengen(standard)),
            grundlage.Buch.Gueltig(id), grundlage.Buch.Eintraege.Where(e => e.VorgangId == id).Reverse().ToList(), Vorschlag(grundlage, id, lage),
            Jahressperre.FuerVorgang(grundlage, id));
    }

    /// <summary>Zu wählen gibt es nur etwas, wenn mehr da war, als gegangen ist, und zwar aus verschiedenen Posten.</summary>
    public static bool Waehlbar(Grundlage grundlage, string id)
        => grundlage.Ergebnis.Entnahmen.ContainsKey(id) && WarumOhneWahl(grundlage, id) is null;

    /// <returns><c>null</c>, wenn es etwas zu wählen gibt oder der Vorgang nichts entnimmt.</returns>
    public static OhneWahl? WarumOhneWahl(Grundlage grundlage, string id)
        => !grundlage.Ergebnis.Entnahmen.TryGetValue(id, out var lage) ? null
            : lage.Verfuegbar.Count == 0 ? OhneWahl.NichtsErfasst
            : lage.Verfuegbar.Sum(p => p.Menge) <= lage.Menge ? OhneWahl.AllesWeg
            : lage.Verfuegbar.Count == 1 ? OhneWahl.EinZugang
            : null;

    /// <summary>Prüft eine Eingabe. Ohne Freigabe geht kein Altbestand, außer er bleibt derselben Person oder es gab noch gar nichts anderes.</summary>
    public static (IReadOnlyList<Zuordnung> Teile, string? Fehler) Pruefe(
        Grundlage grundlage, string id, IReadOnlyList<Zuordnung> teile, bool altbestandFreigegeben)
    {
        if (!Waehlbar(grundlage, id))
            return ([], "Bei diesem Vorgang gibt es nichts zu wählen.");
        var lage = grundlage.Ergebnis.Entnahmen[id];
        return Wahlpruefung.Pruefe(lage.Verfuegbar, Gesucht(lage), teile, altbestandFreigegeben || !Freigabe(grundlage, id), lage.Zuerst);
    }

    /// <summary>Die Entscheidung zum Speichern; ohne Freigabe nie mit Altbestand, der gesperrt ist.</summary>
    public static (Zuordnungseintrag? Eintrag, string? Fehler) Entscheide(
        Grundlage grundlage, string id, IReadOnlyList<Zuordnung> eingabe, bool altbestandFreigegeben, string? begruendung, DateTimeOffset jetzt)
    {
        if (Jahressperre.FuerVorgang(grundlage, id) is { } gesperrt)
            return (null, gesperrt);
        var (teile, fehler) = Pruefe(grundlage, id, eingabe, altbestandFreigegeben);
        fehler ??= Festgeschrieben(grundlage, id, teile);
        return fehler is null ? (new Zuordnungseintrag(id, jetzt, teile, altbestandFreigegeben, Planen.Text(begruendung)), null) : (null, fehler);
    }

    /// <summary>Zurück zur Standardregel; auch das darf kein festgeschriebenes Jahr ändern.</summary>
    public static (Zuordnungseintrag? Eintrag, string? Fehler) Hebeauf(Grundlage grundlage, string id, DateTimeOffset jetzt)
        => Festgeschrieben(grundlage, id, null) is { } fehler ? (null, fehler) : (new Zuordnungseintrag(id, jetzt, null, false, null), null);

    private static string? Festgeschrieben(Grundlage grundlage, string id, IReadOnlyList<Zuordnung>? teile)
        => Jahressperre.FuerVorgang(grundlage, id) ?? Jahressperre.Beruehrt(grundlage, grundlage.MitZuordnung(id, teile));

    /// <summary>Rechnet alles mit der anderen Wahl durch, ohne etwas zu speichern.</summary>
    /// <param name="teile">Geprüfte Teile; <c>null</c> für die Standardregel.</param>
    public static Wirkung Berechne(Grundlage vorher, string id, IReadOnlyList<Zuordnung>? teile)
    {
        var nachher = vorher.MitZuordnung(id, teile);
        var realisiert = nachher.Ergebnis.Realisierungen.Where(r => r.VorgangId == id).ToList();
        var schonVorher = Unpassend(vorher);
        return new Wirkung(
            realisiert.Select(Ergebnisteil.Aus).ToList(),
            realisiert.Any(r => r.Behandlung != Behandlung.Steuerfrei && r.Gewinn is null)
                ? null
                : realisiert.Where(r => r.Behandlung != Behandlung.Steuerfrei).Sum(r => r.Gewinn),
            Jahre(vorher.Ergebnis, nachher.Ergebnis), Bestand(vorher, nachher),
            Unpassend(nachher).Where(v => v != id && !schonVorher.Contains(v)).Select(v => Vorgangsliste.Finde(nachher, v)!).ToList(),
            Jahressperre.FuerVorgang(vorher, id) ?? Jahressperre.Beruehrt(vorher, nachher));
    }

    private static HashSet<string> Unpassend(Grundlage grundlage)
        => grundlage.Ergebnis.Hinweise.Where(h => h.Code == HinweisCode.ZuordnungPasstNicht).Select(h => h.VorgangId).ToHashSet();

    private static List<Jahreswirkung> Jahre(Ergebnis vorher, Ergebnis nachher)
    {
        static decimal? Gewinn(Jahresergebnis j) => j.Vollstaendig ? j.Kz172 + j.Kz174 - j.Kz176 : null;
        return vorher.Realisierungen.Concat(nachher.Realisierungen).Select(r => (r.Person, r.Tag.Year)).Distinct()
            .OrderBy(x => x.Year).ThenBy(x => x.Person, StringComparer.Ordinal)
            .Select(x => (x.Person, x.Year, Vorher: Jahresergebnis.Berechne(vorher, x.Person, x.Year), Nachher: Jahresergebnis.Berechne(nachher, x.Person, x.Year)))
            .Where(x => Gewinn(x.Vorher) != Gewinn(x.Nachher) || x.Vorher.OffeneSteuer != x.Nachher.OffeneSteuer)
            .Select(x => new Jahreswirkung(x.Person, x.Year, Gewinn(x.Vorher), Gewinn(x.Nachher), x.Vorher.OffeneSteuer, x.Nachher.OffeneSteuer))
            .ToList();
    }

    private static List<Bestandswirkung> Bestand(Grundlage vorher, Grundlage nachher)
    {
        var namen = new Walletnamen(vorher.Entscheidungen);
        Dictionary<(string, string, Topf), decimal> Summen(Grundlage g)
            => g.Ergebnis.Bestand.GroupBy(p => (namen.Person(p.Wallet), p.Symbol, p.Topf)).ToDictionary(x => x.Key, x => x.Sum(p => p.Menge));
        var (a, b) = (Summen(vorher), Summen(nachher));
        return a.Keys.Union(b.Keys)
            .Select(k => new Bestandswirkung(k.Item1, k.Item2, k.Item3, a.GetValueOrDefault(k), b.GetValueOrDefault(k)))
            .Where(w => Math.Abs(w.Vorher - w.Nachher) > 0.00000001m)
            .OrderBy(w => w.Person, StringComparer.Ordinal).ThenBy(w => w.Symbol, StringComparer.Ordinal).ThenBy(w => w.Topf)
            .ToList();
    }

    /// <summary>Vor dem Stichtag gab es nur Altbestand, und im eigenen Wallet bleibt er Altbestand; sonst ist er gesperrt.</summary>
    private static bool Freigabe(Grundlage grundlage, string id)
    {
        var vorgang = grundlage.Uebernahme.Vorgaenge.First(v => v.Id == id);
        if (Steuerregeln.TopfFuer(vorgang.Zeit) == Topf.Altbestand)
            return false;
        var namen = new Walletnamen(grundlage.Entscheidungen);
        return vorgang is not Transfer t || namen.Person(t.VonWallet) != namen.Person(t.NachWallet);
    }

    /// <summary>Sucht eine Planung, deren Coins jetzt da sind, auch wenn sie seither in ein anderes Wallet gewandert sind.</summary>
    private static Vorschlag? Vorschlag(Grundlage grundlage, string id, Entnahmelage lage)
    {
        var vorgang = grundlage.Uebernahme.Vorgaenge.First(v => v.Id == id);
        if (vorgang is Abgang || grundlage.Buch.Gueltig(id) is not null)
            return null;
        foreach (var plan in grundlage.Buch.Vormerkungen.Where(v => v.Symbol == lage.Symbol && Steuerregeln.Tag(v.Zeit) <= Steuerregeln.Tag(vorgang.Zeit)).Reverse())
        {
            var rest = Gesucht(lage);
            var teile = new List<Zuordnung>();
            foreach (var teil in plan.Teile)
            {
                var offen = teil.Menge;
                foreach (var p in lage.Verfuegbar.Where(p => Weg.StammtAus(p.Id, teil.PostenId)))
                {
                    var nimm = Math.Min(p.Menge, Math.Min(offen, rest));
                    if (nimm <= 0m)
                        continue;
                    teile.Add(new Zuordnung(p.Id, nimm));
                    offen -= nimm;
                    rest -= nimm;
                }
            }

            if (teile.Count > 0)
                return new Vorschlag(plan.Id, Steuerregeln.Tag(plan.Zeit), teile);
        }

        return null;
    }

    private static decimal Gesucht(Entnahmelage lage) => Math.Min(lage.Menge, lage.Verfuegbar.Sum(p => p.Menge));

    private static Dictionary<string, decimal> Mengen(Entnahmelage lage) => lage.Genommen.ToDictionary(p => p.Id, p => p.Menge);
}
