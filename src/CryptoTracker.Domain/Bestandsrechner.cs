namespace CryptoTracker.Domain;

/// <summary>
/// Spielt alle Vorgänge der Reihe nach ab und führt dabei jeden Posten mit Topf, Kosten und Herkunft.
/// Dieselben Vorgänge und Zuordnungen ergeben immer dasselbe Ergebnis.
/// </summary>
public sealed class Bestandsrechner
{
    private readonly Dictionary<string, Wallet> _wallets;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<Zuordnung>> _zuordnungen;
    private readonly Dictionary<(string Wallet, string Symbol), List<Posten>> _bestand = [];
    private readonly List<Realisierung> _realisierungen = [];
    private readonly List<LaufendeEinkunft> _laufend = [];
    private readonly List<Bewegung> _bewegungen = [];
    private readonly Dictionary<string, Posten> _entstanden = [];
    private readonly List<Uebergabe> _uebergaben = [];
    private readonly List<Hinweis> _hinweise = [];
    private readonly Dictionary<string, Entnahmelage> _entnahmen = [];

    private Bestandsrechner(IEnumerable<Wallet> wallets, IReadOnlyDictionary<string, IReadOnlyList<Zuordnung>>? zuordnungen)
    {
        _wallets = wallets.ToDictionary(w => w.Name);
        _zuordnungen = zuordnungen ?? new Dictionary<string, IReadOnlyList<Zuordnung>>();
    }

    public static Ergebnis Berechne(
        IEnumerable<Wallet> wallets,
        IEnumerable<Vorgang> vorgaenge,
        IReadOnlyDictionary<string, IReadOnlyList<Zuordnung>>? zuordnungen = null)
    {
        var rechner = new Bestandsrechner(wallets, zuordnungen);
        var reihe = vorgaenge
            .OrderBy(v => v.Zeit)
            .ThenBy(v => v is Kauf or Zugang ? 0 : v is Transfer ? 1 : 2)
            .ThenBy(v => v.Id, StringComparer.Ordinal);
        foreach (var vorgang in reihe)
            rechner.Verarbeite(vorgang);

        return new Ergebnis(
            rechner._bestand.Values.SelectMany(p => p)
                .OrderBy(p => p.Wallet, StringComparer.Ordinal).ThenBy(p => p.Symbol, StringComparer.Ordinal).ThenBy(p => p.Angeschafft)
                .ToList(),
            rechner._realisierungen, rechner._laufend, rechner._bewegungen, rechner._entstanden, rechner._uebergaben, rechner._hinweise,
            rechner._entnahmen);
    }

    private void Verarbeite(Vorgang vorgang)
    {
        switch (vorgang)
        {
            case Kauf k:
                LegeAn(k, k.Wallet, k.Symbol, k.Menge, k.KostenEur, k.KostenEur);
                break;
            case Zugang z:
                BucheZugang(z);
                break;
            case Verkauf v:
                BucheVerkauf(v);
                break;
            case Tausch t:
                BucheTausch(t);
                break;
            case Transfer t:
                BucheTransfer(t);
                break;
            case Abgang a:
                BucheAbgang(a);
                break;
            default:
                throw new NotSupportedException(vorgang.GetType().Name);
        }
    }

    private void BucheZugang(Zugang z)
    {
        switch (z.Art)
        {
            case ZugangArt.LaufendeEinkunft:
                if (z.WertEur is null)
                    Melde(HinweisCode.KursFehlt, z, z.Wallet, z.Symbol, z.Menge);
                _laufend.Add(new LaufendeEinkunft(z.Id, Person(z.Wallet), Steuerregeln.Tag(z.Zeit), z.Symbol, z.Menge, Cent(z.WertEur)));
                LegeAn(z, z.Wallet, z.Symbol, z.Menge, z.WertEur, 0m);
                break;
            case ZugangArt.Unbelegt:
                LegeUnbelegtAn(z, z.Id, z.Wallet, z.Symbol, z.Menge);
                break;
            default:
                LegeAn(z, z.Wallet, z.Symbol, z.Menge, 0m, 0m);
                break;
        }
    }

