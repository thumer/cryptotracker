using System.Text;
using ClosedXML.Excel;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain.Uebernahme;
using CryptoTracker.Infrastructure.Import;
using FluentAssertions;

namespace CryptoTracker.Tests.Import;

/// <summary>Aufbau wie die echten Exporte, Inhalt erfunden.</summary>
public class DateileserTests
{
    private static IReadOnlyList<Fund> Lies(string name, params string[] zeilen) => new Dateileser().Lies(name, Encoding.UTF8.GetBytes(string.Join("\r\n", zeilen))).Funde;

    private static DateTimeOffset Utc(int jahr, int monat, int tag, int stunde = 0, int minute = 0, int sekunde = 0) => new(jahr, monat, tag, stunde, minute, sekunde, TimeSpan.Zero);

    [Theory]
    [InlineData("0.5ETH", "1000USDT")]
    [InlineData("1000USDT", "0.5ETH")] // In manchen Exporten sind die Mengen vertauscht.
    public void BinanceHandel_ErkenntDieGehandelteMengeAmPaar(string executed, string amount)
    {
        var fund = Lies("trades.csv", "\"Date(UTC)\",\"Pair\",\"Side\",\"Price\",\"Executed\",\"Amount\",\"Fee\"",
            $"\"2024-03-01 10:11:12\",\"ETHUSDT\",\"BUY\",\"2000\",\"{executed}\",\"{amount}\",\"0.0005ETH\"").Should().ContainSingle().Subject;

        fund.Handel.Should().BeEquivalentTo(new Handelszeile(0, Utc(2024, 3, 1, 10, 11, 12), "", "USDT", 1000m, 0m, "ETH", 0.5m, 0.0005m));
    }

    [Fact]
    public void BinanceHandel_GebuehrInFremdemCoin()
    {
        var handel = Lies("trades.csv", "Date(UTC),Pair,Side,Price,Executed,Amount,Fee", "2024-03-01 10:11:12,ETHUSDT,SELL,2000,1ETH,\"2,000USDT\",0.003BNB").Single().Handel!;

        handel.Should().BeEquivalentTo(new Handelszeile(0, Utc(2024, 3, 1, 10, 11, 12), "", "ETH", 1m, 0m, "USDT", 2000m, 0m, "BNB", 0.003m));
    }

    [Fact]
    public void BinanceListe_AusEinemDeutschenExcelGespeichert()
        => Lies("withdraw.csv", "Date(UTC);Coin;Network;Amount;TransactionFee;TXID", "09.08.2023 19:02;LTC;LTC;1,999;0,001;abc").Single().Bewegung!.Menge.Should().Be(2m);

    [Fact]
    public void BinanceExcel_MitTitelblockUndZeitzone()
    {
        using var mappe = new XLWorkbook();
        var blatt = mappe.AddWorksheet("sheet1");
        blatt.Cell("A1").Value = "Withdraw History";
        blatt.Cell("A3").Value = "Period(UTC+1)";
        string[] kopf = ["Time", "Coin", "Network", "Amount", "Fee", "Address", "TXID", "Status"];
        string[][] zeilen = [["24-07-01 00:30:00", "SOL", "SOL", "2", "0.01", "erfunden", "abc", "Completed"], ["24-07-02 08:00:00", "SOL", "SOL", "1", "0.01", "erfunden", "", "Rejected"]];
        for (var s = 0; s < kopf.Length; s++)
        {
            blatt.Cell(10, s + 1).Value = kopf[s];
            for (var z = 0; z < zeilen.Length; z++)
                blatt.Cell(11 + z, s + 1).Value = zeilen[z][s];
        }
        using var speicher = new MemoryStream();
        mappe.SaveAs(speicher);

        var gelesen = new Dateileser().Lies("export.xlsx", speicher.ToArray());

        gelesen.Art.Should().Be("Auszahlungen");
        gelesen.Funde[0].Bewegung.Should().BeEquivalentTo(new Transaktionszeile(0, Utc(2024, 6, 30, 23, 30), "", false, "SOL", 2.01m, 0.01m, "abc", null, null, Adresse: "erfunden"));
        gelesen.Funde[1].Ausgelassen.Should().Contain("Rejected");
    }

    [Fact]
    public void BinanceKontoauszug_SetztEinenKaufWiederZusammen()
    {
        var funde = Lies("auszug.csv", "User_ID,UTC_Time,Account,Operation,Coin,Change,Remark",
            "1,2024-03-01 10:00:00,Spot,Transaction Buy,ETH,0.3,",
            "1,2024-03-01 10:00:00,Spot,Transaction Buy,ETH,0.2,",
            "1,2024-03-01 10:00:01,Spot,Transaction Spend,USDC,-1000,",
            "1,2024-03-01 10:00:01,Spot,Transaction Fee,BNB,-0.002,",
            "1,2024-03-02 10:00:00,Spot,Staking Rewards,SOL,0.1,",
            "1,2024-03-03 10:00:00,Earn,Simple Earn Flexible Interest,USDC,0.5,",
            "1,2024-03-04 10:00:00,Spot,Simple Earn Flexible Subscription,USDC,-50,",
            "1,2024-03-05 10:00:00,Spot,Deposit,EUR,500,",
            "1,2024-03-06 10:00:00,Spot,Withdraw,SOL,-3,Withdraw fee is included");

        funde.Single(f => f.Handel is not null).Handel.Should().BeEquivalentTo(new Handelszeile(0, Utc(2024, 3, 1, 10), "", "USDC", 1000m, 0m, "ETH", 0.5m, 0m, "BNB", 0.002m));
        funde.Single(f => f.Bewegung is { Symbol: "SOL", Eingang: true }).Bewegung!.Einstufung.Should().Be(Einstufung.OhneKosten);
        funde.Single(f => f.Bewegung is { Symbol: "USDC", Eingang: true }).Bewegung!.Einstufung.Should().Be(Einstufung.LaufendeEinkunft);
        funde.Single(f => f.Bewegung is { Symbol: "USDC", Eingang: false }).Ausgelassen.Should().Contain("umgebucht");
        funde.Single(f => f.Bewegung?.Symbol == "EUR").Ausgelassen.Should().NotBeNull();
        funde.Single(f => f.Bewegung is { Symbol: "SOL", Eingang: false }).Vorbehalt.Should().Contain("Netzwerkgebühr");
    }

