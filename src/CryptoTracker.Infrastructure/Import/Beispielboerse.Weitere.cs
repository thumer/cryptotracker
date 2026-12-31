using System.Net;
using System.Web;

namespace CryptoTracker.Infrastructure.Import;

public sealed partial class Beispielboerse
{
    private static HttpResponseMessage BitcoinDe(HttpRequestMessage anfrage)
    {
        string Kopf(string name) => anfrage.Headers.TryGetValues(name, out var werte) ? werte.First() : "";
        if (Kopf("X-API-KEY") is not ("beispiel" or "handeln") || Kopf("X-API-SIGNATURE").Length != 64)
            return Antwort(new { errors = new[] { new { message = "Invalid API key", code = 3 } }, credits = 20 }, HttpStatusCode.Forbidden);

        var angaben = HttpUtility.ParseQueryString(anfrage.RequestUri!.Query);
        var ab = DateTimeOffset.TryParse(angaben["datetime_start"], out var a) ? a : DateTimeOffset.MinValue;
        if (angaben["datetime_start"] is not null && ab < DateTimeOffset.UtcNow.AddYears(-2).AddDays(-1))
            return Antwort(new { errors = new[] { new { message = "Date too low", code = 25 } }, credits = 20 }, HttpStatusCode.UnprocessableEntity);

        HttpResponseMessage Auszug(params (string Date, object Zeile)[] zeilen) => Antwort(new
        {
            account_ledger = zeilen.Where(z => DateTimeOffset.Parse(z.Date, System.Globalization.CultureInfo.InvariantCulture) >= ab).Select(z => z.Zeile), page = new { current = 1, last = 1 }, errors = Array.Empty<object>(), credits = 20
        });
        return anfrage.RequestUri.AbsolutePath switch
        {
            "/v4/permissions" => Antwort(new
            {
                permissions = Kopf("X-API-KEY") == "handeln" ? new[] { "showAccountInfo", "showAccountLedger", "showPermissions", "createOrder" } : ["showAccountInfo", "showAccountLedger", "showPermissions"],
                errors = Array.Empty<object>(), credits = 20
            }),
            "/v4/account" => Antwort(new
            {
                data = new
                {
                    balances = new Dictionary<string, object> { ["btc"] = Bestand("0.1198"), ["eth"] = Bestand("0.495"), ["eur"] = Bestand("0") },
                    encrypted_information = new { uid = "wird-nicht-aufgehoben" }
                },
                errors = Array.Empty<object>(), credits = 20
            }),
            "/v4/btc/account/ledger" => Auszug(
                ("2026-02-03T19:20:11+01:00", new
                {
                    date = "2026-02-03T19:20:11+01:00", type = "buy", reference = "BSP001", cashflow = "0.02970000", balance = "0.12970000",
                    trade = new { trade_id = "BSP001", trading_pair = "btceur", price = "70000", btc = new { before_fee = "0.03000000", after_fee = "0.02970000" }, euro = new { before_fee = "2100,00", after_fee = "2079,00" } }
                }),
                ("2026-06-01T08:00:00+02:00", new { date = "2026-06-01T08:00:00+02:00", type = "payout", reference = "beispiel-btc-aus", cashflow = "-0.00980000", balance = "0.11990000" }),
                ("2026-06-01T08:00:00+02:00", new { date = "2026-06-01T08:00:00+02:00", type = "outgoing_fee_voluntary", reference = "beispiel-btc-aus", cashflow = "-0.00010000", balance = "0.11980000" })),
            "/v4/eth/account/ledger" => Auszug(
                ("2026-04-12T21:05:00+02:00", new
                {
                    date = "2026-04-12T21:05:00+02:00", type = "buy", reference = "BSP002", cashflow = "0.49500000", balance = "0.49500000",
                    trade = new
                    {
                        trade_id = "BSP002", trading_pair = "etheur", price = "2600", currency_to_trade = new { currency = "eth", before_fee = "0.50000000", after_fee = "0.49500000" },
                        currency_to_pay = new { currency = "eur", before_fee = "1300,00", after_fee = "1287,00" }
                    }
                })),
            _ => Antwort(new { errors = new[] { new { message = "Unknown", code = 35 } }, credits = 20 }, HttpStatusCode.NotFound)
        };

        static object Bestand(string menge) => new { available_amount = menge, reserved_amount = "0", total_amount = menge };
    }

