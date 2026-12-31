using System.Globalization;
using System.Net;
using System.Text.Json;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Infrastructure.Import;

/// <summary>
/// Liest ein Konto bei Bitpanda. Welche Arten von Vorgängen es gibt, beschreibt Bitpanda nicht. Deshalb zählt, was wirklich
/// zu- und abgegangen ist; was sich so nicht eindeutig deuten lässt, soll eine Person ansehen. Es gibt hier nur Abfragen (GET).
/// </summary>
public sealed class Bitpandakonto(HttpClient http, string schluessel, TimeProvider uhr) : Boersenabfrage(http, uhr, Boerse.Bitpanda), IBoersenkonto
{
    private const string Adresse = "https://api.public.bitpanda.com/v1";
    private const string Gebucht = "BOOKED_BALANCE_CHANGED";
    private static readonly string[] Leserechte = ["trading", "balance", "transaction", "earn"];
    private static readonly string[] Noetig = ["balance", "transaction", "trading"];
    /// <summary>In diesen Coins lassen sich bei Bitpanda die Gebühren eines Handels bezahlen.</summary>
    private static readonly string[] Gebuehrencoins = ["BEST", "VSN"];

    private readonly Dictionary<string, Wert> _werte = [];

    /// <param name="Art">Wie Bitpanda es nennt, wenn es weder Coin noch Geld ist.</param>
    private sealed record Wert(string Symbol, bool IstCoin, bool IstGeld, string Art);

    /// <param name="Menge">Mit Vorzeichen: was weggeht, ist negativ.</param>
    private sealed record Posten(
        Wert Wert, decimal Menge, decimal Gebuehr, Wert? Gebuehrenwert, DateTimeOffset Zeit, string Status, string? Handel, bool Berichtigung, string Konto, decimal? Danach);

    private sealed record Vorgang(string Art, IReadOnlyList<Posten> Posten);

    public async Task PruefeRechteAsync(CancellationToken abbruch)
    {
        var daten = Teil(await Hole($"{Adresse}/api-keys/current", null, abbruch), "data") ?? throw new FormatException("data");
        var rechte = Liste(daten, "scopes").Select(r => r.GetString() ?? "").ToList();
        // Jedes weitere Recht zählt, auch eines, das es heute noch nicht gibt.
        var zuViel = rechte.Except(Leserechte, StringComparer.OrdinalIgnoreCase).ToList();
        if (zuViel.Count > 0)
            throw new Boersenfehler($"Dieser Schlüssel darf mehr als lesen ({string.Join(", ", zuViel)}). Bitte bei Bitpanda einen neuen anlegen und nur {Aufzaehlung(Noetig)} anhaken.");
        var fehlt = Noetig.Except(rechte, StringComparer.OrdinalIgnoreCase).ToList();
        if (fehlt.Count > 0)
            throw new Boersenfehler($"Diesem Schlüssel fehlt ein Recht zum Lesen. Bitte bei Bitpanda einen neuen anlegen und {Aufzaehlung(Noetig)} anhaken.");

        static string Aufzaehlung(string[] namen) => string.Join(", ", namen[..^1].Select(n => $"„{n}“")) + $" und „{namen[^1]}“";
    }

