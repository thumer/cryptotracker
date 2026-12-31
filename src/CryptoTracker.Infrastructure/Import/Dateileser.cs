using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Infrastructure.Import;

/// <summary>
/// Erkennt eine Datei an ihren Spalten, nicht am Namen. Nur ob eine ältere Binance-Liste Ein- oder Auszahlungen enthält,
/// steht manchmal allein im Dateinamen.
/// </summary>
public sealed partial class Dateileser : IDateileser
{
    private const string Binance = "Binance", EigeneListe = "Eigene Liste";

    private static readonly string[] Zeitspalten = ["dateutc", "utctime", "time", "date"];

    private sealed record Format(string? Anbieter, string Art, int Rang, Func<Zeile, IEnumerable<Fund>>? JeZeile, Func<IReadOnlyList<Zeile>, IEnumerable<Fund>>? Gesamt = null);

    public Gelesen Lies(string name, byte[] inhalt)
    {
        var tabelle = Tabelle.Lies(name, inhalt, out var deutsch);
        for (var i = 0; i < Math.Min(tabelle.Count, 40); i++)
        {
            var kopf = tabelle[i].Select(Spalte).ToArray();
            if (Erkenne(name, tabelle.Take(i), kopf) is not { } format)
                continue;
            var spalten = new Dictionary<string, int>();
            for (var s = 0; s < kopf.Length; s++)
                spalten.TryAdd(kopf[s], s);
            var versatz = Versatz(tabelle.Take(i + 1));
            var zeilen = tabelle.Skip(i + 1).Where(z => z.Count(w => w != "") > 1).Select(z => new Zeile(spalten, z, versatz, deutsch || format.Art == EigeneListe)).ToList();
            if (zeilen.Count == 0)
                throw new NichtLesbar($"In „{name}“ steht kein Eintrag.");
            return new Gelesen(name, format.Anbieter, format.Art, format.Rang, Funde(name, i + 2, zeilen, format));
        }

        var texte = tabelle.SelectMany(z => z).Select(Spalte).ToHashSet();
        if (texte.Contains("nodatamatchesthecriteria"))
            throw new NichtLesbar($"In „{name}“ steht kein Eintrag.");
        throw new NichtLesbar(texte.Contains("datum") && texte.Contains("symbol") && texte.Contains("menge")
            ? $"„{name}“ ist die Kurzliste von bitcoin.de ohne Gebühren und Referenz. Bitte stattdessen den Kontoauszug je Coin laden."
            : $"„{name}“ ist kein Export, den ich kenne. Welche gehen, steht unter „Woher bekomme ich die Dateien?“.");
    }

    private static List<Fund> Funde(string name, int ersteZeile, List<Zeile> zeilen, Format format)
    {
        var funde = new List<Fund>();
        if (format.JeZeile is { } lies)
            for (var i = 0; i < zeilen.Count; i++)
                Versuche(() => lies(zeilen[i]), i + ersteZeile);
        if (format.Gesamt is { } alle)
            Versuche(() => alle(zeilen), null);
        return funde;

        // Eine Zeile, die sich nicht lesen lässt, darf nicht still verschwinden.
        void Versuche(Func<IEnumerable<Fund>> lesen, int? nr)
        {
            try
            {
                funde.AddRange(lesen().ToList());
            }
            catch (Exception e) when (e is FormatException or OverflowException)
            {
                throw new NichtLesbar(nr is { } n
                    ? $"In „{name}“ lässt sich Zeile {n} nicht lesen ({e.Message}). Es wurde nichts übernommen."
                    : $"„{name}“ lässt sich nicht vollständig lesen ({e.Message}). Es wurde nichts übernommen.");
            }
        }
    }