    private void BucheVerkauf(Verkauf v)
    {
        var teile = Entnimm(v, v.Wallet, v.Symbol, v.Menge, Topf.Neubestand, meldeAltbestand: true);
        if (v.ErloesEur is null)
            Melde(HinweisCode.KursFehlt, v, v.Wallet, v.Symbol, v.Menge);
        Realisiere(v, v.Wallet, v.Zahlung ? RealisierungArt.Zahlung : RealisierungArt.Verkauf, teile, v.Menge, v.ErloesEur, v.KestAbgezogen);
        foreach (var teil in teile)
            Bewege(v, v.Zahlung ? BewegungArt.Zahlung : BewegungArt.Verkauf, teil, null);
    }

    private void BucheTausch(Tausch t)
    {
        var teile = Entnimm(t, t.Wallet, t.Symbol, t.Menge, Topf.Neubestand, meldeAltbestand: !t.Umstellung);
        var neutral = Steuerregeln.Tag(t.Zeit) >= Steuerregeln.ErsterTagKryptobesteuerung;
        var realisiert = teile.Where(p => !t.Umstellung && (!neutral || p.Topf == Topf.Altbestand)).ToList();
        Realisiere(t, t.Wallet, RealisierungArt.Tausch, realisiert, t.Menge, t.MarktwertEur, false);

        foreach (var teil in teile)
        {
            var anteil = teil.Menge / t.Menge;
            var weitergefuehrt = t.Umstellung || (neutral && teil.Topf == Topf.Neubestand);
            var kosten = weitergefuehrt ? teil.Anschaffungskosten : t.MarktwertEur * anteil;
            var angeschafft = weitergefuehrt ? teil.Angeschafft : t.Zeit;
            var topf = Steuerregeln.TopfFuer(angeschafft);
            if (!weitergefuehrt && t.MarktwertEur is null && topf == Topf.Neubestand)
                Melde(HinweisCode.KursFehlt, t, t.Wallet, t.NachSymbol, t.NachMenge * anteil);
            var neu = new Posten(Weg.Kennung(t.Id, teil), t.Wallet, t.NachSymbol, t.NachMenge * anteil, topf, angeschafft, kosten, teil.Einstand, t.Id, teil.Id);
            Lege(neu);
            Bewege(t, BewegungArt.Tausch, teil, neu);
        }
    }

    private void BucheTransfer(Transfer t)
    {
        var teile = Entnimm(t, t.VonWallet, t.Symbol, t.Menge, _wallets[t.NachWallet].Vorrang ?? Topf.Neubestand, meldeAltbestand: false);
        // Die Netzwerkgebühr trifft die zuletzt gewählten Posten, damit im Ziel kein anderer Topf landet als nötig.
        // Sie verlässt den Bestand samt ihren Kosten, ohne Verlust.
        var angekommen = new List<Posten>();
        var rest = t.NachMenge;
        foreach (var teil in teile)
        {
            var menge = Math.Min(teil.Menge, rest);
            rest -= menge;
            if (menge <= Entnahme.Toleranz)
            {
                Bewege(t, BewegungArt.Abgang, teil, null);
                continue;
            }

            var an = teil.Teil(menge) with
            {
                Id = Weg.Kennung(t.Id, teil), Wallet = t.NachWallet, VorgangId = t.Id, VorgaengerId = teil.Id, Schwundfaktor = 1m
            };
            angekommen.Add(an);
            Lege(an);
            Bewege(t, BewegungArt.Transfer, teil, an);
        }

        var (von, nach) = (Person(t.VonWallet), Person(t.NachWallet));
        if (von != nach)
            _uebergaben.AddRange(angekommen.GroupBy(p => p.Topf).Select(g =>
                new Uebergabe(t.Id, Steuerregeln.Tag(t.Zeit), von, nach, t.Symbol, g.Sum(p => p.Menge), g.Key, t.Treuhand)));
    }

