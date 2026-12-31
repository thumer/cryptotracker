namespace CryptoTracker.Domain.Uebernahme;

/// <summary>Macht aus den Zeilen der bisherigen Datenbank Vorgänge für den <see cref="Bestandsrechner"/>.</summary>
public sealed class Uebernehmer(Entscheidungen entscheidungen, Func<string, DateOnly, decimal?> kurs)
{
    private const string Euro = "EUR";

    /// <summary>Coins mit verlässlichem Kurs; deren Seite bestimmt den Marktwert eines Tauschs.</summary>
    private static readonly string[] Bewertbar = ["USDT", "USDC", "BUSD", "FDUSD", "BTC", "ETH", "BNB"];

    private static readonly TimeZoneInfo Wien = TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    public static string HandelId(int id) => $"H{id}";
    public static string TransaktionId(int id) => $"X{id}";

    public Uebernahmeergebnis Uebernimm(IEnumerable<Handelszeile> handel, IEnumerable<Transaktionszeile> transaktionen)
    {
        var vorgaenge = new List<Vorgang>();
        var klaerfaelle = new List<Klaerfall>();

        var alleHandel = handel.Select(h => h with { Zeit = Tagesende(h.Wallet, Utc(h.Wallet, h.Zeit)) }).ToList();
        var fehltausch = alleHandel.Where(IstFehltausch).ToList();
        foreach (var h in alleHandel.Except(fehltausch))
            vorgaenge.AddRange(AusHandel(h));
        vorgaenge.AddRange(AusFehltausch(fehltausch));

        var zeilen = transaktionen
            .Select(t => t with { Zeit = Utc(t.Wallet, t.Zeit) })
            .Where(t => Einstufung(t) != Uebernahme.Einstufung.Ignorieren)
            .ToDictionary(t => t.Id);

        foreach (var u in entscheidungen.Umstellungen)
        {
            var (ab, zu) = (zeilen[u.AbgangId], zeilen[u.ZugangId]);
            zeilen.Remove(ab.Id);
            zeilen.Remove(zu.Id);
            vorgaenge.Add(new Tausch(TransaktionId(ab.Id), ab.Zeit, ab.Wallet, ab.Symbol, ab.Menge, zu.Symbol, zu.Netto,
                u.GleicherCoin ? null : Marktwert(ab.Zeit, ab.Symbol, ab.Menge, zu.Symbol, zu.Netto))
            {
                Umstellung = u.GleicherCoin, AbgangNummer = ab.TransactionId, ZugangNummer = zu.TransactionId, Adresse = ab.Adresse ?? zu.Adresse
            });
        }

        foreach (var (id, wallet) in entscheidungen.Gegenwallet)
        {
            if (!zeilen.Remove(id, out var t))
                continue;
            vorgaenge.Add(t.Eingang
                ? new Transfer(TransaktionId(id), t.Zeit, wallet, t.Symbol, t.Netto, t.Wallet, t.Netto) { Notiz = t.Kommentar, ZugangNummer = t.TransactionId, Adresse = t.Adresse }
                : new Transfer(TransaktionId(id), t.Zeit, t.Wallet, t.Symbol, t.Menge, wallet, t.Netto) { Notiz = t.Kommentar, AbgangNummer = t.TransactionId, Adresse = t.Adresse });
        }

        var verknuepfungen = Verknuepfer.Verknuepfe(zeilen.Values.Where(z => Einstufung(z) is null).ToList());
        foreach (var v in verknuepfungen)
        {
            zeilen.Remove(v.AbgangId, out var ab);
            zeilen.Remove(v.ZugangId, out var zu);
            var angekommen = entscheidungen.GebuehrDoppelt.Contains(zu!.Wallet) ? ab!.Netto : zu.Netto;
            vorgaenge.Add(new Transfer(TransaktionId(ab!.Id), ab.Zeit, ab.Wallet, ab.Symbol, ab.Menge, zu.Wallet, angekommen)
            {
                Notiz = ab.Kommentar, Treuhand = entscheidungen.Treuhand.Contains(ab.Id), AbgangNummer = ab.TransactionId, ZugangNummer = zu.TransactionId, Adresse = ab.Adresse ?? zu.Adresse
            });
        }

        foreach (var t in zeilen.Values)
        {
            var einstufung = Einstufung(t);
            if (einstufung is null)
                klaerfaelle.Add(new Klaerfall(t));
            vorgaenge.Add(t.Eingang ? AusZugang(t, einstufung) : AusAbgang(t, einstufung));
        }

        return new Uebernahmeergebnis(vorgaenge, verknuepfungen, klaerfaelle);
    }

    private IEnumerable<Vorgang> AusHandel(Handelszeile h)
    {
        var id = HandelId(h.Id);
        var von = h.VonMenge + h.VonGebuehr;
        var nach = h.NachMenge - h.NachGebuehr;
        if (h.VonSymbol == Euro)
            // Die Menge in Euro ist der tatsächlich bezahlte Betrag; die Gebühr der Börse steckt schon im Unterschied.
            yield return new Kauf(id, h.Zeit, h.Wallet, h.NachSymbol, nach, h.VonMenge) { Notiz = h.Notiz };
        else if (h.NachSymbol == Euro)
            yield return new Verkauf(id, h.Zeit, h.Wallet, h.VonSymbol, von, nach) { Notiz = h.Notiz };
        else
            yield return new Tausch(id, h.Zeit, h.Wallet, h.VonSymbol, von, h.NachSymbol, nach,
                Marktwert(h.Zeit, h.VonSymbol, von, h.NachSymbol, nach)) { Notiz = h.Notiz };

        if (h.FremdGebuehr > 0m && !string.IsNullOrEmpty(h.FremdSymbol))
            yield return new Abgang($"{id}:g", h.Zeit, h.Wallet, h.FremdSymbol, h.FremdGebuehr, AbgangArt.Gebuehr);
    }