    private static Format? Erkenne(string name, IEnumerable<string[]> davor, string[] kopf)
    {
        bool Hat(params string[] spalten) => spalten.All(kopf.Contains);
        var mitZeit = kopf.Any(Zeitspalten.Contains);

        if (Hat("transactionid", "transactiontype", "amountfiat", "asset"))
            return new Format("Bitpanda", "Transaktionen", 1, Bitpanda);
        if (Hat("operationdate", "operationtype", "operationamount", "operationhash"))
            return new Format("Ledger", "Ledger Live", 1, LedgerLive);
        if (Hat("datum", "typ", "zuabgang", "referenz"))
            return new Format("bitcoin.de", "Kontoauszug", 1, null, BitcoinDe);
        if (mitZeit && Hat("operation", "coin", "change"))
            return new Format(Binance, "Kontoauszug", 9, null, Binanceauszug.Lies);
        if (mitZeit && Hat("pair", "sell", "buy"))
            return new Format(Binance, "Convert", 1, BinanceConvert);
        if (mitZeit && Hat("pair", "side", "executed", "amount", "fee"))
            return new Format(Hat("tradingplatform") ? null : Binance, "Handel", 1, Handel);
        if (mitZeit && Hat("market", "type", "amount", "total", "fee", "feecoin"))
            return new Format(Binance, "Handel", 1, HandelMitMarkt);
        if (mitZeit && Hat("coin", "amount", "txid"))
        {
            var titel = Spalte(name + string.Concat(davor.SelectMany(z => z)));
            var (ein, aus) = (titel.Contains("deposit") || titel.Contains("einzahl"), titel.Contains("withdraw") || titel.Contains("auszahl"));
            // In den neuen Listen hat nur die der Auszahlungen eine Spalte „Fee“.
            if (ein == aus)
                (ein, aus) = Hat("transactionfee") ? (false, false) : (!Hat("fee"), Hat("fee"));
            if (ein == aus)
                throw new NichtLesbar($"Aus „{name}“ geht nicht hervor, ob es Ein- oder Auszahlungen sind. Bitte „Deposit“ oder „Withdraw“ in den Dateinamen schreiben.");
            return new Format(Binance, ein ? "Einzahlungen" : "Auszahlungen", 1, z => Bewegung(z, ein));
        }
        if ((Hat("datum") || Hat("datumutc")) && Hat("typ", "coin", "amount"))
            return new Format(null, EigeneListe, 1, Vorlage);
        return null;
    }

    private static IEnumerable<Fund> Bewegung(Zeile z, bool eingang)
    {
        var (zeit, coin, menge, gebuehr, hash) = (z.Zeit(Zeitspalten), z.Pflicht("coin"), z.Menge("amount"), z.MengeOder0("fee", "transactionfee"), z.Text("txid"));
        var kommentar = z.Text("comment", "kommentar");
        var fund = eingang ? Fund.Ein(zeit, coin, menge, hash, kommentar, Buchungsart.Zugang(kommentar ?? "")) : Fund.Aus(zeit, coin, menge, gebuehr, hash, kommentar);
        yield return MitZustand(fund, coin, z.Text("status")).An(z.Text("address"));
    }

    private static Fund MitZustand(Fund fund, string coin, string? zustand)
    {
        if (Buchungsart.IstGeld(coin))
            return fund with { Ausgelassen = "Geld auf dem Börsenkonto; es zählt erst beim Kauf." };
        return zustand?.ToLowerInvariant() switch
        {
            null or "completed" or "success" or "successful" => fund,
            "failed" or "cancelled" or "canceled" or "rejected" or "expired" or "failure" => fund with { Ausgelassen = $"Nicht ausgeführt ({zustand})." },
            _ => fund with { Vorbehalt = $"Beim Export war das noch nicht abgeschlossen ({zustand})." }
        };
    }

    private static IEnumerable<Fund> BinanceConvert(Zeile z)
    {
        var (von, nach) = (z.MitCoin("sell"), z.MitCoin("buy"));
        yield return MitZustand(Fund.Tausch(z.Zeit(Zeitspalten), von.Coin, von.Menge, nach.Coin, nach.Menge, []), nach.Coin == "EUR" ? "" : nach.Coin, z.Text("status"));
    }

    private static IEnumerable<Fund> Handel(Zeile z)
    {
        var paar = z.Pflicht("pair").Replace("-", "").Replace("/", "").Replace("_", "");
        // Binance vertauscht in manchen Exporten die beiden Mengen. Welche die gehandelte ist, sagt das Paar.
        var (a, b) = (z.MitCoin("executed"), z.MitCoin("amount"));
        var (basis, gegen) = paar == a.Coin + b.Coin ? (a, b) : paar == b.Coin + a.Coin ? (b, a) : throw new FormatException("pair");
        yield return Kaufrichtung(z.Zeit(Zeitspalten), z.Pflicht("side"), basis, gegen, z.Text("fee") is null ? [] : [z.MitCoin("fee")], z.Text("tradingplatform") is not null);
    }

    private static IEnumerable<Fund> HandelMitMarkt(Zeile z)
    {
        var markt = z.Pflicht("market");
        var gegen = Handelspaar.Gegencoin(markt) ?? throw new FormatException("market");
        yield return Kaufrichtung(z.Zeit(Zeitspalten), z.Pflicht("type"), (z.Menge("amount"), markt[..^gegen.Length]), (z.Menge("total"), gegen), [(z.MengeOder0("fee"), z.Text("feecoin") ?? "")], false);
    }

    private static Fund Kaufrichtung(DateTimeOffset zeit, string seite, (decimal Menge, string Coin) basis, (decimal Menge, string Coin) gegen, IEnumerable<(decimal Menge, string Coin)> gebuehren, bool nachOhneGebuehr)
    {
        var kosten = gebuehren.Select(g => (g.Coin, g.Menge));
        return seite.ToUpperInvariant() switch
        {
            "BUY" or "KAUF" => Fund.Tausch(zeit, gegen.Coin, gegen.Menge, basis.Coin, basis.Menge, kosten, nachOhneGebuehr),
            "SELL" or "VERKAUF" => Fund.Tausch(zeit, basis.Coin, basis.Menge, gegen.Coin, gegen.Menge, kosten, nachOhneGebuehr),
            _ => throw new FormatException("side")
        };
    }