    private void BucheAbgang(Abgang a)
    {
        if (a.Art == AbgangArt.Schwund)
        {
            BucheSchwund(a);
            return;
        }

        foreach (var teil in Entnimm(a, a.Wallet, a.Symbol, a.Menge, Topf.Neubestand, meldeAltbestand: false))
            Bewege(a, BewegungArt.Abgang, teil, null);
        if (a.Art == AbgangArt.Unbekannt)
            Melde(HinweisCode.VerbleibUnbekannt, a, a.Wallet, a.Symbol, a.Menge);
    }

    /// <summary>Jeder Posten verliert denselben Anteil seiner Menge, Kosten und Herkunft bleiben.</summary>
    private void BucheSchwund(Abgang a)
    {
        var liste = Liste(a.Wallet, a.Symbol);
        var summe = liste.Sum(p => p.Menge);
        if (a.Menge >= summe)
        {
            Melde(HinweisCode.BestandReichtNicht, a, a.Wallet, a.Symbol, a.Menge - summe);
            return;
        }

        for (var i = 0; i < liste.Count; i++)
            liste[i] = liste[i] with
            {
                Menge = liste[i].Menge * (summe - a.Menge) / summe,
                Schwundfaktor = liste[i].Schwundfaktor * summe / (summe - a.Menge)
            };
    }

    private IReadOnlyList<Posten> Entnimm(Vorgang vorgang, string wallet, string symbol, decimal menge, Topf zuerst, bool meldeAltbestand)
    {
        var liste = Liste(wallet, symbol);
        var gemittelt = Entnahme.MitDurchschnittspreis(liste, vorgang.Zeit);
        var zuordnung = _zuordnungen.GetValueOrDefault(vorgang.Id);
        var auswahl = Entnahme.Waehle(gemittelt, menge, zuerst, zuordnung);
        if (!auswahl.ZuordnungPasst)
            Melde(HinweisCode.ZuordnungPasstNicht, vorgang, wallet, symbol, menge);
        _entnahmen[vorgang.Id] = new Entnahmelage(wallet, symbol, menge, zuerst, gemittelt, auswahl.Teile, auswahl.Fehlmenge);

        liste.Clear();
        var genommen = auswahl.Teile.ToDictionary(p => p.Id);
        foreach (var p in gemittelt)
        {
            var rest = genommen.TryGetValue(p.Id, out var teil) ? p.Ohne(teil) : p;
            if (rest.Menge > Entnahme.Toleranz)
                liste.Add(rest);
        }

        var teile = auswahl.Teile.ToList();
        // Was die Person selbst dem Altbestand entnommen hat, ist freigegeben; gemeldet wird nur, was die Standardregel dort holen musste.
        var freigegeben = (zuordnung ?? []).ToLookup(z => z.PostenId, z => z.Menge);
        var alt = teile.Where(p => p.Topf == Topf.Altbestand).Sum(p => Math.Max(0m, p.Menge - freigegeben[p.Id].Sum()));
        if (meldeAltbestand && alt > Entnahme.Toleranz && Steuerregeln.TopfFuer(vorgang.Zeit) == Topf.Neubestand)
            Melde(HinweisCode.AltbestandVerwendet, vorgang, wallet, symbol, alt);

        if (auswahl.Fehlmenge > 0m)
        {
            Melde(HinweisCode.BestandReichtNicht, vorgang, wallet, symbol, auswahl.Fehlmenge);
            var fehlt = Unbelegt(vorgang, $"{vorgang.Id}:?", wallet, symbol, auswahl.Fehlmenge);
            Entstehe(vorgang, BewegungArt.Unbelegt, fehlt);
            teile.Add(fehlt);
        }

        return teile;
    }