    public async Task<Kontoabruf> LiesAsync(DateTimeOffset ab, IEnumerable<string> coins, IProgress<Abrufstand> stand, CancellationToken abbruch)
    {
        await PruefeRechteAsync(abbruch);
        stand.Report(new Abrufstand("Kontostand", 0, 1));
        var bestand = Liste(await Hole($"{Adresse}/portfolio", "portfolio", abbruch), "data");

        var roh = new List<JsonElement>();
        var von = Uri.EscapeDataString(ab.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        for (string? weiter = null; ;)
        {
            stand.Report(new Abrufstand(roh.Count == 0 ? "Vorgänge" : $"Vorgänge ({roh.Count})", 0, 1));
            var antwort = await Hole($"{Adresse}/operations?page_size=100&from={von}{(weiter is null ? "" : $"&cursor={Uri.EscapeDataString(weiter)}")}", "operations", abbruch);
            roh.AddRange(Liste(antwort, "data"));
            if (Teil(antwort, "has_next_page") is not { ValueKind: JsonValueKind.True })
                break;
            weiter = Text(antwort, "next_cursor") is { Length: > 0 } c && c != weiter ? c : throw new FormatException("next_cursor");
        }

        stand.Report(new Abrufstand("Namen der Coins", 0, 1));
        await HoleWerteAsync(bestand.Concat(roh.SelectMany(v => Liste(v, "transactions")).SelectMany(t => new[] { t, Teil(t, "fee_amount") ?? t })), abbruch);

        var kontostand = bestand.Select(b => (Wert: Bestimme(b), Menge: Zahl(Teil(b, "balance") ?? throw new FormatException("balance"), "value")))
            .Where(b => b.Wert.IstCoin && b.Menge != 0m).GroupBy(b => b.Wert.Symbol).ToDictionary(g => g.Key, g => g.Sum(b => b.Menge));
        // Bitpanda nennt den neuesten Vorgang zuerst.
        var vorgaenge = Enumerable.Reverse(roh).Select(v => new Vorgang(Text(v, "operation_type").Replace('_', ' ').ToLowerInvariant(), Liste(v, "transactions").Select(LiesPosten).ToList())).ToList();
        return new Kontoabruf(Deute(vorgaenge).Where(f => f.Zeit >= ab).OrderBy(f => f.Zeit).ToList(), kontostand, Original());
    }

    private static List<Fund> Deute(IReadOnlyList<Vorgang> vorgaenge)
    {
        var funde = new List<Fund>();
        // Eine Gebühr in BEST oder VSN ist ein eigener Vorgang. Zusammen gehören die beiden über die Nummer des Handels.
        var gebuehren = new Dictionary<string, List<(Posten Posten, decimal Menge)>>();
        var uebrige = new List<Vorgang>();
        foreach (var v in vorgaenge)
        {
            if (v.Posten.Count > 0 && v.Posten.All(p => p is { Status: Gebucht, Handel: not null, Menge: <= 0m } && Gebuehrencoins.Contains(p.Wert.Symbol)))
                foreach (var p in v.Posten)
                    (gebuehren.TryGetValue(p.Handel!, out var liste) ? liste : gebuehren[p.Handel!] = []).Add((p, Math.Max(-p.Menge, p.Gebuehr)));
            else
                uebrige.Add(v);
        }

        var danach = vorgaenge.SelectMany(v => v.Posten).Where(p => p.Danach is not null).GroupBy(p => p.Konto).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var v in uebrige.Where(v => v.Posten.Count > 0))
        {
            var gebucht = v.Posten.Where(p => p.Status == Gebucht).ToList();
            if (gebucht.Count == 0)
            {
                var erster = v.Posten.FirstOrDefault(p => p.Wert.IstCoin) ?? v.Posten[0];
                funde.Add(erster.Status == "OTHER"
                    ? Einzeln(erster, erster.Menge, 0m, v.Art) with { Vorbehalt = "Bitpanda kann nicht bestätigen, ob sich der Bestand dadurch geändert hat." }
                    : Einzeln(erster, erster.Menge, 0m, v.Art) with { Ausgelassen = erster.Status == "BOOKED_BALANCE_UNCHANGED" ? "Noch nicht gebucht." : "Nicht ausgeführt." });
                continue;
            }
            var dazu = gebucht.Select(p => p.Handel).OfType<string>().Distinct().SelectMany(h => gebuehren.Remove(h, out var g) ? g : []).Select(g => (g.Posten.Wert.Symbol, g.Menge)).ToList();
            var neu = Deute(v.Art, gebucht, dazu, danach);
            funde.AddRange(gebucht.Any(p => p.Berichtigung) ? neu.Select(f => f with { Vorbehalt = f.Vorbehalt ?? "Bitpanda hat damit eine frühere Buchung berichtigt. Bitte beide vergleichen." }) : neu);
        }
        funde.AddRange(gebuehren.Values.SelectMany(g => g).Where(g => g.Menge > 0m).Select(g => Fund.Aus(g.Posten.Zeit, g.Posten.Wert.Symbol, g.Menge, 0m, null, "Gebühr", Einstufung.Gebuehr)));
        return funde;
    }

