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

/// <summary>Holt die Bewegungen eines Börsenkontos im Hintergrund. Gespeichert wird danach wie bei einer Datei erst nach der Vorschau.</summary>
public sealed class Boersenabruf(
    IBoersenzugaenge zugaenge, IImportablage ablage, Importdienst import, Standdienst staende, Func<HttpMessageHandler> verbindung, TimeProvider uhr, IHostApplicationLifetime anwendung, ILogger<Boersenabruf> protokoll)
{
    /// <summary>So weit reicht ein neuer Abruf in das zurück, was schon da ist; Doppeltes fällt beim Abgleich heraus.</summary>
    private static readonly TimeSpan Ueberlappung = TimeSpan.FromDays(14);

    private readonly HttpClient _http = new(verbindung()) { Timeout = TimeSpan.FromSeconds(30) };
    private readonly Lock _sperre = new();
    private CancellationTokenSource? _abbruch;

    public Abruflauf? Lauf { get; private set; }

    public Boersenzugang? Zugang(string wallet) => zugaenge.Zugang(wallet);

    public DateOnly AbTag(Boerse boerse, string wallet)
    {
        var zeilen = ablage.Zeilen();
        var letzte = zeilen.Handel.Where(h => h.Wallet == wallet).Select(h => h.Zeit).Concat(zeilen.Transaktionen.Where(t => t.Wallet == wallet).Select(t => t.Zeit)).DefaultIfEmpty(boerse.Beginn() + Ueberlappung).Max();
        return DateOnly.FromDateTime((letzte - Ueberlappung).UtcDateTime);
    }

    /// <summary>Gespeichert wird ein Schlüssel erst, wenn die Börse ihn annimmt und er nur lesen darf.</summary>
    public async Task MerkeAsync(Boerse boerse, string wallet, string? schluessel, string? geheimnis, CancellationToken abbruch)
    {
        var (s, g) = (schluessel?.Trim() ?? "", geheimnis?.Trim() ?? "");
        if (!boerse.ZweiSchluessel())
            s = "";
        if (s == "" && boerse.ZweiSchluessel() || g == "" || (s + g).Any(c => c is <= ' ' or > '~'))
            throw new Importablehnung(boerse.ZweiSchluessel()
                ? "Bitte beide Teile vollständig eintragen: den API-Schlüssel und den geheimen Schlüssel."
                : "Bitte den API-Schlüssel vollständig eintragen.");
        try
        {
            await Boersenkonten.Oeffne(boerse, _http, s, g, uhr).PruefeRechteAsync(abbruch);
        }
        catch (Exception e) when (e is not Boersenfehler && !abbruch.IsCancellationRequested)
        {
            protokoll.LogError("Das Prüfen des Schlüssels von {Boerse} ist an {Fehler} gescheitert.", boerse, e.GetType().Name);
            throw new Importablehnung(e is OperationCanceledException
                ? $"{boerse.Name()} antwortet nicht. Bitte später noch einmal versuchen."
                : $"Eine Antwort von {boerse.Name()} war anders als erwartet. Der Schlüssel wurde nicht gespeichert.");
        }
        zugaenge.Merke(wallet, new Boersenzugang(s, g, uhr.GetUtcNow()));
    }

    public void Entferne(string wallet) => zugaenge.Merke(wallet, null);

    public void Starte(Boerse boerse, string wallet, DateOnly ab)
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
            _ = HoleAsync(boerse, wallet, Boersenkonten.Oeffne(boerse, _http, zugang.Schluessel, geheimnis, uhr), beginn < boerse.Beginn() ? boerse.Beginn() : beginn, _abbruch.Token);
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

    private async Task HoleAsync(Boerse boerse, string wallet, IBoersenkonto konto, DateTimeOffset ab, CancellationToken abbruch)
    {
        await Task.Yield();
        try
        {
            var zeilen = ablage.Zeilen();
            var coins = zeilen.Handel.Where(h => h.Wallet == wallet).SelectMany(h => new[] { h.VonSymbol, h.NachSymbol })
                .Concat(zeilen.Transaktionen.Where(t => t.Wallet == wallet).Select(t => t.Symbol)).Distinct();
            var abruf = await konto.LiesAsync(ab, coins, new Weitergabe(s => Lauf = new Abruflauf(wallet, s.Schritt, s.Fertig, s.Gesamt, null, null)), abbruch);
            MerkeStand(boerse, wallet, abruf.Kontostand);
            var vorschau = import.Pruefe(
                wallet, [new Gelesen(boerse.Name(), boerse.Name(), "direkter Abruf", 1, abruf.Funde)],
                [new Abzugsdatei($"{boerse.ToString().ToLowerInvariant()}-{uhr.GetUtcNow():yyyy-MM-dd-HHmm}.json", abruf.Original)], abruf.Kontostand);
            var (von, bis) = (Steuerregeln.Tag(abruf.Ab ?? ab), Steuerregeln.Tag(uhr.GetUtcNow()).AddDays(abruf.OhneHeute ? -1 : 0));
            Lauf = new Abruflauf(wallet, "Fertig", 1, 1, vorschau with { Hinweise = [.. abruf.Hinweise, .. vorschau.Hinweise] }, null) { Zeitraum = von <= bis ? new Zeitraum(von, bis) : null };
        }
        catch (Exception e) when (e is Boersenfehler or Importablehnung)
        {
            Lauf = new Abruflauf(wallet, "", 0, 1, null, e.Message);
        }
        catch (OperationCanceledException)
        {
            Lauf = abbruch.IsCancellationRequested ? null : new Abruflauf(wallet, "", 0, 1, null, $"{boerse.Name()} antwortet nicht. Bitte später noch einmal versuchen.");
        }
        catch (Exception e)
        {
            // Nur die Art des Fehlers: Die Meldung könnte Inhalte des Kontos enthalten.
            protokoll.LogError("Der Abruf von {Boerse} ist an {Fehler} gescheitert.", boerse, e.GetType().Name);
            Lauf = new Abruflauf(wallet, "", 0, 1, null, $"Eine Antwort von {boerse.Name()} war anders als erwartet. Es wurde nichts übernommen.");
        }
    }

    /// <summary>Der Kontostand gilt, egal was die Person danach mit der Vorschau macht. Scheitert das Merken, bleibt der Abruf trotzdem gültig.</summary>
    private void MerkeStand(Boerse boerse, string wallet, IReadOnlyDictionary<string, decimal> kontostand)
    {
        try
        {
            staende.MerkeKontostand(wallet, kontostand);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            protokoll.LogWarning("Der Kontostand von {Boerse} ließ sich nicht festhalten: {Fehler}.", boerse, e.GetType().Name);
        }
    }

    /// <summary>Anders als <see cref="Progress{T}"/> in der richtigen Reihenfolge und ohne Verzug.</summary>
    private sealed class Weitergabe(Action<Abrufstand> melde) : IProgress<Abrufstand>
    {
        public void Report(Abrufstand value) => melde(value);
    }
}
