using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application.Import;

public enum Zeilenzustand { Neu, Vorhanden, Pruefen, Ausgelassen }

/// <param name="Grund">Ein Satz, warum die Zeile nicht einfach neu ist.</param>
/// <param name="Vorhanden">Die Bewegung, die es schon gibt.</param>
public sealed record Abgeglichen(Fund Fund, Zeilenzustand Zustand, string? Grund, Transaktionszeile? Vorhanden = null);

/// <summary>
/// Vergleicht gelesene Zeilen mit denen, die es im selben Wallet schon gibt. Jede vorhandene Zeile zählt nur einmal:
/// Zwei gleiche Käufe in einer Datei sind zwei Käufe, auch wenn einer davon schon da ist.
/// </summary>
public static class Abgleich
{
    /// <summary>So weit liegen Antrag, Versand und Gutschrift derselben Bewegung in den Listen einer Börse auseinander.</summary>
    private static readonly TimeSpan Bewegungsfenster = TimeSpan.FromHours(1);
    private static readonly TimeSpan Handelsfenster = TimeSpan.FromMinutes(2);
    /// <summary>Darüber hinaus kann noch eine falsch gelesene Zeitzone dahinterstecken.</summary>
    private static readonly TimeSpan Verdachtsfenster = TimeSpan.FromHours(3);

    public static IReadOnlyList<Abgeglichen> Vergleiche(IReadOnlyList<Fund> funde, Daten vorhanden)
    {
        var ergebnis = new Abgeglichen?[funde.Count];
        for (var i = 0; i < funde.Count; i++)
            if (funde[i].Ausgelassen is { } grund)
                ergebnis[i] = new Abgeglichen(funde[i], Zeilenzustand.Ausgelassen, grund);

        Bewegungen(funde, vorhanden.Transaktionen, ergebnis);
        Handel(funde, vorhanden.Handel, ergebnis);

        return funde.Select((f, i) => ergebnis[i] ?? new Abgeglichen(f, f.Vorbehalt is null ? Zeilenzustand.Neu : Zeilenzustand.Pruefen, f.Vorbehalt)).ToList();
    }

    private static void Bewegungen(IReadOnlyList<Fund> funde, IReadOnlyList<Transaktionszeile> vorhanden, Abgeglichen?[] ergebnis)
    {
        var frei = vorhanden.ToHashSet(ReferenceEqualityComparer.Instance);
        var jeCoin = vorhanden.ToLookup(v => (v.Symbol, v.Eingang));
        var offen = Enumerable.Range(0, funde.Count).Where(i => ergebnis[i] is null && funde[i].Bewegung is not null).ToList();

        void Runde(Func<Transaktionszeile, Transaktionszeile, bool> passt, Func<Transaktionszeile, Transaktionszeile, (Zeilenzustand, string?)> urteil)
        {
            var paare = offen
                .SelectMany(i => jeCoin[(funde[i].Bewegung!.Symbol, funde[i].Bewegung!.Eingang)].Where(v => passt(funde[i].Bewegung!, v)).Select(v => (i, v)))
                .OrderBy(p => (funde[p.i].Zeit - p.v.Zeit).Duration()).ThenBy(p => p.i).ToList();
            foreach (var (i, v) in paare)
            {
                if (ergebnis[i] is not null || !frei.Remove(v))
                    continue;
                var (zustand, grund) = urteil(funde[i].Bewegung!, v);
                ergebnis[i] = new Abgeglichen(funde[i], zustand, grund, zustand == Zeilenzustand.Vorhanden ? v : null);
            }
            offen.RemoveAll(i => ergebnis[i] is not null);
        }

        // Eine Überweisung kann mehrere Beträge haben; deshalb zählt der Hash zuerst zusammen mit der Menge.
        Runde((a, b) => Hash(a) is { } h && h == Hash(b) && MengeGleich(a, b), (_, _) => (Zeilenzustand.Vorhanden, null));
        Runde((a, b) => !HashVerschieden(a, b) && MengeGleich(a, b) && Abstand(a.Zeit, b.Zeit) <= Bewegungsfenster, (_, _) => (Zeilenzustand.Vorhanden, null));
        Runde((a, b) => Hash(a) is { } h && h == Hash(b), (a, b) => (Zeilenzustand.Vorhanden, $"Hier steht dieselbe Überweisung mit {Zahl(b.Menge)} statt {Zahl(a.Menge)} {a.Symbol}."));
        Runde((a, b) => !HashVerschieden(a, b) && MengeGleich(a, b) && Abstand(a.Zeit, b.Zeit) <= Verdachtsfenster,
            (a, b) => (Zeilenzustand.Pruefen, $"Gleich viel gibt es schon {Davor(a.Zeit, b.Zeit)}. Ist es dieselbe Bewegung?"));
    }