    private static List<Fund> Deute(string art, IReadOnlyList<Posten> posten, List<(string Coin, decimal Menge)> gebuehren, Dictionary<string, List<Posten>> danach)
    {
        // Was nur zwischen eigenen Konten bei Bitpanda wandert, etwa beim Staking, hebt sich hier auf.
        var netto = posten.GroupBy(p => p.Wert.Symbol).Select(g => (g.First(p => p.Wert.Symbol == g.Key).Wert, Menge: g.Sum(p => p.Menge))).Where(n => n.Menge != 0m).ToList();
        var zeit = (posten.FirstOrDefault(p => p.Wert.IstCoin) ?? posten[0]).Zeit;

        if (netto.Count > 2)
            foreach (var g in netto.Where(n => n.Menge < 0m && Gebuehrencoins.Contains(n.Wert.Symbol)).ToList())
            {
                netto.Remove(g);
                gebuehren.Add((g.Wert.Symbol, -g.Menge));
            }

        if (netto.Count == 0)
        {
            var reine = posten.Where(p => p.Gebuehr > 0m && p.Wert.IstCoin).ToList();
            return reine.Count > 0
                ? reine.Select(p => Fund.Aus(p.Zeit, (p.Gebuehrenwert ?? p.Wert).Symbol, p.Gebuehr, 0m, null, "Gebühr", Einstufung.Gebuehr)).ToList()
                : [Fund.Ein(zeit, posten[0].Wert.Symbol, Math.Abs(posten[0].Menge), null, art) with { Ausgelassen = "Nur innerhalb von Bitpanda verschoben." }];
        }
        if (netto.All(n => !n.Wert.IstCoin))
            return [Einzeln(posten[0], netto[0].Menge, 0m, art) with { Ausgelassen = netto.FirstOrDefault(n => !n.Wert.IstGeld).Wert is { } fremd ? $"Kein Coin ({fremd.Art})." : "Geld auf dem Börsenkonto; es zählt erst beim Kauf." }];

        var (weg, da) = (netto.Where(n => n.Menge < 0m).ToList(), netto.Where(n => n.Menge > 0m).ToList());
        if (netto.Count == 2 && weg.Count == 1 && netto.All(n => n.Wert.IstCoin || n.Wert.IstGeld))
            return [Fund.Tausch(zeit, weg[0].Wert.Symbol, -weg[0].Menge, da[0].Wert.Symbol, da[0].Menge, gebuehren)];

        var (coinsWeg, coinsDa) = (weg.Where(n => n.Wert.IstCoin).ToList(), da.Where(n => n.Wert.IstCoin).ToList());
        if (coinsWeg.Count == 1 && coinsDa.Count == 1)
            return [Fund.Tausch(zeit, coinsWeg[0].Wert.Symbol, -coinsWeg[0].Menge, coinsDa[0].Wert.Symbol, coinsDa[0].Menge, gebuehren,
                vorbehalt: "Bei diesem Tausch ist auch Geld geflossen. Bitte mit Bitpanda vergleichen.")];

        if (netto.Count == 1)
        {
            var p = posten.First(x => x.Wert.Symbol == netto[0].Wert.Symbol);
            var gebuehr = posten.Count == 1 && p.Menge < 0m ? p.Gebuehr : 0m;
            if (gebuehr == 0m || p.Gebuehrenwert is null || p.Gebuehrenwert.Symbol == p.Wert.Symbol)
                return [Einzeln(p, netto[0].Menge, gebuehr, art, gebuehr > 0m && GebuehrEnthalten(p, danach))];
            return [Einzeln(p, netto[0].Menge, 0m, art), Fund.Aus(p.Zeit, p.Gebuehrenwert.Symbol, gebuehr, 0m, null, "Gebühr", Einstufung.Gebuehr)];
        }

        // Mehrere Käufe in einem Vorgang, etwa bei einem Index: Jeder hat seine eigene Nummer.
        var einzeln = posten.GroupBy(p => p.Handel).ToList();
        if (einzeln.Count > 1 && einzeln.All(g => g.Key is not null && g.GroupBy(p => p.Wert.Symbol).Count() == 2))
            return einzeln.SelectMany(g => Deute(art, g.ToList(), [], danach)).ToList();

        return netto.Where(n => n.Wert.IstCoin).Select(n => Einzeln(posten.First(p => p.Wert.Symbol == n.Wert.Symbol), n.Menge, 0m, art) with
        {
            Vorbehalt = $"Bitpanda nennt hier mehrere Werte auf einmal ({string.Join(", ", netto.Select(x => x.Wert.Symbol))}). Bitte ansehen, was es war."
        }).ToList();
    }

    private static Fund Einzeln(Posten p, decimal menge, decimal gebuehr, string art, bool gebuehrEnthalten = false)
    {
        var text = art is "deposit" or "withdrawal" or "transfer" ? null : art;
        if (menge < 0m)
            return Fund.Aus(p.Zeit, p.Wert.Symbol, -menge - (gebuehrEnthalten ? gebuehr : 0m), gebuehr, null, text);
        // „Staking“ allein kann auch heißen, dass eigene Coins zurückkommen. Nur eine Belohnung ist kostenlos dazugekommen.
        var einstufung = art.Contains("stak", StringComparison.Ordinal) && !art.Contains("reward", StringComparison.Ordinal) ? null : Buchungsart.Zugang(art);
        return Fund.Ein(p.Zeit, p.Wert.Symbol, menge, null, text, einstufung);
    }

