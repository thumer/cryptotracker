using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;

namespace CryptoTracker.Infrastructure.Import;

/// <summary>
/// Antwortet anstelle der Börsen mit erfundenen Daten, zum Ausprobieren und Testen. Es geht nichts hinaus.
/// Der Schlüssel „beispiel“ darf nur lesen, „handeln“ dürfte auch handeln; jeder andere ist unbekannt.
/// </summary>
public sealed partial class Beispielboerse : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken abbruch)
    {
        // Ein wenig Zeit, damit der Fortschritt zu sehen ist.
        await Task.Delay(15, abbruch);
        return anfrage.RequestUri!.Host switch
        {
            "api.bitcoin.de" => BitcoinDe(anfrage),
            "api.public.bitpanda.com" => Bitpanda(anfrage),
            _ => Binance(anfrage)
        };
    }

    private static HttpResponseMessage Binance(HttpRequestMessage anfrage)
    {
        var pfad = anfrage.RequestUri!.AbsolutePath;
        var angaben = HttpUtility.ParseQueryString(anfrage.RequestUri.Query);
        if (pfad == "/api/v3/time")
            return Antwort(new { serverTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        if (pfad == "/api/v3/exchangeInfo")
            return Antwort(new { symbols = new[] { Paar("SOL", "USDC"), Paar("ADA", "USDC"), Paar("SOL", "EUR"), Paar("BNB", "USDC"), Paar("DOGE", "USDT") } });

        var schluessel = anfrage.Headers.TryGetValues("X-MBX-APIKEY", out var werte) ? werte.First() : "";
        if (schluessel is not ("beispiel" or "handeln") || angaben["signature"] is not { Length: 64 })
            return Antwort(new { code = -2015, msg = "Invalid API-key, IP, or permissions for action." }, HttpStatusCode.Unauthorized);

        var von = long.Parse(angaben["startTime"] ?? angaben["beginTime"] ?? "0");
        var bis = long.Parse(angaben["endTime"] ?? long.MaxValue.ToString());
        bool Drin(long zeit) => zeit >= von && zeit <= bis;
        return pfad switch
        {
            "/sapi/v1/account/apiRestrictions" => Antwort(new { ipRestrict = false, enableReading = true, enableWithdrawals = false, enableSpotAndMarginTrading = schluessel == "handeln" }),
            "/sapi/v1/capital/deposit/hisrec" => Antwort(new[]
            {
                new { amount = "0.75", coin = "ETH", status = 1, txId = "0xbeispiel-ein-1", insertTime = Am(2026, 2, 11, 9) }
            }.Where(z => Drin(z.insertTime))),
            "/sapi/v1/capital/withdraw/history" => Antwort(new[]
            {
                new { amount = "12", transactionFee = "0.001", coin = "SOL", status = 6, txId = "beispiel-aus-1", applyTime = "2026-05-04 18:20:11", Ms = Am(2026, 5, 4, 18) },
                new { amount = "1", transactionFee = "0.001", coin = "SOL", status = 1, txId = "", applyTime = "2026-05-04 18:02:40", Ms = Am(2026, 5, 4, 18) }
            }.Where(z => Drin(z.Ms))),
            "/sapi/v1/convert/tradeFlow" => Antwort(new
            {
                moreData = false,
                list = new[] { new { orderStatus = "SUCCESS", fromAsset = "ADA", fromAmount = "500", toAsset = "USDC", toAmount = "310.5", createTime = Am(2026, 3, 2, 7) } }.Where(z => Drin(z.createTime))
            }),
            "/sapi/v1/fiat/payments" => Antwort(new
            {
                data = angaben["transactionType"] == "0"
                    ? new[] { new { sourceAmount = "200.00", fiatCurrency = "EUR", obtainAmount = "1.35", cryptoCurrency = "SOL", totalFee = "3.60", status = "Completed", createTime = Am(2026, 1, 20, 19) } }.Where(z => Drin(z.createTime))
                    : []
            }),
            "/sapi/v1/asset/assetDividend" => Antwort(new
            {
                rows = Enumerable.Range(1, 6).Select(m => new { amount = "0.0125", asset = "SOL", divTime = Am(2026, m, 28, 3), enInfo = "SOL Staking Rewards" }).Where(z => Drin(z.divTime))
            }),
            "/sapi/v1/asset/dribblet" => Antwort(new { total = 0, userAssetDribblets = Array.Empty<object>() }),
            "/api/v3/account" => Antwort(new { balances = new[]
            {
                new { asset = "SOL", free = "26.82", locked = "0" }, new { asset = "USDC", free = "2891.219", locked = "0" }, new { asset = "LDUSDC", free = "1500", locked = "0" },
                new { asset = "ETH", free = "2.398", locked = "0" }, new { asset = "BTC", free = "0.2795", locked = "0" }, new { asset = "ADA", free = "1300", locked = "0" }
            } }),
            "/api/v3/myTrades" => Antwort(angaben["symbol"] == "SOLUSDC" && angaben["fromId"] == "0"
                ? new[]
                {
                    new { id = 41L, qty = "4", quoteQty = "560", commission = "0.004", commissionAsset = "SOL", isBuyer = true, time = Am(2026, 4, 14, 10) },
                    new { id = 42L, qty = "2", quoteQty = "281", commission = "0.281", commissionAsset = "USDC", isBuyer = false, time = Am(2026, 6, 9, 16) }
                }
                : []),
            _ => Antwort(new { code = -1, msg = "unbekannt" }, HttpStatusCode.NotFound)
        };
    }

    private static object Paar(string basis, string gegen) => new { symbol = basis + gegen, baseAsset = basis, quoteAsset = gegen };

    private static long Am(int jahr, int monat, int tag, int stunde) => new DateTimeOffset(jahr, monat, tag, stunde, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static HttpResponseMessage Antwort(object inhalt, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(JsonSerializer.Serialize(inhalt), Encoding.UTF8, "application/json") };
}
