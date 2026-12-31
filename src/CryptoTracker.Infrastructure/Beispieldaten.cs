using System.Security.Cryptography;
using System.Text;
using CryptoTracker.Application;
using CryptoTracker.Application.Assistent;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Infrastructure;

/// <summary>Zwei erfundene Personen mit erfundenen Käufen, zum Ausprobieren und für Bilder.</summary>
public sealed class Beispieldaten : IGrundlagenquelle, IKursquelle, INachweisablage, ISicherungsquelle, IImportablage, ITageskurse, IBoersenzugaenge, IAssistentablage
{
    private const string MarktAnna = "anna_marktplatz", BoerseAnna = "anna_binance", LedgerAnna = "anna_ledger", MarktBert = "bert_marktplatz", LedgerBert = "bert_ledger", BrokerBert = "bert_broker", BoerseBert = "bert_binance";

    private readonly Lock _sperre = new();
    private readonly Dictionary<string, decimal?> _kurse = new() { [Grundlage.Kursschluessel("USDC", new DateOnly(2025, 2, 3))] = 0.97m };
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Boersenzugang> _zugaenge = new();
    /// <summary>Annas Börse hat eine Lücke und reicht nur bis Ende 2024, wie es auch unter „Zu klären“ steht.</summary>
    private Importbuch _importe = Application.Import.Importbuch.Leer with
    {
        Zeitraeume =
        [
            new Zeitraumangabe("b1", MarktAnna, new DateOnly(2017, 6, 1), new DateOnly(2026, 6, 30), null),
            new Zeitraumangabe("b2", BoerseAnna, new DateOnly(2018, 10, 1), new DateOnly(2021, 12, 31), null),
            new Zeitraumangabe("b3", BoerseAnna, new DateOnly(2023, 1, 1), new DateOnly(2024, 12, 31), null)
        ],
        OhneListe = [LedgerAnna, LedgerBert],
        Staende =
        [
            Stand("s1", LedgerAnna, new DateOnly(2021, 1, 5), new() { ["ETH"] = 6.997m }),
            Stand("s2", LedgerAnna, new DateOnly(2026, 12, 30), new() { ["ETH"] = 6.997m }),
            Stand("s3", LedgerBert, new DateOnly(2026, 12, 30), new() { ["BTC"] = 0.1339m, ["ADA"] = 51.2m }, "Vermutlich Staking, noch nicht eingetragen"),
            Stand("s4", BoerseAnna, new DateOnly(2026, 12, 30), new() { ["BTC"] = 0.2795m, ["ETH"] = 1.648m, ["ADA"] = 1855m, ["SOL"] = 35.4m, ["USDC"] = 4372.15m }, quelle: Standquelle.Boerse)
        ]
    };

    private static Standeintrag Stand(string id, string wallet, DateOnly tag, Dictionary<string, decimal> mengen, string? notiz = null, Standquelle quelle = Standquelle.Eingetragen)
        => new(id, wallet, tag, new DateTimeOffset(2026, 12, 30, 17, 0, 0, TimeSpan.Zero), quelle, mengen, notiz);

    private Grundlage _grundlage;

    public Beispieldaten() => _grundlage = Erstelle(Zuordnungsbuch.Leer, _importe);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> _nachweise = new();

    public Grundlage Lade() => _grundlage;

    public void Lege(string name, byte[] inhalt) => _nachweise[name] = inhalt;

    public byte[]? Hole(string name) => _nachweise.GetValueOrDefault(name);

    private Sicherungseinstellung _sicherung = Sicherungseinstellung.Leer;
    private DateTimeOffset _geaendert = DateTimeOffset.UtcNow;

    public Datenabzug Abzug() => new(
        [new Abzugsdatei("zuordnungen.json", System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(_grundlage.Buch)), .. _nachweise.Select(n => new Abzugsdatei("finanzamt/" + n.Key, n.Value))], _grundlage);

    public DateTimeOffset LetzteAenderung() => _geaendert;

    public bool Leer => false;

    public void SpieleEin(IReadOnlyList<Abzugsdatei> dateien) => throw new Sicherungsfehler("Hier sind schon Daten. Eingespielt wird nur, solange noch nichts da ist.");

    public Sicherungseinstellung Einstellung() => _sicherung;

    public void Aendere(Func<Sicherungseinstellung, Sicherungseinstellung> aenderung)
    {
        lock (_sperre)
            _sicherung = aenderung(_sicherung);
    }

    /// <summary>Bleibt nur bis zum Neustart erhalten.</summary>
    public void Aendere(Func<Zuordnungsbuch, Zuordnungsbuch> aenderung)
    {
        lock (_sperre)
            (_grundlage, _geaendert) = (Erstelle(aenderung(_grundlage.Buch), _importe), DateTimeOffset.UtcNow);
    }