    /// <summary>Ob die Gebühr in der Menge steckt oder dazukommt, zeigt der Kontostand davor und danach. Sonst gilt, was auch in der Datei gilt: Sie kommt dazu.</summary>
    private static bool GebuehrEnthalten(Posten p, Dictionary<string, List<Posten>> danach)
    {
        if (p.Danach is not { } nachher || !danach.TryGetValue(p.Konto, out var liste) || liste.IndexOf(p) is var i && i < 1)
            return false;
        return liste[i - 1].Danach - nachher == -p.Menge;
    }

    private Posten LiesPosten(JsonElement t)
    {
        var betrag = Teil(t, "asset_amount") is { } m ? Zahl(m, "value") : 0m;
        var gebuehr = Teil(t, "fee_amount") is { } g && Text(g, "value") != "" ? Zahl(g, "value") : 0m;
        var danach = Teil(t, "asset_balance_after") is { } d && Text(d, "value") != "" ? Zahl(d, "value") : -1m;
        return new Posten(
            Bestimme(t), Text(t, "flow") switch { "INCOMING" => Math.Abs(betrag), "OUTGOING" => -Math.Abs(betrag), var f => throw new FormatException(f) },
            Math.Abs(gebuehr), gebuehr != 0m ? Bestimme(Teil(t, "fee_amount")!.Value, t) : null, Zeit(t, "credited_at"), Text(t, "status"),
            Teil(t, "trade") is { } h && Text(h, "trade_id") is { Length: > 0 } id ? id : null, Text(t, "compensates") != "", Text(t, "wallet_id"), danach < 0m ? null : danach);
    }

    /// <summary>Bitpanda nennt überall nur Nummern; die Kürzel dazu gibt es in zwei eigenen Listen, auch für Coins, die es dort nicht mehr gibt.</summary>
    private async Task HoleWerteAsync(IEnumerable<JsonElement> stellen, CancellationToken abbruch)
    {
        foreach (var w in Liste(await Hole($"{Adresse}/currencies", "currencies", abbruch), "data"))
            _werte[Text(w, "id")] = new Wert(Text(w, "symbol").ToUpperInvariant(), false, true, "Geld");
        foreach (var teil in stellen.Select(s => Text(s, "asset_id")).Where(i => i != "").Distinct().Chunk(50))
            foreach (var w in Liste(await Hole($"{Adresse}/assets?page_size=100&id={string.Join(',', teil)}", "assets", abbruch), "data"))
            {
                var art = $"{Text(w, "type")} {Text(w, "group")}".Trim().ToLowerInvariant();
                var coin = (art.Contains("crypto") || art.Contains("coin") || art.Contains("token")) && !art.Contains("index") && !art.Contains("security");
                _werte[Text(w, "id")] = new Wert(Text(w, "symbol").ToUpperInvariant(), coin, false, Text(w, "name") is { Length: > 0 } n ? n : art);
            }
    }

    private Wert Bestimme(JsonElement stelle, JsonElement? ersatz = null)
    {
        foreach (var name in new[] { "asset_id", "currency_id" })
            if (Text(stelle, name) is { Length: > 0 } nummer)
                return _werte.TryGetValue(nummer, out var wert) && wert.Symbol != "" ? wert
                    : throw new Boersenfehler("Bitpanda nennt zu einem Coin in deinem Konto kein Kürzel. Bitte später noch einmal versuchen oder den Export als Datei einlesen.");
        return ersatz is { } e ? Bestimme(e) : throw new FormatException("asset_id");
    }

    protected override void Unterschreibe(HttpRequestMessage anfrage) => anfrage.Headers.Add("x-api-key", schluessel);

    protected override Boersenfehler Fehler(HttpStatusCode status, JsonElement? inhalt)
        => status is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound
            ? new("Bitpanda nimmt diesen Schlüssel nicht an. Ist er vollständig, noch nicht abgelaufen und nicht auf eine andere IP-Adresse beschränkt? Er gilt höchstens ein Jahr.")
            : Unbekannt(status, inhalt is { } i && Teil(i, "error") is { } e ? Text(e, "code") : "");
}
