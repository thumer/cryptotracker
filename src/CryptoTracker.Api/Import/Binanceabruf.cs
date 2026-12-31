using CryptoTracker.Application;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain;
using CryptoTracker.Infrastructure.Import;

namespace CryptoTracker.Api.Import;

/// <param name="Vorschau">Gesetzt, sobald der Abruf fertig ist.</param>
/// <param name="Fehler">Gesetzt, wenn er abgebrochen ist.</param>
public sealed record Abruflauf(string Wallet, string Schritt, int Fertig, int Gesamt, Importvorschau? Vorschau, string? Fehler)
{
    public bool Laeuft => Vorschau is null && Fehler is null;

    /// <summary>Der abgefragte Zeitraum, sobald der Abruf fertig ist.</summary>
    public Zeitraum? Zeitraum { get; init; }
}

/// <summary>Holt die Bewegungen eines Binance-Kontos im Hintergrund. Gespeichert wird danach wie bei einer Datei erst nach der Vorschau.</summary>
public sealed class Binanceabruf(
    IBinancezugaenge zugaenge, IImportablage ablage, Importdienst import, Func<HttpMessageHandler> verbindung, TimeProvider uhr, IHostApplicationLifetime anwendung, ILogger<Binanceabruf> protokoll)
{
    /// <summary>Davor gab es die Börse nicht.</summary>
    private static readonly DateTimeOffset Beginn = new(2017, 7, 1, 0, 0, 0, TimeSpan.Zero);
    /// <summary>So weit reicht ein neuer Abruf in das zurück, was schon da ist; Doppeltes fällt beim Abgleich heraus.</summary>
    private static readonly TimeSpan Ueberlappung = TimeSpan.FromDays(14);

    private readonly HttpClient _http = new(verbindung()) { Timeout = TimeSpan.FromSeconds(30) };
    private readonly Lock _sperre = new();
    private CancellationTokenSource? _abbruch;

    public Abruflauf? Lauf { get; private set; }

    public Binancezugang? Zugang(string wallet) => zugaenge.Zugang(wallet);

    public DateOnly AbTag(string wallet)
    {
        var zeilen = ablage.Zeilen();
        var letzte = zeilen.Handel.Where(h => h.Wallet == wallet).Select(h => h.Zeit).Concat(zeilen.Transaktionen.Where(t => t.Wallet == wallet).Select(t => t.Zeit)).DefaultIfEmpty(Beginn + Ueberlappung).Max();
        return DateOnly.FromDateTime((letzte - Ueberlappung).UtcDateTime);
    }

    /// <summary>Gespeichert wird ein Schlüssel erst, wenn Binance ihn annimmt und er nur lesen darf.</summary>
    public async Task MerkeAsync(string wallet, string? schluessel, string? geheimnis, CancellationToken abbruch)
    {
        var (s, g) = (schluessel?.Trim() ?? "", geheimnis?.Trim() ?? "");
        if (s == "" || g == "" || (s + g).Any(c => c is <= ' ' or > '~'))
            throw new Importablehnung("Bitte beide Teile vollständig eintragen: den API-Schlüssel und den geheimen Schlüssel.");
        await new Binancekonto(_http, s, g, uhr).PruefeRechteAsync(abbruch);
        zugaenge.Merke(wallet, new Binancezugang(s, g, uhr.GetUtcNow()));
    }

    public void Entferne(string wallet) => zugaenge.Merke(wallet, null);

    public void Starte(string wallet, DateOnly ab)
    {
        if (zugaenge.Zugang(wallet) is not { } zugang)
            throw new Importablehnung("Für dieses Wallet ist kein Schlüssel hinterlegt.");
        if (zugang.Geheimnis is not { } geheimnis)
            throw new Importablehnung("Der Schlüssel lässt sich nicht mehr öffnen. Bitte ihn entfernen und neu eintragen.");
        var beginn = new DateTimeOffset(ab.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        if (beginn > uhr.GetUtcNow())
            throw new Importablehnung("Das Datum liegt in der Zukunft.");

        lock (_sperre)
        {
            if (Lauf is { Laeuft: true })
                throw new Importablehnung("Es läuft schon ein Abruf.");
            _abbruch?.Dispose();
            _abbruch = CancellationTokenSource.CreateLinkedTokenSource(anwendung.ApplicationStopping);
            Lauf = new Abruflauf(wallet, "Schlüssel prüfen", 0, 1, null, null);
            _ = HoleAsync(wallet, new Binancekonto(_http, zugang.Schluessel, geheimnis, uhr), beginn < Beginn ? Beginn : beginn, _abbruch.Token);
        }
    }

    /// <summary>Bricht einen laufenden Abruf ab oder räumt das Ergebnis eines fertigen weg.</summary>
    public void BrichAb()
    {
        lock (_sperre)
        {
            if (Lauf is { Laeuft: true })
                _abbruch?.Cancel();
            else
                Lauf = null;
        }
    }

    private async Task HoleAsync(string wallet, Binancekonto konto, DateTimeOffset ab, CancellationToken abbruch)
    {
        await Task.Yield();
        try
        {
            var zeilen = ablage.Zeilen();
            var coins = zeilen.Handel.Where(h => h.Wallet == wallet).SelectMany(h => new[] { h.VonSymbol, h.NachSymbol })
                .Concat(zeilen.Transaktionen.Where(t => t.Wallet == wallet).Select(t => t.Symbol)).Distinct();
            var abruf = await konto.LiesAsync(ab, coins, new Weitergabe(s => Lauf = new Abruflauf(wallet, s.Schritt, s.Fertig, s.Gesamt, null, null)), abbruch);
            Lauf = new Abruflauf(wallet, "Fertig", 1, 1, import.Pruefe(
                wallet, [new Gelesen("Binance", "Binance", "direkter Abruf", 1, abruf.Funde)],
                [new Abzugsdatei($"binance-{uhr.GetUtcNow():yyyy-MM-dd-HHmm}.json", abruf.Original)], abruf.Kontostand), null)
            {
                Zeitraum = new Zeitraum(Steuerregeln.Tag(ab), Steuerregeln.Tag(uhr.GetUtcNow()))
            };
        }
        catch (Exception e) when (e is Binancefehler or Importablehnung)
        {
            Lauf = new Abruflauf(wallet, "", 0, 1, null, e.Message);
        }
        catch (OperationCanceledException)
        {
            Lauf = abbruch.IsCancellationRequested ? null : new Abruflauf(wallet, "", 0, 1, null, "Binance antwortet nicht. Bitte später noch einmal versuchen.");
        }
        catch (Exception e)
        {
            // Nur die Art des Fehlers: Die Meldung könnte Inhalte des Kontos enthalten.
            protokoll.LogError("Der Abruf von Binance ist an {Fehler} gescheitert.", e.GetType().Name);
            Lauf = new Abruflauf(wallet, "", 0, 1, null, "Eine Antwort von Binance war anders als erwartet. Es wurde nichts übernommen.");
        }
    }

    /// <summary>Anders als <see cref="Progress{T}"/> in der richtigen Reihenfolge und ohne Verzug.</summary>
    private sealed class Weitergabe(Action<Abrufstand> melde) : IProgress<Abrufstand>
    {
        public void Report(Abrufstand value) => melde(value);
    }
}
