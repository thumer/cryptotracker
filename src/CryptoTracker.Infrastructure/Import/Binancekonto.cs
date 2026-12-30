using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoTracker.Application.Import;

namespace CryptoTracker.Infrastructure.Import;

/// <param name="Kontostand">Was Binance als Bestand am Spot-Konto nennt, samt flexiblem Sparen.</param>
/// <param name="Original">Die unveränderten Antworten, zum Aufheben.</param>
public sealed record Kontoabruf(IReadOnlyList<Fund> Funde, IReadOnlyDictionary<string, decimal> Kontostand, byte[] Original);

/// <param name="Schritt">Was gerade geholt wird.</param>
public sealed record Abrufstand(string Schritt, int Fertig, int Gesamt);

/// <summary>Binance hat abgelehnt oder ist nicht erreichbar; der Text sagt, was zu tun ist.</summary>
public sealed class Binancefehler(string text) : Exception(text);

/// <summary>
/// Liest ein Binance-Konto. Es gibt hier nur Abfragen (GET): nichts, was handelt, umbucht oder auszahlt.
/// Ein Schlüssel, der mehr darf als lesen, wird gar nicht erst verwendet.
/// </summary>
public sealed class Binancekonto(HttpClient http, string schluessel, string geheimnis, TimeProvider uhr)
{
    private const string Adresse = "https://api.binance.com";
    private const int Hoechstens = 1000;

    /// <summary>Damit wird auf Binance üblicherweise bezahlt; Paare damit werden für jeden eigenen Coin geprüft.</summary>
    private static readonly string[] Gegencoins = ["USDT", "USDC", "FDUSD", "BUSD", "EUR", "BTC", "ETH", "BNB"];

    private readonly Dictionary<string, List<JsonElement>> _original = [];
    private TimeSpan? _abweichung;

    /// <summary>Prüft, ob der Schlüssel gilt und wirklich nur lesen darf.</summary>
    public async Task PruefeRechteAsync(CancellationToken abbruch)
    {
        var rechte = await Hole("/sapi/v1/account/apiRestrictions", [], abbruch);
        if (rechte.TryGetProperty("enableReading", out var lesen) && !lesen.GetBoolean())
            throw new Binancefehler("Dieser Schlüssel darf nicht lesen. Bitte auf Binance „Enable Reading“ anhaken.");
        // Jedes weitere Recht zählt, auch eines, das es heute noch nicht gibt.
        var zuViel = rechte.EnumerateObject()
            .Where(r => (r.Name.StartsWith("enable", StringComparison.Ordinal) || r.Name.StartsWith("permits", StringComparison.Ordinal)) && r.Name is not ("enableReading" or "enableFixReadOnly") && r.Value.ValueKind == JsonValueKind.True)
            .Select(r => r.Name).ToList();
        if (zuViel.Count > 0)
            throw new Binancefehler($"Dieser Schlüssel darf mehr als lesen ({string.Join(", ", zuViel)}). Bitte auf Binance alles außer „Enable Reading“ abwählen und es noch einmal versuchen.");
    }