    public Importbuch Importbuch() => _importe;

    public Daten Zeilen() => _importe.Ergaenze(Grunddaten().Daten);

    public Grundlage Probe(Importbuch buch)
    {
        lock (_sperre)
            return Erstelle(_grundlage.Buch, buch);
    }

    public void Aendere(Func<Importbuch, Importbuch> aenderung, IReadOnlyList<Abzugsdatei>? originale = null)
    {
        lock (_sperre)
        {
            _importe = aenderung(_importe);
            (_grundlage, _geaendert) = (Erstelle(_grundlage.Buch, _importe), DateTimeOffset.UtcNow);
        }
    }

    public void MerkeKurse(IReadOnlyDictionary<string, decimal?> kurse)
    {
        lock (_sperre)
        {
            foreach (var (schluessel, kurs) in kurse)
                _kurse[schluessel] = kurs;
            _grundlage = Erstelle(_grundlage.Buch, _importe);
        }
    }

    public async Task<decimal?> TageskursAsync(string symbol, DateOnly tag, CancellationToken abbruch = default) => (await LadeAsync(abbruch)).Fuer(symbol);

    private Assistentbuch _assistent = Application.Assistent.Assistentbuch.Leer;

    public Assistentbuch Assistentbuch() => _assistent;

    public void Aendere(Func<Assistentbuch, Assistentbuch> aenderung)
    {
        lock (_sperre)
            _assistent = aenderung(_assistent);
    }

    public Boersenzugang? Zugang(string wallet) => _zugaenge.GetValueOrDefault(wallet);

    public void Merke(string wallet, Boersenzugang? zugang)
    {
        if (zugang is null)
            _zugaenge.TryRemove(wallet, out _);
        else
            _zugaenge[wallet] = zugang;
    }