    private IEnumerable<Vorgang> AusFehltausch(List<Handelszeile> handel)
    {
        foreach (var gruppe in handel.GroupBy(h => (h.Wallet, Coin: entscheidungen.Fehltausch.ContainsKey(h.VonSymbol) ? h.VonSymbol : h.NachSymbol)))
        {
            var letzter = gruppe.MaxBy(h => h.Zeit)!;
            var verloren = gruppe.Sum(h => h.VonSymbol == gruppe.Key.Coin ? h.VonMenge + h.VonGebuehr : h.NachGebuehr - h.NachMenge);
            if (verloren > 0m)
                yield return new Abgang(HandelId(letzter.Id), letzter.Zeit, gruppe.Key.Wallet, gruppe.Key.Coin, verloren, AbgangArt.Schwund);
            foreach (var h in gruppe.Where(h => h.FremdGebuehr > 0m && !string.IsNullOrEmpty(h.FremdSymbol)))
                yield return new Abgang($"{HandelId(h.Id)}:g", h.Zeit, h.Wallet, h.FremdSymbol!, h.FremdGebuehr, AbgangArt.Gebuehr);
        }
    }

    private bool IstFehltausch(Handelszeile h)
        => entscheidungen.Fehltausch.GetValueOrDefault(h.VonSymbol) == h.NachSymbol
           || entscheidungen.Fehltausch.GetValueOrDefault(h.NachSymbol) == h.VonSymbol;

    private Zugang AusZugang(Transaktionszeile t, Einstufung? einstufung)
    {
        var art = einstufung switch
        {
            Uebernahme.Einstufung.OhneKosten => ZugangArt.OhneKosten,
            Uebernahme.Einstufung.LaufendeEinkunft => ZugangArt.LaufendeEinkunft,
            _ => ZugangArt.Unbelegt
        };
        var wert = art == ZugangArt.LaufendeEinkunft ? kurs(t.Symbol, Steuerregeln.Tag(t.Zeit)) * t.Netto : null;
        return new Zugang(TransaktionId(t.Id), t.Zeit, t.Wallet, t.Symbol, t.Netto, art, wert) { Notiz = t.Kommentar, ZugangNummer = t.TransactionId, Adresse = t.Adresse };
    }

    private Vorgang AusAbgang(Transaktionszeile t, Einstufung? einstufung)
    {
        if (einstufung == Uebernahme.Einstufung.Zahlung)
            return new Verkauf(TransaktionId(t.Id), t.Zeit, t.Wallet, t.Symbol, t.Menge, kurs(t.Symbol, Steuerregeln.Tag(t.Zeit)) * t.Netto)
            {
                Zahlung = true, Notiz = t.Kommentar, AbgangNummer = t.TransactionId, Adresse = t.Adresse
            };

        var art = einstufung switch
        {
            Uebernahme.Einstufung.Geschenk => AbgangArt.Geschenk,
            Uebernahme.Einstufung.Verloren => AbgangArt.Verloren,
            Uebernahme.Einstufung.Gebuehr => AbgangArt.Gebuehr,
            _ => AbgangArt.Unbekannt
        };
        return new Abgang(TransaktionId(t.Id), t.Zeit, t.Wallet, t.Symbol, t.Menge, art) { Notiz = t.Kommentar, AbgangNummer = t.TransactionId, Adresse = t.Adresse };
    }

    private Einstufung? Einstufung(Transaktionszeile t)
        => entscheidungen.Einstufungen.TryGetValue(t.Id, out var e)
            ? e
            : entscheidungen.Regeln
                .FirstOrDefault(r => r.Eingang == t.Eingang && t.Kommentar?.StartsWith(r.Beginn, StringComparison.OrdinalIgnoreCase) == true)?.Einstufung
              ?? t.Einstufung;

    /// <summary>Auch vor dem Stichtag nötig: Bis Februar 2022 war jeder Tausch ein Verkauf, innerhalb eines Jahres mit Spekulationsgewinn.</summary>
    private decimal? Marktwert(DateTimeOffset zeit, string von, decimal vonMenge, string nach, decimal nachMenge)
    {
        var (symbol, menge) = Rang(nach) <= Rang(von) ? (nach, nachMenge) : (von, vonMenge);
        return kurs(symbol, Steuerregeln.Tag(zeit)) * menge;
    }

    private static int Rang(string symbol) => Array.IndexOf(Bewertbar, symbol) is var i and >= 0 ? i : int.MaxValue;

    private DateTimeOffset Tagesende(string wallet, DateTimeOffset zeit)
        => entscheidungen.NurTag.Contains(wallet) && zeit.TimeOfDay == TimeSpan.Zero ? zeit.AddHours(21.9) : zeit;

    private DateTimeOffset Utc(string wallet, DateTimeOffset zeit)
    {
        if (!entscheidungen.Ortszeit.Contains(wallet))
            return zeit;
        var lokal = DateTime.SpecifyKind(zeit.UtcDateTime, DateTimeKind.Unspecified);
        return new DateTimeOffset(lokal, Wien.GetUtcOffset(lokal)).ToUniversalTime();
    }
}
