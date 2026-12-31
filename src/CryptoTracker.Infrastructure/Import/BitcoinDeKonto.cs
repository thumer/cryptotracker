using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Infrastructure.Import;

/// <summary>
/// Liest ein Konto bei bitcoin.de: Bestände und den Kontoauszug je Coin. Die Zeilen haben dieselbe Form wie die aus der Datei,
/// damit der Abgleich sie wiedererkennt. Es gibt hier nur Abfragen (GET).
/// </summary>
public sealed class BitcoinDeKonto(HttpClient http, string schluessel, string geheimnis, TimeProvider uhr) : Boersenabfrage(http, uhr, Boerse.BitcoinDe), IBoersenkonto
{
    private const string Adresse = "https://api.bitcoin.de/v4";
    private const int FalscheNonce = 4, ZuWenigGuthaben = 6, OhneRecht = 14, ZuWeitZurueck = 25, KeineWaehrung = 35, WaehrungEntfernt = 117;
    /// <summary>So viel kostet eine Seite des Kontoauszugs. Je Sekunde kommt ein Punkt dazu.</summary>
    private const int KostenAuszug = 3;
    private static readonly string[] Noetig = ["showAccountInfo", "showAccountLedger"];
    private static readonly string LeereSumme = Convert.ToHexStringLower(MD5.HashData([]));

    private long _nonce;
    private int? _guthaben;

    public async Task PruefeRechteAsync(CancellationToken abbruch)
    {
        JsonElement antwort;
        try
        {
            antwort = await Frage("/permissions", null, abbruch);
        }
        catch (Boersenfehler e) when (e.Code == OhneRecht)
        {
            throw new Boersenfehler("Dieser Schlüssel verrät nicht, was er darf. Bitte auf bitcoin.de auch „showPermissions“ anhaken.", OhneRecht);
        }
        var rechte = Liste(antwort, "permissions").Select(r => r.GetString() ?? "").ToList();
        // Alles, was nicht erkennbar nur etwas zeigt, zählt als zu viel, auch ein Recht, das es heute noch nicht gibt.
        var zuViel = rechte.Where(r => !r.StartsWith("show", StringComparison.Ordinal)).ToList();
        if (zuViel.Count > 0)
            throw new Boersenfehler($"Dieser Schlüssel darf mehr als lesen ({string.Join(", ", zuViel)}). Bitte auf bitcoin.de nur Rechte anhaken, die mit „show“ beginnen, und es noch einmal versuchen.");
        var fehlt = Noetig.Except(rechte).ToList();
        if (fehlt.Count > 0)
            throw new Boersenfehler($"Diesem Schlüssel fehlt ein Recht zum Lesen. Bitte auf bitcoin.de auch {string.Join(" und ", fehlt.Select(f => $"„{f}“"))} anhaken.");
    }