    private static void Handel(IReadOnlyList<Fund> funde, IReadOnlyList<Handelszeile> vorhanden, Abgeglichen?[] ergebnis)
    {
        var frei = vorhanden.ToHashSet(ReferenceEqualityComparer.Instance);
        var jePaar = vorhanden.ToLookup(v => (v.VonSymbol, v.NachSymbol));
        var offen = Enumerable.Range(0, funde.Count).Where(i => ergebnis[i] is null && funde[i].Handel is not null).ToList();

        void Einzeln(TimeSpan fenster, Zeilenzustand zustand, Func<Fund, Handelszeile, string?> grund)
        {
            foreach (var (i, v) in offen
                         .SelectMany(i => jePaar[(funde[i].Handel!.VonSymbol, funde[i].Handel!.NachSymbol)]
                             .Where(v => Gleich(funde[i].Handel!.VonMenge, v.VonMenge) && Gleich(funde[i].Handel!.NachMenge, v.NachMenge) && Abstand(funde[i].Zeit, v.Zeit) <= fenster)
                             .Select(v => (i, v)))
                         .OrderBy(p => Abstand(funde[p.i].Zeit, p.v.Zeit)).ThenBy(p => p.i).ToList())
                if (ergebnis[i] is null && frei.Remove(v))
                    ergebnis[i] = new Abgeglichen(funde[i], zustand, grund(funde[i], v));
            offen.RemoveAll(i => ergebnis[i] is not null);
        }

        Einzeln(Handelsfenster, Zeilenzustand.Vorhanden, (_, _) => null);

        // Eine Liste zeigt jede Teilausführung, eine andere nur die Summe: Was zeitlich zusammenhängt, wird als Ganzes verglichen.
        foreach (var paar in offen.GroupBy(i => (funde[i].Handel!.VonSymbol, funde[i].Handel!.NachSymbol)).ToList())
        {
            var alle = paar.Select(i => (Zeit: funde[i].Zeit, Nr: i, Zeile: funde[i].Handel!))
                .Concat(jePaar[paar.Key].Where(frei.Contains).Select(v => (v.Zeit, Nr: -1, Zeile: v))).OrderBy(x => x.Zeit).ToList();
            foreach (var gruppe in Gruppen(alle, x => x.Zeit, Handelsfenster))
            {
                var gelesen = gruppe.Where(x => x.Nr >= 0).ToList();
                var da = gruppe.Where(x => x.Nr < 0).ToList();
                if (gelesen.Count == 0 || da.Count == 0)
                    continue;
                var gleich = Gleich(gelesen.Sum(x => x.Zeile.VonMenge), da.Sum(x => x.Zeile.VonMenge)) && Gleich(gelesen.Sum(x => x.Zeile.NachMenge), da.Sum(x => x.Zeile.NachMenge));
                foreach (var x in gelesen)
                    ergebnis[x.Nr] = gleich
                        ? new Abgeglichen(funde[x.Nr], Zeilenzustand.Vorhanden, null)
                        : new Abgeglichen(funde[x.Nr], Zeilenzustand.Pruefen, $"Um dieselbe Zeit gibt es schon einen Tausch von {x.Zeile.VonSymbol} in {x.Zeile.NachSymbol}, aber mit einer anderen Menge.");
                foreach (var x in da)
                    frei.Remove(x.Zeile);
            }
        }
        offen.RemoveAll(i => ergebnis[i] is not null);

        Einzeln(Verdachtsfenster, Zeilenzustand.Pruefen, (f, v) => $"Genau diesen Tausch gibt es schon {Davor(f.Zeit, v.Zeit)}. Ist es derselbe?");
    }

    /// <summary>Teilt zeitlich geordnete Einträge überall dort, wo die Pause länger ist als erlaubt.</summary>
    public static IEnumerable<List<T>> Gruppen<T>(IEnumerable<T> geordnet, Func<T, DateTimeOffset> zeit, TimeSpan pause)
    {
        List<T> gruppe = [];
        foreach (var x in geordnet)
        {
            if (gruppe.Count > 0 && zeit(x) - zeit(gruppe[^1]) > pause)
            {
                yield return gruppe;
                gruppe = [];
            }
            gruppe.Add(x);
        }
        if (gruppe.Count > 0)
            yield return gruppe;
    }

    /// <summary>Manche Listen nennen die Menge mit, andere ohne Gebühr.</summary>
    private static bool MengeGleich(Transaktionszeile a, Transaktionszeile b) => Gleich(a.Menge, b.Menge) || Gleich(a.Netto, b.Netto);

    /// <summary>Exporte schneiden nach acht Stellen ab oder runden sehr große Mengen.</summary>
    private static bool Gleich(decimal a, decimal b) => Math.Abs(a - b) <= Math.Max(0.00000001m, Math.Abs(a) * 0.0000001m);

    private static TimeSpan Abstand(DateTimeOffset a, DateTimeOffset b) => (a - b).Duration();

    private static bool HashVerschieden(Transaktionszeile a, Transaktionszeile b) => Hash(a) is { } x && Hash(b) is { } y && x != y;

    /// <summary>Dieselbe Überweisung heißt einmal „0xAB…“ und einmal „ab…“, einmal „Internal transfer 1“ und einmal „Off-chain transfer 1“.</summary>
    private static string? Hash(Transaktionszeile t)
    {
        if (string.IsNullOrWhiteSpace(t.TransactionId))
            return null;
        var hash = t.TransactionId.Trim().Split(' ')[^1].ToLowerInvariant();
        return hash.StartsWith("0x", StringComparison.Ordinal) ? hash[2..] : hash;
    }

    private static string Zahl(decimal menge) => menge.ToString("#,##0.########", Deutsch);
    private static string Davor(DateTimeOffset neu, DateTimeOffset vorhanden) => $"{Math.Round(Abstand(neu, vorhanden).TotalMinutes)} Minuten {(vorhanden < neu ? "davor" : "danach")}";
    private static readonly System.Globalization.CultureInfo Deutsch = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
}