    /// <param name="ab">Ältere Bewegungen werden nicht geholt.</param>
    /// <param name="coins">Coins, mit denen in diesem Konto schon gehandelt wurde.</param>
    public async Task<Kontoabruf> LiesAsync(DateTimeOffset ab, IEnumerable<string> coins, IProgress<Abrufstand> stand, CancellationToken abbruch)
    {
        await PruefeRechteAsync(abbruch);
        var funde = new List<Fund>();

        async Task JeZeitraum(string schritt, int tage, Func<(string, string)[], Task<(IEnumerable<Fund>, bool)>> hole, string beginn = "startTime")
            => funde.AddRange(await ZeitraeumeAsync(schritt, ab, tage, beginn, stand, hole));

        await JeZeitraum("Einzahlungen", 89, async zeit =>
        {
            var liste = await Hole("/sapi/v1/capital/deposit/hisrec", [.. zeit, ("limit", "1000")], abbruch);
            return (liste.EnumerateArray().Select(Einzahlung), liste.GetArrayLength() < Hoechstens);
        });
        await JeZeitraum("Auszahlungen", 89, async zeit =>
        {
            var liste = await Hole("/sapi/v1/capital/withdraw/history", [.. zeit, ("limit", "1000")], abbruch);
            return (liste.EnumerateArray().Select(Auszahlung), liste.GetArrayLength() < Hoechstens);
        });
        await JeZeitraum("Convert", 29, async zeit =>
        {
            var antwort = await Hole("/sapi/v1/convert/tradeFlow", [.. zeit, ("limit", "1000")], abbruch);
            return (Liste(antwort, "list").Select(Umtausch), !(antwort.TryGetProperty("moreData", out var mehr) && mehr.ValueKind == JsonValueKind.True));
        });
        foreach (var kauf in new[] { true, false })
            await JeZeitraum(kauf ? "Käufe mit Karte" : "Verkäufe auf Karte", 89, async zeit =>
            {
                var zeilen = Liste(await Hole("/sapi/v1/fiat/payments", [("transactionType", kauf ? "0" : "1"), .. zeit, ("page", "1"), ("rows", "500")], abbruch), "data");
                return (zeilen.Select(z => Kartenkauf(z, kauf)), zeilen.Count < 500);
            }, "beginTime");
        await JeZeitraum("Staking und Airdrops", 89, async zeit =>
        {
            var zeilen = Liste(await Hole("/sapi/v1/asset/assetDividend", [.. zeit, ("limit", "500")], abbruch), "rows");
            return (zeilen.Select(Ausschuettung), zeilen.Count < 500);
        });

        stand.Report(new Abrufstand("Restbeträge und Kontostand", 0, 1));
        var staub = await Hole("/sapi/v1/asset/dribblet", [], abbruch);
        funde.AddRange(Liste(staub, "userAssetDribblets").SelectMany(u => Liste(u, "userAssetDribbletDetails")).Select(Restbetrag));

        var paare = (await Hole("/api/v3/exchangeInfo", [("showPermissionSets", "false")], abbruch, unterschrieben: false)).GetProperty("symbols").EnumerateArray()
            .Select(s => (Name: Text(s, "symbol"), Basis: Text(s, "baseAsset"), Gegen: Text(s, "quoteAsset"))).ToList();
        var bekannt = paare.SelectMany(p => new[] { p.Basis, p.Gegen }).ToHashSet();
        var kontostand = Kontostand(await Hole("/api/v3/account", [("omitZeroBalances", "true")], abbruch), bekannt);

        // Käufe und Verkäufe gibt Binance nur Paar für Paar heraus. Gefragt wird nach allen Paaren aus Coins, die hier je vorkamen.
        var eigene = coins.Concat(kontostand.Keys)
            .Concat(funde.SelectMany(f => f.Handel is { } h ? new[] { h.VonSymbol, h.NachSymbol } : [f.Bewegung!.Symbol])).Concat(Gegencoins).ToHashSet();
        var zuFragen = paare.Where(p => eigene.Contains(p.Basis) && eigene.Contains(p.Gegen)).ToList();
        for (var i = 0; i < zuFragen.Count; i++)
        {
            stand.Report(new Abrufstand("Käufe und Verkäufe", i, zuFragen.Count));
            funde.AddRange(await HandelAsync(zuFragen[i], abbruch));
        }

        return new Kontoabruf(funde.Where(f => f.Zeit >= ab).ToList(), kontostand, JsonSerializer.SerializeToUtf8Bytes(_original));
    }