    private const string Eur = "e0000000-0000-0000-0000-000000000001", Ada = "a0000000-0000-0000-0000-000000000001", Sol = "a0000000-0000-0000-0000-000000000002";

    private static HttpResponseMessage Bitpanda(HttpRequestMessage anfrage)
    {
        var schluessel = anfrage.Headers.TryGetValues("x-api-key", out var werte) ? werte.First() : "";
        if (schluessel is not ("beispiel" or "handeln"))
            return Antwort(new { error = new { code = "unauthorized" } }, HttpStatusCode.Unauthorized);
        var angaben = HttpUtility.ParseQueryString(anfrage.RequestUri!.Query);
        var ab = DateTimeOffset.TryParse(angaben["from"], out var a) ? a : DateTimeOffset.MinValue;

        object Teil(string wert, string tag, bool ein, string menge, string? handel = null, string konto = "MAIN") => new Dictionary<string, object?>
        {
            [wert == Eur ? "currency_id" : "asset_id"] = wert, ["flow"] = ein ? "INCOMING" : "OUTGOING", ["status"] = "BOOKED_BALANCE_CHANGED", ["credited_at"] = tag,
            ["asset_amount"] = new { value = menge }, ["fee_amount"] = new { value = "0" }, ["wallet_type"] = konto, ["wallet_id"] = konto + wert, ["trade"] = handel is null ? null : new { trade_id = handel }
        };
        (string Tag, string Art, object[] Teile)[] vorgaenge =
        [
            ("2026-07-01T06:00:00Z", "staking_reward", [Teil(Sol, "2026-07-01T06:00:00Z", true, "0.004", konto: "STAKING")]),
            ("2026-05-20T10:00:00Z", "stake", [Teil(Sol, "2026-05-20T10:00:00Z", false, "1"), Teil(Sol, "2026-05-20T10:00:00Z", true, "1", konto: "STAKING")]),
            ("2026-05-18T09:30:00Z", "buy", [Teil(Eur, "2026-05-18T09:30:00Z", false, "150.00", "t1"), Teil(Sol, "2026-05-18T09:30:00Z", true, "1.05", "t1")]),
            ("2026-05-17T09:30:00Z", "deposit", [Teil(Eur, "2026-05-17T09:30:00Z", true, "150.00")])
        ];
        return anfrage.RequestUri.AbsolutePath switch
        {
            "/v1/api-keys/current" => Antwort(new { data = new { label = "Beispiel", scopes = schluessel == "handeln" ? new[] { "balance", "transaction", "trading", "trading-write" } : ["balance", "transaction", "trading"], status = "ACTIVE" } }),
            "/v1/portfolio" => Antwort(new { data = new object[] { new { asset_id = Sol, balance = new { value = "1.054" } }, new { currency_id = Eur, balance = new { value = "0" } } } }),
            "/v1/currencies" => Antwort(new { data = new[] { new { id = Eur, symbol = "EUR", name = "Euro" } } }),
            "/v1/assets" => Antwort(new { data = new[] { new { id = Ada, symbol = "ADA", name = "Cardano", type = "CRYPTO", group = "CRYPTOCOIN" }, new { id = Sol, symbol = "SOL", name = "Solana", type = "CRYPTO", group = "CRYPTOCOIN" } }, has_next_page = false }),
            "/v1/operations" => Antwort(new
            {
                data = vorgaenge.Where(v => DateTimeOffset.Parse(v.Tag, System.Globalization.CultureInfo.InvariantCulture) >= ab).Select(v => new { operation_id = v.Tag, operation_type = v.Art, transactions = v.Teile }), has_next_page = false
            }),
            _ => Antwort(new { error = new { code = "not_found" } }, HttpStatusCode.NotFound)
        };
    }
}