    public Task<Kursliste> LadeAsync(CancellationToken abbruch) => Task.FromResult(new Kursliste(
        new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero),
        new Dictionary<string, decimal> { ["BTC"] = 45000m, ["ETH"] = 1500m, ["ADA"] = 0.12m, ["SOL"] = 60m, ["USDC"] = 0.94m }));

    private Grundlage Erstelle(Zuordnungsbuch buch, Importbuch importe)
    {
        var (daten, entscheidungen) = Grunddaten();
        var alle = importe.Ergaenze(daten);
        return Grundlage.Berechne(importe.Ergaenze(entscheidungen), alle.Handel, alle.Transaktionen, _kurse, buch, beispiel: true);
    }

    private static (Daten Daten, Entscheidungen Entscheidungen) Grunddaten()
    {
        var id = 0;
        var handel = new List<Handelszeile>();
        var transaktionen = new List<Transaktionszeile>();

        static DateTimeOffset Am(int jahr, int monat, int tag, int stunde = 12) => new(jahr, monat, tag, stunde, 0, 0, TimeSpan.Zero);
        void Handel(DateTimeOffset zeit, string wallet, string von, decimal vonMenge, string nach, decimal nachMenge)
            => handel.Add(new Handelszeile(++id, zeit, wallet, von, vonMenge, 0m, nach, nachMenge, 0m));
        void Bewegung(DateTimeOffset zeit, string wallet, bool eingang, string symbol, decimal menge, decimal gebuehr = 0m, string? hash = null, string? kommentar = null, string? adresse = null)
            => transaktionen.Add(new Transaktionszeile(++id, zeit, wallet, eingang, symbol, menge, gebuehr, hash, null, kommentar, Adresse: adresse));
        // Erfunden, aber im richtigen Format, damit es einen Link gibt; der Explorer kennt sie nicht.
        string Nummer(string symbol, string zusatz = "")
        {
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"beispiel-{id}{zusatz}")));
            return symbol switch { "BTC" => hash, "ETH" => "0x" + hash, _ => $"beispiel-{id}" };
        }
        static string? Adresse(string symbol, string wallet)
        {
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"beispiel-{wallet}")));
            return symbol switch { "BTC" => "bc1q" + hash[..38].Replace('b', 'q').Replace('1', 'z'), "ETH" => "0x" + hash[..40], _ => null };
        }
        void Transfer(DateTimeOffset zeit, string von, string nach, string symbol, decimal menge, decimal gebuehr, string? abgang = null, string? zugang = null)
        {
            var hash = Nummer(symbol);
            Bewegung(zeit, von, false, symbol, menge, gebuehr, abgang ?? hash, adresse: Adresse(symbol, nach));
            Bewegung(zeit.AddMinutes(20), nach, true, symbol, menge - gebuehr, 0m, zugang ?? hash);
        }

        // Altbestand: Bitcoin gekauft, ein Teil über die Börse in Ethereum und Cardano getauscht.
        Handel(Am(2017, 6, 12), MarktAnna, "EUR", 900m, "BTC", 0.4m);
        Handel(Am(2018, 9, 3), MarktAnna, "EUR", 1200m, "BTC", 0.2m);
        Transfer(Am(2018, 10, 1), MarktAnna, BoerseAnna, "BTC", 0.5m, 0.0005m, "Auszahlung beispiel-1", "Internal transfer beispiel-1");
        Handel(Am(2018, 10, 2), BoerseAnna, "BTC", 0.2m, "ETH", 5m);
        Handel(Am(2019, 2, 14), BoerseAnna, "BTC", 0.02m, "ADA", 1800m);
        Handel(Am(2020, 5, 20), MarktAnna, "EUR", 400m, "ETH", 2m);
        Transfer(Am(2020, 6, 1), MarktAnna, LedgerAnna, "ETH", 2m, 0.001m);
        Transfer(Am(2020, 12, 1), BoerseAnna, LedgerAnna, "ETH", 5m, 0.002m);

        // Neubestand: zwei Käufe, ein Teil weitergetauscht, ein Verkauf und eine Zahlung.
        Handel(Am(2022, 11, 28), MarktAnna, "EUR", 1500m, "ETH", 1.25m);
        Handel(Am(2023, 3, 8), MarktAnna, "EUR", 2100m, "ETH", 1.4m);
        Transfer(Am(2023, 3, 9), MarktAnna, BoerseAnna, "ETH", 2.65m, 0.002m, zugang: Nummer("ETH", "-zugang"));
        Handel(Am(2023, 9, 14), BoerseAnna, "ETH", 1m, "SOL", 85m);
        Handel(Am(2024, 3, 11), BoerseAnna, "SOL", 30m, "USDC", 4400m);
        Handel(Am(2024, 11, 22), BoerseAnna, "SOL", 20m, "EUR", 4600m);
        Bewegung(Am(2025, 2, 3), BoerseAnna, false, "USDC", 40m, 0.5m, null, "Zahlung Hosting");
        Bewegung(Am(2024, 6, 1), BoerseAnna, true, "SOL", 0.4m, 0m, null, "Staking");
        Bewegung(Am(2025, 5, 5), BoerseAnna, true, "ADA", 55m, 0m, null, "Eingang ohne Beleg");

        Handel(Am(2021, 1, 15), MarktBert, "EUR", 1000m, "BTC", 0.034m);
        Handel(Am(2022, 12, 19), MarktBert, "EUR", 1600m, "BTC", 0.1m);
        Transfer(Am(2022, 12, 20), MarktBert, LedgerBert, "BTC", 0.134m, 0.0001m);

        // Coins aus drei Quellen liegen gemeinsam auf der Börse, nur ein Teil geht weiter: Welche das waren, kann nur Bert sagen.
        Handel(Am(2022, 12, 28), MarktBert, "EUR", 13m, "ADA", 50m);
        Handel(Am(2023, 1, 4), BrokerBert, "EUR", 5m, "ADA", 20m);
        Handel(Am(2023, 1, 7), BrokerBert, "EUR", 9m, "ADA", 30m);
        Handel(Am(2023, 1, 9), BoerseBert, "EUR", 15m, "ADA", 50m);
        Transfer(Am(2023, 1, 10), MarktBert, BoerseBert, "ADA", 50m, 0m);
        Transfer(Am(2023, 1, 11), BrokerBert, BoerseBert, "ADA", 50m, 0m);
        Transfer(Am(2023, 1, 20), BoerseBert, LedgerBert, "ADA", 50m, 0m);

        var entscheidungen = new Entscheidungen
        {
            Wallets =
            [
                new Wallet(MarktAnna, "Anna"), new Wallet(BoerseAnna, "Anna"), new Wallet(LedgerAnna, "Anna", Topf.Altbestand),
                new Wallet(MarktBert, "Bert"), new Wallet(LedgerBert, "Bert"), new Wallet(BrokerBert, "Bert"), new Wallet(BoerseBert, "Bert")
            ],
            Walletnamen = new Dictionary<string, string>
            {
                [MarktAnna] = "bitcoin.de", [BoerseAnna] = "Binance", [LedgerAnna] = "Ledger", [MarktBert] = "bitcoin.de", [LedgerBert] = "Ledger", [BrokerBert] = "Bitpanda", [BoerseBert] = "Binance"
            },
            Regeln = [new Kommentarregel("Zahlung", false, Einstufung.Zahlung), new Kommentarregel("Staking", true, Einstufung.OhneKosten)],
            OffenePunkte = [new OffenerPunkt("Kontoauszug 2025 fehlt", "Der Auszug der Börse reicht nur bis Ende 2024.")]
        };
        return (new Daten(handel, transaktionen), entscheidungen);
    }
}