    private static IEnumerable<Fund> Bitpanda(Zeile z)
    {
        var klasse = z.Text("assetclass");
        var art = z.Pflicht("transactiontype").ToLowerInvariant();
        var (zeit, coin, menge, id) = (z.Zeit("timestamp"), z.Pflicht("asset"), z.MengeOder0("amountasset"), z.Pflicht("transactionid"));
        if (klasse == "Fiat" || Buchungsart.IstGeld(coin))
            yield return Fund.Ein(zeit, coin, z.MengeOder0("amountfiat"), id, art) with { Ausgelassen = "Geld auf dem Börsenkonto; es zählt erst beim Kauf." };
        else if (klasse is not (null or "Cryptocurrency"))
            yield return Fund.Ein(zeit, coin, menge, id, art) with { Ausgelassen = $"Kein Coin ({klasse})." };
        else if (art is "buy" or "sell")
        {
            var (geld, betrag) = (z.Pflicht("fiat"), z.Menge("amountfiat"));
            yield return art == "buy" ? Fund.Tausch(zeit, geld, betrag, coin, menge, []) : Fund.Tausch(zeit, coin, menge, geld, betrag, []);
        }
        else
        {
            var gebuehr = z.Text("feeasset") is { } g && g != coin ? 0m : z.MengeOder0("fee");
            var text = z.Text("comment") ?? (art is "deposit" or "withdrawal" or "transfer" ? null : art);
            yield return (string.Equals(z.Text("inout"), "outgoing", StringComparison.OrdinalIgnoreCase)
                ? Fund.Aus(zeit, coin, menge, gebuehr, id, text)
                : Fund.Ein(zeit, coin, menge, id, text, Buchungsart.Zugang(art))).An(z.Text("address"));
        }
    }

    /// <summary>Bei Ledger Live steckt die Netzwerkgebühr schon im Betrag; bei einem Token steht sie in der Zeile des Netzwerk-Coins.</summary>
    private static IEnumerable<Fund> LedgerLive(Zeile z)
    {
        var (zeit, coin, betrag, gebuehr, hash) = (z.Zeit("operationdate"), z.Pflicht("currencyticker"), z.MengeOder0("operationamount"), z.MengeOder0("operationfees"), z.Text("operationhash"));
        var art = z.Pflicht("operationtype").ToUpperInvariant();
        var gescheitert = string.Equals(z.Text("status"), "Failed", StringComparison.OrdinalIgnoreCase);
        if (art is "OUT" && !gescheitert)
            yield return Fund.Aus(zeit, coin, betrag - Math.Min(gebuehr, betrag), Math.Min(gebuehr, betrag), hash, null);
        else if (art is "IN")
            yield return Fund.Ein(zeit, coin, betrag, hash, null) with { Ausgelassen = gescheitert ? "Nicht ausgeführt." : null };
        else if (art is "REWARD" or "REWARD_PAYOUT")
            yield return Fund.Ein(zeit, coin, betrag, hash, "Staking", Einstufung.OhneKosten);
        // Alles andere bewegt nur innerhalb des Wallets und kostet höchstens die Gebühr. Auch ein gescheiterter Versand kostet sie.
        else if (gebuehr > 0m)
            yield return Fund.Aus(zeit, coin, gebuehr, 0m, hash, "Netzwerkgebühr", Einstufung.Gebuehr);
    }