    public async Task<Kontoabruf> LiesAsync(DateTimeOffset ab, IEnumerable<string> coins, IProgress<Abrufstand> stand, CancellationToken abbruch)
    {
        await PruefeRechteAsync(abbruch);
        stand.Report(new Abrufstand("Kontostand", 0, 1));
        var konto = await Frage("/account", null, abbruch);
        // Neben den Beständen stehen dort auch Angaben zum Bankkonto. Aufgehoben werden nur die Bestände.
        var bestaende = Teil(konto, "data") is { } daten && Teil(daten, "balances") is { ValueKind: JsonValueKind.Object } b ? b : throw new FormatException("balances");
        HebeAuf("balances", bestaende);
        var kontostand = bestaende.EnumerateObject().ToDictionary(p => p.Name.ToUpperInvariant(), p => Zahl(p.Value, "total_amount"));

        var auszuege = new List<(string Coin, JsonElement Zeile)>();
        var zuFragen = kontostand.Keys.Where(c => !Buchungsart.IstGeld(c)).Order(StringComparer.Ordinal).ToList();
        var ohneAuszug = coins.Where(c => !Buchungsart.IstGeld(c)).Except(zuFragen).ToList();
        var beginn = ab;
        for (var i = 0; i < zuFragen.Count; i++)
        {
            stand.Report(new Abrufstand($"Kontoauszug {zuFragen[i]}", i, zuFragen.Count));
            try
            {
                (var zeilen, beginn) = await AuszugAsync(zuFragen[i], beginn, abbruch);
                auszuege.AddRange(zeilen.Select(z => (zuFragen[i], z)));
            }
            catch (Boersenfehler e) when (e.Code is KeineWaehrung or WaehrungEntfernt)
            {
                ohneAuszug.Add(zuFragen[i]);
            }
        }

        var hinweise = new List<string>();
        if (beginn > ab)
            hinweise.Add($"bitcoin.de gibt auf diesem Weg erst Bewegungen ab {beginn:dd.MM.yyyy} heraus. Für die Zeit davor bitte den Kontoauszug je Coin als Datei einlesen.");
        if (ohneAuszug.Count > 0)
            hinweise.Add($"Zu {string.Join(", ", ohneAuszug.Distinct().Order(StringComparer.Ordinal))} gibt bitcoin.de keinen Kontoauszug mehr heraus.");
        return new Kontoabruf(Deute(auszuege).Where(f => f.Zeit >= beginn).ToList(), kontostand.Where(k => k.Value != 0m).ToDictionary(), Original())
        {
            Ab = beginn > ab ? beginn : null, OhneHeute = true, Hinweise = hinweise
        };
    }