    private async Task<List<Fund>> HandelAsync((string Name, string Basis, string Gegen) paar, CancellationToken abbruch)
    {
        var funde = new List<Fund>();
        for (var abId = 0L; ;)
        {
            var liste = await Hole("/api/v3/myTrades", [("symbol", paar.Name), ("fromId", abId.ToString(CultureInfo.InvariantCulture)), ("limit", "1000")], abbruch);
            foreach (var t in liste.EnumerateArray())
            {
                var (basis, gegen) = ((paar.Basis, Zahl(t, "qty")), (paar.Gegen, Zahl(t, "quoteQty")));
                var (von, nach) = t.GetProperty("isBuyer").GetBoolean() ? (gegen, basis) : (basis, gegen);
                funde.Add(Fund.Tausch(AusMs(t, "time"), von.Item1, von.Item2, nach.Item1, nach.Item2, [(Text(t, "commissionAsset"), Zahl(t, "commission"))]));
                abId = Math.Max(abId, t.GetProperty("id").GetInt64() + 1);
            }
            if (liste.GetArrayLength() < Hoechstens)
                return funde;
        }
    }

    private static Fund Einzahlung(JsonElement z)
    {
        var fund = Fund.Ein(AusMs(z, "insertTime"), Text(z, "coin"), Zahl(z, "amount"), Text(z, "txId"), null);
        return z.GetProperty("status").GetInt32() is 1 or 6 ? Geld(fund) : fund with { Vorbehalt = "Diese Einzahlung ist noch nicht gutgeschrieben." };
    }