    private static IEnumerable<Fund> BitcoinDe(IReadOnlyList<Zeile> zeilen)
    {
        var gebuehren = zeilen.Where(z => z.Text("typ") == "Netzwerk-Gebühr" && z.Text("referenz") is not null)
            .GroupBy(z => (z.Pflicht("referenz"), z.Pflicht("waehrung"))).ToDictionary(g => g.Key, g => g.Sum(z => -z.Menge("zuabgang")));
        foreach (var z in zeilen)
        {
            var (typ, coin, menge, referenz) = (z.Pflicht("typ"), z.Pflicht("waehrung"), z.MengeOder0("zuabgang"), z.Text("referenz"));
            // Alle Zeiten sind deutsche Ortszeit.
            var ortszeit = z.Zeit("datum").DateTime;
            var zeit = new DateTimeOffset(ortszeit, Berlin.GetUtcOffset(ortszeit)).ToUniversalTime();
            switch (typ)
            {
                case "Kauf":
                    var bezahlt = z.Menge("mengenachbitcoindegebuehr");
                    yield return Fund.Tausch(zeit, z.Pflicht("einheitmengevorgebuehr"), bezahlt, coin, z.Menge(Nach(coin)), [(z.Pflicht("einheitmengevorgebuehr"), z.Menge("mengevorgebuehr") - bezahlt)]);
                    break;
                case "Verkauf":
                    var brutto = z.Menge("mengevorgebuehr");
                    yield return Fund.Tausch(zeit, coin, z.Menge(Vor(coin)), z.Pflicht("einheitmengevorgebuehr"), brutto, [(z.Pflicht("einheitmengevorgebuehr"), brutto - z.Menge("mengenachbitcoindegebuehr"))]);
                    break;
                case "Netzwerk-Gebühr":
                    break;
                case "Auszahlung":
                    yield return Fund.Aus(zeit, coin, -menge, referenz is null ? 0m : gebuehren.GetValueOrDefault((referenz, coin)), referenz, z.Text("kommentar")).An(z.Text("adresse", "btcadresse"));
                    break;
                case "Einzahlung":
                    yield return Fund.Ein(zeit, coin, menge, referenz, z.Text("kommentar")).An(z.Text("adresse", "btcadresse"));
                    break;
                default:
                    if (menge > 0m)
                        yield return Fund.Ein(zeit, coin, menge, null, typ, Buchungsart.Zugang(typ) ?? (typ is "Partnerprogramm" or "Korrekturposition" ? Einstufung.OhneKosten : null));
                    else if (menge < 0m)
                        yield return Fund.Aus(zeit, coin, -menge, 0m, null, typ);
                    break;
            }
        }

        static string[] Vor(string coin) => [$"{coin.ToLowerInvariant()}vorgebuehr", "cryptovorgebuehr"];
        static string[] Nach(string coin) => [$"{coin.ToLowerInvariant()}nachbitcoindegebuehr", "cryptonachbitcoindegebuehr"];
    }

    /// <summary>Selbst geführte Liste, etwa für Wallets ohne eigenen Export: Datum, Typ (Eingang oder Ausgang), Coin, Amount.</summary>
    private static IEnumerable<Fund> Vorlage(Zeile z)
    {
        var (zeit, coin, menge, gebuehr) = (z.Zeit("datumutc", "datum"), z.Pflicht("coin"), z.Menge("amount"), z.MengeOder0("transactionfee", "fee"));
        yield return (z.Pflicht("typ").ToLowerInvariant() switch
        {
            "eingang" => Fund.Ein(zeit, coin, menge, z.Text("txid"), z.Text("kommentar", "comment"), Buchungsart.Zugang(z.Text("kommentar", "comment") ?? "")),
            "ausgang" => Fund.Aus(zeit, coin, menge, gebuehr, z.Text("txid"), z.Text("kommentar", "comment")),
            _ => throw new FormatException("typ")
        }).An(z.Text("address", "adresse"));
    }

    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>„Date(UTC+1)“ in der Spalte oder „Period(UTC+1)“ darüber; ohne Angabe ist es UTC.</summary>
    private static TimeSpan Versatz(IEnumerable<string[]> bisKopf)
        => bisKopf.SelectMany(z => z).Select(t => Zeitzone().Match(t)).FirstOrDefault(t => t.Success) is { } t
            ? TimeSpan.FromHours(int.Parse(t.Groups[1].Value, CultureInfo.InvariantCulture))
            : TimeSpan.Zero;

    /// <summary>„Einheit (Menge vor Gebühr)“ → „einheitmengevorgebuehr“. Eine Zeitzone gehört nicht zum Namen.</summary>
    private static string Spalte(string text)
    {
        var name = new StringBuilder();
        foreach (var c in Zeitzone().Replace(text, "(UTC)").ToLowerInvariant())
            name.Append(c switch { 'ä' => "ae", 'ö' => "oe", 'ü' => "ue", 'ß' => "ss", _ => char.IsAsciiLetterOrDigit(c) ? c.ToString() : "" });
        return name.ToString();
    }

    [GeneratedRegex(@"\(UTC\s*([-+]\d{1,2})\)")]
    private static partial Regex Zeitzone();
}

/// <summary>Trennt „ETHUSDT“ in seine beiden Coins.</summary>
internal static class Handelspaar
{
    // Längere zuerst: „FDUSD“ endet auch auf „USD“.
    private static readonly string[] Gegencoins = ["FDUSD", "USDT", "USDC", "BUSD", "TUSD", "USDP", "BIDR", "DAI", "PAX", "EURI", "EUR", "GBP", "TRY", "BRL", "PLN", "BTC", "ETH", "BNB", "TRX", "XRP"];

    public static string? Gegencoin(string paar) => Gegencoins.FirstOrDefault(g => paar.Length > g.Length && paar.EndsWith(g, StringComparison.Ordinal));
}