    /// <summary>Wie weit zurück der Auszug reicht, sagt bitcoin.de nicht. Ist der gewünschte Tag zu alt, wird der nächste mögliche gesucht.</summary>
    private async Task<(List<JsonElement> Zeilen, DateTimeOffset Ab)> AuszugAsync(string coin, DateTimeOffset ab, CancellationToken abbruch)
    {
        var heute = new DateTimeOffset(Uhr.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);
        var moeglich = new[] { heute.AddYears(-5), heute.AddYears(-3), heute.AddYears(-2), heute.AddYears(-1), heute.AddDays(-180), heute.AddDays(-90), heute.AddDays(-30), heute.AddDays(-10) }.Where(t => t > ab);
        foreach (var beginn in moeglich.Prepend(ab))
        {
            try
            {
                var zeilen = new List<JsonElement>();
                for (var seite = 1; ; seite++)
                {
                    var von = Uri.EscapeDataString(beginn.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'+00:00'", CultureInfo.InvariantCulture));
                    var antwort = await Frage($"/{coin.ToLowerInvariant()}/account/ledger?type=all&datetime_start={von}&page={seite}", $"ledger/{coin}", abbruch, KostenAuszug);
                    zeilen.AddRange(Liste(antwort, "account_ledger"));
                    if (Teil(antwort, "page") is not { } blatt || seite >= Zahl(blatt, "last"))
                        return (zeilen, beginn);
                }
            }
            catch (Boersenfehler e) when (e.Code == ZuWeitZurueck)
            {
                // Mit einem jüngeren Tag noch einmal.
            }
        }
        throw new Boersenfehler("bitcoin.de gibt auf diesem Weg keinen Kontoauszug heraus. Bitte stattdessen den Kontoauszug je Coin als Datei einlesen.");
    }

    private static List<Fund> Deute(IReadOnlyList<(string Coin, JsonElement Zeile)> auszuege)
    {
        // Die Netzwerkgebühr einer Auszahlung ist eine eigene Zeile mit derselben Referenz.
        var gebuehren = auszuege.Where(a => Text(a.Zeile, "type") == "outgoing_fee_voluntary").GroupBy(a => (a.Coin, Text(a.Zeile, "reference")))
            .Where(g => g.Key.Item2 != "").ToDictionary(g => g.Key, g => -g.Sum(a => Zahl(a.Zeile, "cashflow")));
        var funde = new List<Fund>();
        var handel = new HashSet<string>();
        foreach (var (coin, z) in auszuege.OrderBy(a => Zeit(a.Zeile, "date")))
        {
            var (zeit, art, menge, referenz) = (Zeit(z, "date"), Text(z, "type"), Zahl(z, "cashflow"), Text(z, "reference"));
            if (Teil(z, "trade") is { ValueKind: JsonValueKind.Object } t && art is "buy" or "sell")
            {
                // Ein Tausch Coin gegen Coin steht in beiden Auszügen.
                var nummer = Text(t, "trade_id") is { Length: > 0 } id ? id : referenz;
                if (nummer == "" || handel.Add(nummer))
                    funde.Add(Handel(coin, zeit, menge, t));
            }
            else if (art == "outgoing_fee_voluntary")
            {
                if (referenz == "" && menge < 0m)
                    funde.Add(Fund.Aus(zeit, coin, -menge, 0m, null, "Netzwerkgebühr", Einstufung.Gebuehr));
            }
            else if (menge > 0m)
                funde.Add(art == "inpayment"
                    ? Fund.Ein(zeit, coin, menge, referenz, null)
                    : Fund.Ein(zeit, coin, menge, null, Benenne(art), art == "affiliate" ? Einstufung.OhneKosten : Buchungsart.Zugang(art)));
            else if (menge < 0m)
                funde.Add(art == "payout"
                    ? Fund.Aus(zeit, coin, -menge, gebuehren.Remove((coin, referenz), out var gebuehr) ? gebuehr : 0m, referenz, null)
                    : Fund.Aus(zeit, coin, -menge, 0m, null, Benenne(art)));
        }
        // Gehört zu einer Gebühr keine Auszahlung im selben Zeitraum, darf sie trotzdem nicht verschwinden.
        foreach (var ((coin, referenz), gebuehr) in gebuehren.Where(g => g.Value > 0m))
            funde.Add(Fund.Aus(auszuege.Where(a => a.Coin == coin && Text(a.Zeile, "reference") == referenz).Max(a => Zeit(a.Zeile, "date")), coin, gebuehr, 0m, null, "Netzwerkgebühr", Einstufung.Gebuehr));
        return funde;
    }

    private static Fund Handel(string coin, DateTimeOffset zeit, decimal menge, JsonElement trade)
    {
        var seiten = Seiten(trade, "").ToList();
        if (seiten.Count != 2 || seiten.All(s => s.Coin != coin))
            throw new FormatException("trade");
        var (eigene, andere) = seiten[0].Coin == coin ? (seiten[0], seiten[1]) : (seiten[1], seiten[0]);
        // Beim Paar „ethbtc“ wird ETH gehandelt und mit BTC bezahlt, egal in welchem der beiden Auszüge die Zeile steht.
        var paar = Text(trade, "trading_pair").ToUpperInvariant();
        var (ware, geld) = paar == andere.Coin + eigene.Coin ? (andere, eigene) : (eigene, andere);
        var gekauft = menge > 0m == (ware == eigene);
        var gebuehr = (geld.Coin, geld.Vor - geld.Nach);
        var fund = gekauft
            ? Fund.Tausch(zeit, geld.Coin, geld.Nach, ware.Coin, ware.Nach, [gebuehr])
            : Fund.Tausch(zeit, ware.Coin, ware.Vor, geld.Coin, geld.Vor, [gebuehr]);
        return Math.Abs(menge) == (menge > 0m ? eigene.Nach : eigene.Vor)
            ? fund : fund with { Vorbehalt = "Die Menge am Konto passt nicht zu diesem Handel. Bitte mit bitcoin.de vergleichen." };
    }

    private sealed record Seite(string Coin, decimal Vor, decimal Nach);

    /// <summary>Je nach Alter stehen die beiden Seiten unter „btc“ und „euro“ oder tiefer verschachtelt mit eigenem Feld „currency“.</summary>
    private static IEnumerable<Seite> Seiten(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object)
            return [];
        if (Teil(e, "before_fee") is null || Teil(e, "after_fee") is null)
            return e.EnumerateObject().SelectMany(p => Seiten(p.Value, p.Name));
        var coin = (Text(e, "currency") is { Length: > 0 } c ? c : name).ToUpperInvariant();
        return [new Seite(coin == "EURO" ? "EUR" : coin, Zahl(e, "before_fee"), Zahl(e, "after_fee"))];
    }