    private void Realisiere(Vorgang vorgang, string wallet, RealisierungArt art, IReadOnlyList<Posten> teile, decimal gesamtmenge, decimal? erloes, bool kest)
    {
        var verteilt = 0m;
        var alles = teile.Sum(p => p.Menge) >= gesamtmenge - Entnahme.Toleranz;
        for (var i = 0; i < teile.Count; i++)
        {
            var p = teile[i];
            // Der letzte Teil nimmt den Rest, damit die Summe auf den Cent stimmt.
            var anteil = alles && i == teile.Count - 1 ? Cent(erloes) - verteilt : Cent(erloes * p.Menge / gesamtmenge);
            verteilt += anteil ?? 0m;
            _realisierungen.Add(new Realisierung(
                vorgang.Id, p.Id, Person(wallet), wallet, Steuerregeln.Tag(vorgang.Zeit), art, p.Symbol, p.Menge, p.Topf, Steuerregeln.Tag(p.Angeschafft),
                anteil, Cent(p.Anschaffungskosten), Steuerregeln.BehandlungFuer(p.Topf, p.Angeschafft, vorgang.Zeit), kest));
        }
    }

    private void LegeAn(Vorgang vorgang, string wallet, string symbol, decimal menge, decimal? kosten, decimal einstand)
    {
        var posten = new Posten(vorgang.Id, wallet, symbol, menge, Steuerregeln.TopfFuer(vorgang.Zeit), vorgang.Zeit, kosten, einstand, vorgang.Id, null);
        Lege(posten);
        Entstehe(vorgang, vorgang is Kauf ? BewegungArt.Kauf : BewegungArt.Zugang, posten);
    }

    private void LegeUnbelegtAn(Vorgang vorgang, string id, string wallet, string symbol, decimal menge)
    {
        var posten = Unbelegt(vorgang, id, wallet, symbol, menge);
        Lege(posten);
        Entstehe(vorgang, BewegungArt.Unbelegt, posten);
        Melde(HinweisCode.HerkunftUnbelegt, vorgang, wallet, symbol, menge);
    }

    /// <summary>Ohne Nachweis gilt der ungünstige Fall: Kosten null, Anschaffung erst mit dem Zugang.</summary>
    private static Posten Unbelegt(Vorgang vorgang, string id, string wallet, string symbol, decimal menge)
        => new(id, wallet, symbol, menge, Steuerregeln.TopfFuer(vorgang.Zeit), vorgang.Zeit, 0m, 0m, vorgang.Id, null);

    private void Entstehe(Vorgang vorgang, BewegungArt art, Posten posten)
    {
        _entstanden[posten.Id] = posten;
        _bewegungen.Add(new Bewegung(vorgang.Id, vorgang.Zeit, art, null, 0m, posten.Id, posten.Menge));
    }

    private void Bewege(Vorgang vorgang, BewegungArt art, Posten von, Posten? nach)
    {
        if (nach is not null)
            _entstanden[nach.Id] = nach;
        _bewegungen.Add(new Bewegung(vorgang.Id, vorgang.Zeit, art, von.Id, von.Menge * von.Schwundfaktor, nach?.Id, nach?.Menge ?? 0m));
    }

    private void Melde(HinweisCode code, Vorgang vorgang, string wallet, string symbol, decimal menge)
        => _hinweise.Add(new Hinweis(code, vorgang.Id, vorgang.Zeit, wallet, symbol, menge));

    private void Lege(Posten posten)
    {
        if (posten.Menge > 0m)
            Liste(posten.Wallet, posten.Symbol).Add(posten);
    }

    private List<Posten> Liste(string wallet, string symbol)
    {
        if (!_bestand.TryGetValue((wallet, symbol), out var liste))
            _bestand[(wallet, symbol)] = liste = [];
        return liste;
    }

    private string Person(string wallet) => _wallets[wallet].Person;

    private static decimal? Cent(decimal? betrag) => betrag is null ? null : Steuerregeln.AufCent(betrag.Value);
}