    private static Fund Auszahlung(JsonElement z)
    {
        // Diese eine Zeit kommt als Text, in UTC.
        var zeit = DateTimeOffset.ParseExact(Text(z, "applyTime"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        var fund = Fund.Aus(zeit, Text(z, "coin"), Zahl(z, "amount"), Zahl(z, "transactionFee"), Text(z, "txId"), null);
        return z.GetProperty("status").GetInt32() switch
        {
            6 => Geld(fund),
            1 or 3 or 5 => fund with { Ausgelassen = "Nicht ausgeführt." },
            _ => fund with { Vorbehalt = "Diese Auszahlung ist noch nicht abgeschlossen." }
        };
    }

    private static Fund Umtausch(JsonElement z)
    {
        var fund = Fund.Tausch(AusMs(z, "createTime"), Text(z, "fromAsset"), Zahl(z, "fromAmount"), Text(z, "toAsset"), Zahl(z, "toAmount"), []);
        return Text(z, "orderStatus") switch
        {
            "SUCCESS" => fund,
            "FAIL" or "EXPIRED" => fund with { Ausgelassen = "Nicht ausgeführt." },
            var s => fund with { Vorbehalt = $"Dieser Umtausch ist noch nicht abgeschlossen ({s})." }
        };
    }

    private static Fund Kartenkauf(JsonElement z, bool kauf)
    {
        var (zeit, geld, betrag, gebuehr) = (AusMs(z, "createTime"), Text(z, "fiatCurrency"), Zahl(z, "sourceAmount"), Zahl(z, "totalFee"));
        var fund = kauf
            ? Fund.Tausch(zeit, geld, betrag - gebuehr, Text(z, "cryptoCurrency"), Zahl(z, "obtainAmount"), [(geld, gebuehr)])
            : Fund.Tausch(zeit, Text(z, "cryptoCurrency"), Zahl(z, "obtainAmount"), geld, betrag, [(geld, gebuehr)], vorbehalt: "Bitte Menge und Betrag dieses Verkaufs mit Binance vergleichen.");
        return Text(z, "status") switch
        {
            "Completed" => fund,
            "Failed" or "Refunded" => fund with { Ausgelassen = "Nicht ausgeführt." },
            _ => fund with { Vorbehalt = "Diese Zahlung ist noch nicht abgeschlossen." }
        };
    }

    private static Fund Ausschuettung(JsonElement z)
    {
        var text = Text(z, "enInfo");
        return Fund.Ein(AusMs(z, "divTime"), Text(z, "asset"), Zahl(z, "amount"), null, text, Buchungsart.Zugang(text));
    }

    private static Fund Restbetrag(JsonElement z)
    {
        var gebuehr = Zahl(z, "serviceChargeAmount");
        return Fund.Tausch(AusMs(z, "operateTime"), Text(z, "fromAsset"), Zahl(z, "amount"), "BNB", Zahl(z, "transferedAmount") + gebuehr, [("BNB", gebuehr)]);
    }

    private static Fund Geld(Fund f) => Buchungsart.IstGeld(f.Bewegung!.Symbol) ? f with { Ausgelassen = "Geld auf dem Börsenkonto; es zählt erst beim Kauf." } : f;

    /// <summary>Flexibles Sparen führt Binance als eigenen Coin mit „LD“ davor.</summary>
    private static Dictionary<string, decimal> Kontostand(JsonElement konto, HashSet<string> bekannt)
        => konto.GetProperty("balances").EnumerateArray()
            .Select(b => (Coin: Text(b, "asset"), Menge: Zahl(b, "free") + Zahl(b, "locked"))).Where(b => b.Menge != 0m)
            .GroupBy(b => !bekannt.Contains(b.Coin) && b.Coin.StartsWith("LD", StringComparison.Ordinal) && bekannt.Contains(b.Coin[2..]) ? b.Coin[2..] : b.Coin)
            .ToDictionary(g => g.Key, g => g.Sum(b => b.Menge));

    /// <summary>Geht Zeitraum für Zeitraum durch; länger darf eine Abfrage bei Binance nicht reichen.</summary>
    /// <param name="hole">Liefert <c>false</c>, wenn die Liste voll war und deshalb etwas fehlen kann.</param>
    private async Task<List<Fund>> ZeitraeumeAsync(
        string schritt, DateTimeOffset ab, int tage, string beginn, IProgress<Abrufstand> stand, Func<(string, string)[], Task<(IEnumerable<Fund>, bool)>> hole)
    {
        var funde = new List<Fund>();
        var jetzt = uhr.GetUtcNow();
        var gesamt = Math.Max(1, (int)Math.Ceiling((jetzt - ab).TotalDays / tage));
        for (var i = 0; i < gesamt; i++)
        {
            stand.Report(new Abrufstand(schritt, i, gesamt));
            var von = ab.AddDays(i * tage);
            var bis = von.AddDays(tage).AddMilliseconds(-1);
            await Teil(von, bis < jetzt ? bis : jetzt);
        }
        return funde;

        async Task Teil(DateTimeOffset von, DateTimeOffset bis)
        {
            var (teil, vollstaendig) = await hole([(beginn, Ms(von)), ("endTime", Ms(bis))]);
            if (vollstaendig)
            {
                funde.AddRange(teil);
                return;
            }
            // Zu viel für eine Antwort: dieselbe Zeit noch einmal in zwei Hälften.
            if (bis - von < TimeSpan.FromMinutes(1))
                throw new Binancefehler($"Am {von:dd.MM.yyyy} gibt es zu viele Einträge für einen Abruf ({schritt}). Bitte für diese Zeit die Datei von Binance einlesen.");
            var mitte = DateTimeOffset.FromUnixTimeMilliseconds((von.ToUnixTimeMilliseconds() + bis.ToUnixTimeMilliseconds()) / 2);
            await Teil(von, mitte);
            await Teil(mitte.AddMilliseconds(1), bis);
        }
    }

    private async Task<JsonElement> Hole(string pfad, IEnumerable<(string Name, string Wert)> angaben, CancellationToken abbruch, bool unterschrieben = true)
    {
        for (var versuch = 1; ; versuch++)
        {
            var abfrage = string.Join('&', angaben.Select(a => $"{a.Name}={Uri.EscapeDataString(a.Wert)}"));
            if (unterschrieben)
            {
                _abweichung ??= await AbweichungAsync(abbruch);
                abfrage += $"{(abfrage == "" ? "" : "&")}recvWindow=10000&timestamp={Ms(uhr.GetUtcNow() + _abweichung.Value)}";
                abfrage += "&signature=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(geheimnis), Encoding.UTF8.GetBytes(abfrage)));
            }
            using var anfrage = new HttpRequestMessage(HttpMethod.Get, $"{Adresse}{pfad}?{abfrage}");
            if (unterschrieben)
                anfrage.Headers.Add("X-MBX-APIKEY", schluessel);

            HttpResponseMessage antwort;
            try
            {
                antwort = await http.SendAsync(anfrage, abbruch);
            }
            catch (HttpRequestException)
            {
                throw new Binancefehler("Binance ist nicht erreichbar. Besteht eine Verbindung ins Internet?");
            }
            using (antwort)
            {
                if ((int)antwort.StatusCode is 429 && versuch <= 4)
                {
                    await Task.Delay(antwort.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30), uhr, abbruch);
                    continue;
                }
                var text = await antwort.Content.ReadAsStringAsync(abbruch);
                if (!antwort.IsSuccessStatusCode)
                    throw Fehler(antwort.StatusCode, text);
                await SchoneGrenze(antwort, abbruch);
                using var dokument = JsonDocument.Parse(text);
                var inhalt = dokument.RootElement.Clone();
                if (unterschrieben)
                    (_original.TryGetValue(pfad, out var liste) ? liste : _original[pfad] = []).Add(inhalt);
                return inhalt;
            }
        }
    }

    /// <summary>Das zählt Binance je Minute mit; erlaubt sind 6000, 12.000 und 180.000. Kurz davor wird gewartet, statt gesperrt zu werden.</summary>
    private static readonly (string Kopf, int Grenze)[] Grenzen = [("X-MBX-USED-WEIGHT-1M", 5000), ("X-SAPI-USED-IP-WEIGHT-1M", 10_000), ("X-SAPI-USED-UID-WEIGHT-1M", 150_000)];

    private async Task SchoneGrenze(HttpResponseMessage antwort, CancellationToken abbruch)
    {
        if (Grenzen.Any(g => antwort.Headers.TryGetValues(g.Kopf, out var werte) && int.TryParse(werte.First(), out var gewicht) && gewicht > g.Grenze))
            await Task.Delay(TimeSpan.FromSeconds(61 - uhr.GetUtcNow().Second), uhr, abbruch);
    }

    /// <summary>Binance lehnt Anfragen ab, deren Zeit mehr als eine Sekunde vorgeht. Deshalb zählt dessen Uhr.</summary>
    private async Task<TimeSpan> AbweichungAsync(CancellationToken abbruch)
        => AusMs(await Hole("/api/v3/time", [], abbruch, unterschrieben: false), "serverTime") - uhr.GetUtcNow();

    private static Binancefehler Fehler(HttpStatusCode status, string text)
    {
        var code = 0;
        try
        {
            using var dokument = JsonDocument.Parse(text);
            if (dokument.RootElement.ValueKind == JsonValueKind.Object && dokument.RootElement.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number)
                code = c.GetInt32();
        }
        catch (JsonException)
        {
            // Keine Antwort der Schnittstelle, etwa eine Sperrseite.
        }
        return new Binancefehler(code switch
        {
            -2008 or -2014 or -2015 => "Binance nimmt diesen Schlüssel nicht an. Ist er vollständig, noch gültig und nicht auf eine andere IP-Adresse beschränkt?",
            -1022 => "Der geheime Schlüssel passt nicht zum API-Schlüssel. Bitte beide noch einmal kopieren.",
            -1021 => "Die Uhr dieses Rechners geht falsch. Bitte in Windows die Uhrzeit abgleichen.",
            _ => (int)status is 418 or 429 or 403
                ? "Binance lässt im Moment keine weiteren Abfragen zu. Bitte in ein paar Minuten noch einmal versuchen."
                : $"Binance hat die Abfrage nicht beantwortet (Status {(int)status}{(code == 0 ? "" : $", Code {code}")}). Bitte später noch einmal versuchen."
        });
    }

    private static List<JsonElement> Liste(JsonElement e, string name) => e.TryGetProperty(name, out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().ToList() : [];
    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var w) && w.ValueKind == JsonValueKind.String ? w.GetString()! : "";
    private static decimal Zahl(JsonElement e, string name) => decimal.Parse(Text(e, name), NumberStyles.Float, CultureInfo.InvariantCulture);
    private static string Ms(DateTimeOffset zeit) => zeit.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
    private static DateTimeOffset AusMs(JsonElement e, string name) => DateTimeOffset.FromUnixTimeMilliseconds(e.GetProperty(name).GetInt64());
}