    private static string Benenne(string art) => art switch
    {
        "affiliate" => "Partnerprogramm",
        "welcome_btc" => "Willkommensbonus",
        "kickback" => "Gebührenerstattung",
        _ when art.StartsWith("buy_", StringComparison.Ordinal) => "Einkauf bei bitcoin.de",
        _ => art
    };

    private async Task<JsonElement> Frage(string pfad, string? aufheben, CancellationToken abbruch, int kosten = 2)
    {
        // bitcoin.de zählt mit. Vorher zu warten ist besser, als abgelehnt zu werden.
        if (_guthaben is { } g && g < kosten)
            await Task.Delay(TimeSpan.FromSeconds(kosten - g + 1), Uhr, abbruch);
        var antwort = await Hole(Adresse + pfad, aufheben, abbruch);
        _guthaben = Teil(antwort, "credits") is { ValueKind: JsonValueKind.Number } c ? c.GetInt32() : null;
        return antwort;
    }

    protected override void Unterschreibe(HttpRequestMessage anfrage)
    {
        // Jede Anfrage braucht eine höhere Zahl als die davor.
        _nonce = Math.Max(_nonce + 1, (Uhr.GetUtcNow() - DateTimeOffset.UnixEpoch).Ticks / TimeSpan.TicksPerMicrosecond);
        var nonce = _nonce.ToString(CultureInfo.InvariantCulture);
        var text = string.Join('#', "GET", anfrage.RequestUri!.AbsoluteUri, schluessel, nonce, LeereSumme);
        anfrage.Headers.Add("X-API-KEY", schluessel);
        anfrage.Headers.Add("X-API-NONCE", nonce);
        anfrage.Headers.Add("X-API-SIGNATURE", Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(geheimnis), Encoding.UTF8.GetBytes(text))));
    }

    protected override TimeSpan? Pause(HttpStatusCode status, JsonElement? inhalt, int versuch) => Code(inhalt) switch
    {
        FalscheNonce when versuch == 1 => TimeSpan.Zero,
        ZuWenigGuthaben => TimeSpan.FromSeconds(10),
        _ => base.Pause(status, inhalt, versuch)
    };

    protected override Boersenfehler Fehler(HttpStatusCode status, JsonElement? inhalt)
    {
        var code = Code(inhalt);
        return code switch
        {
            1 or 2 or 3 => new("bitcoin.de nimmt diesen Schlüssel nicht an. Ist er vollständig und auf bitcoin.de noch aktiv?", code),
            FalscheNonce => new("bitcoin.de hat die Abfrage abgelehnt, weil der Schlüssel gerade anderswo verwendet wird. Bitte einen eigenen Schlüssel nur für diese Anwendung anlegen.", code),
            5 => new("Der geheime Schlüssel passt nicht zum API-Schlüssel. Bitte beide noch einmal kopieren.", code),
            OhneRecht => new("Diesem Schlüssel fehlt ein Recht zum Lesen. Welche nötig sind, steht beim Eintragen des Schlüssels.", code),
            94 => new("Dieser Schlüssel ist auf andere IP-Adressen beschränkt. Bitte die Beschränkung auf bitcoin.de aufheben.", code),
            0 => Unbekannt(status, ""),
            _ => new(Unbekannt(status, $"Code {code}").Message, code)
        };
    }

    private static int Code(JsonElement? inhalt)
        => inhalt is { } i && Teil(i, "errors") is { ValueKind: JsonValueKind.Array } fehler && fehler.GetArrayLength() > 0 && Teil(fehler[0], "code") is { ValueKind: JsonValueKind.Number } c ? c.GetInt32() : 0;
}
