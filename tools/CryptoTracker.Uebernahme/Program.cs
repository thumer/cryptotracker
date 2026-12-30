using System.Globalization;
using System.Text;
using CryptoTracker.Application;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;
using CryptoTracker.Infrastructure;
using Microsoft.Data.SqlClient;

// holen <Ordner>   liest die Datenbank in daten.json (braucht SQLSERVER, SQLDATABASE und SQLTOKEN)
// kurse <Ordner>   holt fehlende Tageskurse (nur Coin und Datum gehen hinaus) in kurse.json
// rechnen <Ordner> rechnet aus daten.json, entscheidungen.json und kurse.json den bericht.md
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-AT");
Console.OutputEncoding = Encoding.UTF8;

if (args.Length != 2)
{
    Console.Error.WriteLine("Aufruf: holen|kurse|rechnen <Ordner>");
    return 1;
}

var ordner = new LokalerOrdner(args[1]);
switch (args[0])
{
    case "holen":
        await Holen();
        return 0;
    case "kurse":
        await Kurse();
        return 0;
    case "rechnen":
        Rechnen();
        return 0;
    default:
        Console.Error.WriteLine($"Unbekannter Befehl {args[0]}");
        return 1;
}

async Task Holen()
{
    string Umgebung(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} fehlt.");
    await using var verbindung = new SqlConnection(new SqlConnectionStringBuilder
    {
        DataSource = Umgebung("SQLSERVER"), InitialCatalog = Umgebung("SQLDATABASE"), Encrypt = true, ApplicationIntent = ApplicationIntent.ReadOnly
    }.ConnectionString) { AccessToken = Umgebung("SQLTOKEN") };
    await verbindung.OpenAsync();

    var handel = new List<Handelszeile>();
    await using (var befehl = new SqlCommand(
        """
        SELECT s.Id, s.DateTime, w.Name, s.Symbol, s.Quantity, s.Fee, b.Symbol, b.Quantity, b.Fee,
               CASE WHEN s.ForeignFee > 0 THEN s.ForeignFeeSymbol ELSE b.ForeignFeeSymbol END, s.ForeignFee + b.ForeignFee
        FROM CryptoTrades s JOIN CryptoTrades b ON b.Id = s.OppositeTradeId JOIN Wallets w ON w.Id = s.WalletId
        WHERE s.TradeType = 1 ORDER BY s.DateTime, s.Id
        """, verbindung))
    await using (var r = await befehl.ExecuteReaderAsync())
        while (await r.ReadAsync())
            handel.Add(new Handelszeile(r.GetInt32(0), r.GetDateTimeOffset(1), r.GetString(2), r.GetString(3), r.GetDecimal(4), r.GetDecimal(5),
                r.GetString(6), r.GetDecimal(7), r.GetDecimal(8), r.IsDBNull(9) ? null : r.GetString(9), r.GetDecimal(10)));

    var transaktionen = new List<Transaktionszeile>();
    await using (var befehl = new SqlCommand(
        """
        SELECT t.Id, t.DateTime, w.Name, t.TransactionType, t.Symbol, t.Quantity, t.Fee, t.TransactionId, t.OppositeTransactionId, t.Comment
        FROM CryptoTransactions t JOIN Wallets w ON w.Id = t.WalletId WHERE t.IsHidden = 0 ORDER BY t.DateTime, t.Id
        """, verbindung))
    await using (var r = await befehl.ExecuteReaderAsync())
        while (await r.ReadAsync())
            transaktionen.Add(new Transaktionszeile(r.GetInt32(0), r.GetDateTimeOffset(1), r.GetString(2), r.GetInt32(3) == 1, r.GetString(4),
                r.GetDecimal(5), r.GetDecimal(6), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetInt32(8), r.IsDBNull(9) ? null : r.GetString(9)));

    ordner.Schreibe(new Daten(handel, transaktionen));
    Console.WriteLine($"{handel.Count} Handel, {transaktionen.Count} Transaktionen (ohne ausgeblendete).");
}

async Task Kurse()
{
    var kurse = ordner.LiesKurse();
    using var http = new HttpClient();
    var boerse = new Binancekurse(http, TimeProvider.System);
    async Task<(string, decimal?)> Kurs(string symbol, DateOnly tag) => (Grundlage.Kursschluessel(symbol, tag), await boerse.TageskursAsync(symbol, tag));

    foreach (var gruppe in ordner.Lade().FehlendeKurse.Chunk(8))
        foreach (var (schluessel, kurs) in await Task.WhenAll(gruppe.Select(f => Kurs(f.Symbol, f.Tag))))
            kurse[schluessel] = kurs;
    ordner.Schreibe(kurse);
    Console.WriteLine($"{kurse.Count} Kurse, ohne Ergebnis: {string.Join(", ", kurse.Where(k => k.Value is null).Select(k => k.Key))}");
}