    [Fact]
    public void BitcoinDe_RechnetOrtszeitUmUndOrdnetDieNetzwerkgebuehrZu()
    {
        var funde = Lies("btc_account_statement.csv",
            "Datum;Typ;Währung;Referenz;BTC-Adresse;Kurs;\"Einheit (Kurs)\";\"BTC vor Gebühr\";\"Menge vor Gebühr\";\"Einheit (Menge vor Gebühr)\";\"BTC nach Bitcoin.de-Gebühr\";\"Menge nach Bitcoin.de-Gebühr\";\"Einheit (Menge nach Bitcoin.de-Gebühr)\";\"Zu- / Abgang\";Kontostand",
            "\"2023-07-01 12:00:00\";Kauf;BTC;REF1;;25000;\"BTC / EUR\";0.1;2500;EUR;0.099;2487.5;EUR;0.099;0.099",
            "\"2023-12-01 12:00:00\";Auszahlung;BTC;tx1;ziel1;;;;;;;;;-0.09;0.009",
            "\"2023-12-01 12:00:00\";Netzwerk-Gebühr;BTC;tx1;;;;;;;;;;-0.0001;0.0089");

        funde.Should().HaveCount(2);
        funde[0].Handel.Should().BeEquivalentTo(new Handelszeile(0, Utc(2023, 7, 1, 10), "", "EUR", 2487.5m, 12.5m, "BTC", 0.099m, 0m));
        funde[1].Bewegung.Should().BeEquivalentTo(new Transaktionszeile(0, Utc(2023, 12, 1, 11), "", false, "BTC", 0.0901m, 0.0001m, "tx1", null, null, Adresse: "ziel1"));
    }

    [Fact]
    public void LedgerLive_DerBetragEnthaeltDieGebuehrSchon()
    {
        var funde = Lies("ledgerlive.csv",
            "Operation Date,Status,Currency Ticker,Operation Type,Operation Amount,Operation Fees,Operation Hash,Account Name,Account xpub,Countervalue Ticker,Countervalue at Operation Date,Countervalue at CSV Export",
            "2024-05-01T08:00:00.000Z,Confirmed,ETH,IN,1.5,0.001,h1,Konto,x,EUR,1,1",
            "2024-05-02T08:00:00.000Z,Confirmed,ETH,OUT,0.501,0.001,h2,Konto,x,EUR,1,1",
            "2024-05-03T08:00:00.000Z,Confirmed,ETH,FEES,0.002,0.002,h3,Konto,x,EUR,1,1");

        funde.Select(f => (f.Bewegung!.Eingang, f.Bewegung.Menge, f.Bewegung.Netto, f.Bewegung.Einstufung)).Should().Equal(
            (true, 1.5m, 1.5m, null), (false, 0.501m, 0.5m, null), (false, 0.002m, 0.002m, Einstufung.Gebuehr));
    }

    [Fact]
    public void EigeneListe_MitDatumTypCoinUndMenge()
    {
        var funde = Lies("liste.csv", "Datum;Typ;Coin;Amount;Fee;TXID;Kommentar", "2024-05-01 08:00:00;Eingang;SOL;1,234;;;Airdrop", "2024-05-02 08:00:00;Ausgang;SOL;1;0.1;h;");

        funde[0].Bewegung!.Einstufung.Should().Be(Einstufung.OhneKosten);
        funde[0].Bewegung!.Menge.Should().Be(1.234m, "hier trennt das Komma die Nachkommastellen");
        funde[1].Bewegung!.Menge.Should().Be(1.1m);
    }

    [Theory]
    [InlineData("unbekannt.csv", "a,b,c", "1,2,3", "*kein Export, den ich kenne*")]
    [InlineData("kauf.csv", "Datum;Symbol;Menge", "2024-01-01;BTC;1", "*Kontoauszug je Coin*")]
    [InlineData("leer.csv", "Date(UTC),Pair,Side,Price,Executed,Amount,Fee", "", "*steht kein Eintrag*")]
    [InlineData("kaputt.csv", "Date(UTC),Pair,Side,Price,Executed,Amount,Fee", "2024-03-01 10:11:12,ETHUSDT,BUY,2000,viel,1000USDT,0ETH", "*Zeile 2*nichts übernommen*")]
    public void UnpassendeDatei_SagtWasZuTunIst(string name, string kopf, string zeile, string meldung)
        => FluentActions.Invoking(() => Lies(name, kopf, zeile)).Should().Throw<NichtLesbar>().WithMessage(meldung);
}