void Rechnen()
{
    var (entscheidungen, u, e, fehlend, _) = ordner.Lade();
    var t = new StringBuilder("# Übernahme: Bestand, Herkunft, offene Punkte\n");
    string M(decimal menge) => menge.ToString("#,##0.########");
    string E(decimal? betrag) => betrag is { } b ? b.ToString("#,##0.00") + " €" : "Kurs fehlt";

    t.AppendLine("\n## Bestand\n\n| Wallet | Coin | Topf | Menge | Posten | Kosten | Ursprünglich eingesetzt |\n|---|---|---|---:|---:|---:|---:|");
    foreach (var g in e.Bestand.GroupBy(p => (p.Wallet, p.Symbol, p.Topf)))
        t.AppendLine($"| {g.Key.Wallet} | {g.Key.Symbol} | {g.Key.Topf} | {M(g.Sum(p => p.Menge))} | {g.Count()} | {E(g.Any(p => p.Anschaffungskosten is null) ? null : g.Sum(p => p.Anschaffungskosten))} | {E(g.Sum(p => p.Einstand))} |");

    // Gegenprobe ohne Rechenkern: Summe aller Zeilen je Wallet und Coin.
    var daten = ordner.LiesDaten();
    var roh = daten.Handel.SelectMany(h => new[]
        {
            (h.Wallet, Symbol: h.VonSymbol, Menge: -h.VonMenge - h.VonGebuehr), (h.Wallet, Symbol: h.NachSymbol, Menge: h.NachMenge - h.NachGebuehr),
            (h.Wallet, Symbol: h.FremdSymbol ?? "", Menge: -h.FremdGebuehr)
        })
        .Concat(daten.Transaktionen.Select(x => (x.Wallet, x.Symbol, Menge: x.Eingang ? x.Netto : -x.Menge)))
        .Where(x => x.Symbol is not ("EUR" or ""))
        .GroupBy(x => (x.Wallet, x.Symbol)).ToDictionary(g => g.Key, g => g.Sum(x => x.Menge));
    var gerechnet = e.Bestand.GroupBy(p => (p.Wallet, p.Symbol)).ToDictionary(g => g.Key, g => g.Sum(p => p.Menge));
    t.AppendLine("\n## Gegenprobe: Abweichung von der Summe der Rohzeilen\n");
    foreach (var (schluessel, menge) in roh.OrderBy(r => r.Key))
        if (Math.Abs(gerechnet.GetValueOrDefault(schluessel) - menge) > 0.00000001m)
            t.AppendLine($"- {schluessel.Wallet} {schluessel.Symbol}: Rohsumme {M(menge)}, gerechnet {M(gerechnet.GetValueOrDefault(schluessel))}");
    t.AppendLine($"\n{roh.Count} Kombinationen aus Wallet und Coin geprüft.");

    t.AppendLine("\n## Jahre\n\n| Person | Jahr | Gewinne 174 | Verluste 176 | davon Zahlungen | § 31 | Steuerfrei erlöst | Offene Steuer | Vollständig |\n|---|---|---:|---:|---:|---:|---:|---:|---|");
    foreach (var (person, jahr) in e.Realisierungen.Select(r => (r.Person, r.Tag.Year)).Distinct().Order())
    {
        var j = Jahresergebnis.Berechne(e, person, jahr);
        t.AppendLine($"| {person} | {jahr} | {E(j.Kz174)} | {E(j.Kz176)} | {E(j.DavonZahlungen)} | {E(j.Spekulation)} | {E(j.SteuerfreierErloes)} | {E(j.OffeneSteuer)} | {(j.Vollstaendig ? "ja" : "nein")} |");
    }

    t.AppendLine("\n## Übergaben an eine andere Person\n");
    foreach (var x in e.Uebergaben)
        t.AppendLine($"- {x.Tag}: {x.VonPerson} → {x.AnPerson}, {M(x.Menge)} {x.Symbol} ({x.Topf}, {x.VorgangId}){(x.Treuhand ? ", gehörte ihr schon vorher" : "")}");

    t.AppendLine("\n## Hinweise des Rechenkerns\n");
    foreach (var h in e.Hinweise)
        t.AppendLine($"- {h.Code}: {Steuerregeln.Tag(h.Zeit)} {h.Wallet} {M(h.Menge)} {h.Symbol} ({h.VorgangId})");

    t.AppendLine("\n## Nicht eingeordnet\n");
    foreach (var k in u.Klaerfaelle)
        t.AppendLine($"- X{k.Zeile.Id} {k.Zeile.Zeit:dd.MM.yyyy HH:mm} {k.Zeile.Wallet} {(k.Zeile.Eingang ? "Eingang" : "Ausgang")} {M(k.Zeile.Menge)} {k.Zeile.Symbol}: {k.Zeile.Kommentar}");

    t.AppendLine("\n## Verknüpfte Transfers\n");
    foreach (var v in u.Verknuepfungen.OrderBy(v => v.Durch).ThenBy(v => v.AbgangId))
        t.AppendLine($"- X{v.AbgangId} → X{v.ZugangId} über {v.Durch}, Abstand {v.Abstand.TotalMinutes:0} min, Unterschied {M(v.Unterschied)}");

    t.AppendLine("\n## Herkunft je Ledger-Bestand\n");
    foreach (var (wallet, symbol) in e.Bestand.Where(p => entscheidungen.Wallets.Any(w => w.Name == p.Wallet) && p.Wallet.StartsWith("ledger", StringComparison.OrdinalIgnoreCase)).Select(p => (p.Wallet, p.Symbol)).Distinct())
    {
        var weg = Weg.ZumBestand(e, wallet, symbol);
        t.AppendLine($"### {symbol} auf {wallet}: {weg.Ursprung.Count} Anfänge, {weg.Bloecke.Count} Blöcke, {E(weg.Ursprung.Sum(b => b.Einstand))} eingesetzt\n");
        foreach (var b in weg.Ursprung)
            t.AppendLine($"- {b.Art} {b.Zeit:dd.MM.yyyy} {b.Wallet}: {M(b.Menge)} {b.Symbol}, {E(b.Einstand)}");
        t.AppendLine();
    }

    if (fehlend.Count > 0)
        t.AppendLine($"\n{fehlend.Count} Kurse noch nicht geholt.");
    File.WriteAllText(ordner.Pfad("bericht.md"), t.ToString());
    Console.WriteLine($"{u.Vorgaenge.Count} Vorgänge, {u.Verknuepfungen.Count} Transfers, {u.Klaerfaelle.Count} nicht eingeordnet, {e.Hinweise.Count} Hinweise, {fehlend.Count} Kurse fehlen.");
}
