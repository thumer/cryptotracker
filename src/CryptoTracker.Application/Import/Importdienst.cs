using System.Collections.Concurrent;
using System.Security.Cryptography;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application.Import;

/// <param name="Nr">Zum Auswählen; zählt nur innerhalb dieser Vorschau.</param>
/// <param name="Zeit">Der wirkliche Zeitpunkt, auch bei einem Wallet, das seine Zeiten als Ortszeit speichert.</param>
public sealed record Vorschauzeile(int Nr, DateTimeOffset Zeit, string Datei, Zeilenzustand Zustand, string? Grund, Fund Fund);

/// <summary>Bestand eines Coins in diesem Wallet, wenn alle neuen Zeilen gespeichert sind.</summary>
/// <param name="LautBoerse">Nur beim direkten Abruf bekannt.</param>
public sealed record Walletbestand(string Symbol, decimal Vorher, decimal Nachher, decimal? LautBoerse);

/// <param name="Hinweise">Was an der Auswahl der Dateien oder des Wallets auffällt.</param>
/// <param name="NeueAdressen">So viele vorhandene Überweisungen bekommen aus den Dateien eine Adresse, die ihnen noch fehlt.</param>
/// <param name="Sperre">Welches festgeschriebene Jahr die neuen Zeilen ändern würden.</param>
public sealed record Importvorschau(
    string Id, string Wallet, IReadOnlyList<Vorschauzeile> Zeilen, IReadOnlyList<Walletbestand> Bestand, IReadOnlyList<string> Hinweise, string? Sperre, int NeueAdressen = 0);

/// <summary>Eine Bewegung, für die es keine Liste gibt, weil etwa die Börse nicht mehr besteht.</summary>
/// <param name="Uhrzeit">Österreichische Ortszeit.</param>
/// <param name="Menge">Bei einem Ausgang das, was beim Empfänger ankommt; die Gebühr kommt dazu.</param>
/// <param name="Einstufung">Was es war; ohne Angabe ist <paramref name="Gegenwallet"/> genannt.</param>
public sealed record Eigeneintrag(
    string Wallet, bool Eingang, DateOnly Tag, TimeOnly Uhrzeit, string? Coin, decimal Menge, decimal Gebuehr, Einstufung? Einstufung, string? Gegenwallet,
    string? Kommentar, string? Transaktionsnummer, string? Adresse);

/// <param name="Einzuordnen">So viele neue Ein- und Ausgänge muss eine Person noch einordnen.</param>
/// <param name="KurseFehlen">Tageskurse, die nicht zu holen waren.</param>
public sealed record Importergebnis(string Id, int Gespeichert, int Einzuordnen, int KurseFehlen, int Adressen = 0);

/// <summary>Der Vorgang passt nicht; der Text sagt, was zu tun ist.</summary>
public sealed class Importablehnung(string text) : Exception(text);

/// <summary>Von der Datei bis zur gespeicherten Zeile. Gespeichert wird nur, was eine Person in der Vorschau bestätigt hat.</summary>
public sealed class Importdienst(IGrundlagenquelle quelle, IImportablage ablage, ITageskurse tageskurse, TimeProvider uhr)
{
    internal const string SelbstEingetragen = "Selbst eingetragen";

    private static readonly TimeZoneInfo Wien = TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    private sealed record Offen(Importvorschau Vorschau, string Quelle, IReadOnlyList<Abzugsdatei> Originale, IReadOnlyList<Importdatei> Dateien, int Stand, IReadOnlyDictionary<int, string> Adressen);

    private readonly ConcurrentQueue<Offen> _offen = new();

    /// <param name="kontostand">Was die Börse selbst als Bestand nennt.</param>
    public Importvorschau Pruefe(string wallet, IReadOnlyList<Gelesen> gelesen, IReadOnlyList<Abzugsdatei> originale, IReadOnlyDictionary<string, decimal>? kontostand = null)
    {
        var grundlage = quelle.Lade();
        var e = grundlage.Entscheidungen;
        if (e.Wallets.All(w => w.Name != wallet))
            throw new Importablehnung("Dieses Wallet gibt es nicht. Bitte die Seite neu laden.");

        var alle = ablage.Zeilen();
        var zeilen = new List<Vorschauzeile>();
        // Die genaueste Liste zuerst: Steht dieselbe Bewegung auch im Kontoauszug, gilt sie dort als schon vorhanden.
        var bekannt = ImWallet(alle, e, wallet);
        var adressen = new Dictionary<int, string>();
        foreach (var datei in gelesen.OrderBy(g => g.Rang).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase))
        {
            var abgeglichen = Abgleich.Vergleiche(datei.Funde.Select(f => Passend(f, e, wallet)).OrderBy(f => f.Zeit).ToList(), bekannt);
            var erste = zeilen.Count;
            // Zeilen aus einer anderen Datei derselben Vorschau haben noch keine Nummer.
            foreach (var a in abgeglichen)
                if (a is { Vorhanden: { Id: > 0, Adresse: null } da, Fund.Bewegung.Adresse: { } adresse })
                    adressen.TryAdd(da.Id, adresse);
            zeilen.AddRange(abgeglichen.Select((a, i) => new Vorschauzeile(erste + i, Weltzeit(a.Fund.Zeit, e, wallet), datei.Name, a.Zustand, a.Grund, a.Fund)));
            bekannt = Mit(bekannt, abgeglichen.Where(a => a.Zustand is Zeilenzustand.Neu or Zeilenzustand.Pruefen).Select(a => a.Fund));
        }

        var buch = ablage.Importbuch();
        var nachher = ablage.Probe(buch.Mit(Lauf("", wallet, "", [], zeilen.Where(z => z.Zustand == Zeilenzustand.Neu).Select(z => z.Fund))));
        var vorschau = new Importvorschau(
            Guid.NewGuid().ToString("n"), wallet, zeilen, Wirkung(grundlage, nachher, wallet, zeilen, kontostand),
            Hinweise(grundlage, alle, wallet, gelesen, zeilen).ToList(), Jahressperre.Beruehrt(grundlage, nachher), adressen.Count);

        _offen.Enqueue(new Offen(
            vorschau, string.Join(", ", gelesen.Select(g => g.Anbieter is null ? g.Art : $"{g.Anbieter}: {g.Art}").Distinct()), originale,
            originale.Select(o => new Importdatei(o.Name, Pruefsumme(o.Inhalt))).ToList(), buch.NaechsteId, adressen));
        while (_offen.Count > 5)
            _offen.TryDequeue(out _);
        return vorschau;
    }

    /// <param name="vollstaendig">Aus diesem Zeitraum enthalten die Dateien laut Angabe der Person alles.</param>
    public async Task<Importergebnis> SpeichereAsync(string id, IReadOnlyCollection<int> nummern, CancellationToken abbruch, Zeitraum? vollstaendig = null)
    {
        var offen = _offen.FirstOrDefault(o => o.Vorschau.Id == id)
            ?? throw new Importablehnung("Diese Vorschau gibt es nicht mehr. Bitte die Dateien noch einmal einlesen.");
        var gewaehlt = offen.Vorschau.Zeilen.Where(z => nummern.Contains(z.Nr) && (z.Zustand is Zeilenzustand.Neu or Zeilenzustand.Pruefen)).ToList();
        if (gewaehlt.Count == 0 && offen.Adressen.Count == 0)
            throw new Importablehnung("Es ist keine Zeile ausgewählt.");
        var zeitraum = vollstaendig is { } v ? Angabe(offen.Vorschau.Wallet, v, gewaehlt.Count == 0 ? null : id) : null;
        if (gewaehlt.Count == 0)
        {
            ablage.Aendere(b => zeitraum is null ? b.MitAdressen(offen.Adressen) : b.MitAdressen(offen.Adressen).Mit(zeitraum));
            return new Importergebnis("", 0, 0, 0, offen.Adressen.Count);
        }

        var vorher = quelle.Lade();
        var lauf = Lauf(id, offen.Vorschau.Wallet, offen.Quelle, offen.Dateien, gewaehlt.Select(z => z.Fund));
        if (Jahressperre.Beruehrt(vorher, ablage.Probe(ablage.Importbuch().Mit(lauf))) is { } sperre)
            throw new Importablehnung(sperre);

        ablage.Aendere(buch => buch.NaechsteId == offen.Stand
            ? zeitraum is null ? buch.MitAdressen(offen.Adressen).Mit(lauf) : buch.MitAdressen(offen.Adressen).Mit(lauf).Mit(zeitraum)
            : throw new Importablehnung("Inzwischen wurde etwas anderes eingelesen. Bitte die Vorschau neu erstellen."), offen.Originale);

        var fehlen = await HoleKurseAsync(vorher.FehlendeKurse, abbruch);
        var neueIds = ablage.Importbuch().Importe.First(i => i.Id == id).Transaktionen.Select(t => t.Id).ToHashSet();
        return new Importergebnis(id, gewaehlt.Count, quelle.Lade().Uebernahme.Klaerfaelle.Count(k => neueIds.Contains(k.Zeile.Id)), fehlen, offen.Adressen.Count);
    }

    /// <summary>Nimmt einen Import zurück, als hätte es ihn nie gegeben.</summary>
    public void Verwirf(string importId)
    {
        var buch = ablage.Importbuch();
        if (buch.Importe.All(i => i.Id != importId))
            throw new Importablehnung("Diesen Import gibt es nicht mehr.");
        Aendere(b => b.Ohne(importId));
    }

    public Abdeckung Abdeckung() => Zeitraeume.Uebersicht(quelle.Lade().Entscheidungen, ablage.Zeilen(), ablage.Importbuch(), Heute);

    /// <summary>Merkt sich, dass aus diesem Zeitraum alles da ist; an den Zeilen ändert das nichts.</summary>
    public void MerkeZeitraum(string wallet, Zeitraum zeitraum)
    {
        PruefeWallet(wallet);
        var angabe = Angabe(wallet, zeitraum, null);
        ablage.Aendere(b => b.Mit(angabe));
    }

    public void EntferneZeitraum(string id) => ablage.Aendere(b => b.OhneZeitraum(id));

    public void SetzeListe(string wallet, bool vorhanden)
    {
        PruefeWallet(wallet);
        ablage.Aendere(b => b.MitListe(wallet, vorhanden));
    }

    private DateOnly Heute => Steuerregeln.Tag(uhr.GetUtcNow());

    private void PruefeWallet(string wallet)
    {
        if (quelle.Lade().Entscheidungen.Wallets.All(w => w.Name != wallet))
            throw new Importablehnung("Dieses Wallet gibt es nicht. Bitte die Seite neu laden.");
    }

    private Zeitraumangabe Angabe(string wallet, Zeitraum z, string? importId)
        => z.Von > z.Bis ? throw new Importablehnung("Beim Zeitraum liegt das Ende vor dem Anfang.")
            : z.Bis > Heute ? throw new Importablehnung("Der Zeitraum kann höchstens bis heute reichen.")
            : z.Von.Year < 2009 ? throw new Importablehnung("Vor 2009 gab es noch keine Coins. Bitte den Anfang des Zeitraums prüfen.")
            : new Zeitraumangabe(Guid.NewGuid().ToString("n"), wallet, z.Von, z.Bis, importId);

    /// <returns>Der interne Name.</returns>
    public string LegeWalletAn(string? anzeige, string? person)
    {
        var name = anzeige?.Trim() ?? "";
        var e = quelle.Lade().Entscheidungen;
        if (name.Length is 0 or > 60)
            throw new Importablehnung("Bitte einen Namen mit höchstens 60 Zeichen angeben.");
        if (e.Wallets.All(w => w.Person != person))
            throw new Importablehnung("Bitte wählen, wem das Wallet gehört.");
        var namen = new Walletnamen(e);
        if (e.Wallets.Any(w => w.Person == person && string.Equals(namen.Name(w.Name), name, StringComparison.OrdinalIgnoreCase)))
            throw new Importablehnung($"{person} hat schon ein Wallet mit diesem Namen.");
        var neu = new NeuesWallet($"eigen_{Guid.NewGuid().ToString("n")[..8]}", person!, name);
        ablage.Aendere(b => b.Mit(neu));
        return neu.Name;
    }

    /// <summary>Legt fest, was ein Ein- oder Ausgang war; ohne Angabe ist er wieder offen.</summary>
    public async Task OrdneEinAsync(string vorgangId, Einstufung? einstufung, string? gegenwallet, CancellationToken abbruch)
    {
        var zeile = ablage.Zeilen().Transaktionen.FirstOrDefault(t => Uebernehmer.TransaktionId(t.Id) == vorgangId);
        var vorher = quelle.Lade();
        var buch = ablage.Importbuch();
        // Was in den übernommenen Daten schon festgelegt ist, hat dort seinen Beleg und wird hier nicht überschrieben.
        // Keinen hat ein von Hand genanntes Gegenwallet und was als verloren galt; dort lässt sich ein eigenes Wallet nennen.
        var ohneMich = zeile is null ? null : ablage.Probe(buch.MitEinordnung(zeile.Id, null, null));
        var offen = zeile is not null && ohneMich!.Uebernahme.Klaerfaelle.Any(k => k.Zeile.Id == zeile.Id);
        var ohneBeleg = zeile is not null && (ohneMich!.Entscheidungen.Gegenwallet.ContainsKey(zeile.Id)
            || ohneMich.Uebernahme.Vorgaenge.Any(v => v.Id == vorgangId && v is Abgang { Art: AbgangArt.Verloren or AbgangArt.Unbekannt }));
        if (zeile is null || !(offen || (ohneBeleg && einstufung is null)))
            throw new Importablehnung("Dieser Vorgang ist schon eingeordnet.");
        if (gegenwallet is not null && (gegenwallet == zeile.Wallet || vorher.Entscheidungen.Wallets.All(w => w.Name != gegenwallet)))
            throw new Importablehnung("Bitte ein anderes eigenes Wallet wählen.");
        if (einstufung is { } art && !Moeglich(zeile.Eingang).Contains(art))
            throw new Importablehnung("Das passt nicht zu dieser Bewegung.");
        Aendere(b => b.MitEinordnung(zeile.Id, einstufung, gegenwallet));
        await HoleKurseAsync(vorher.FehlendeKurse, abbruch);
    }

    /// <summary>
    /// Berichtigt, wie viel bei einem Handel wirklich weggegangen ist, etwa weil die Liste mehr nennt, als je da war.
    /// Ohne Menge gilt wieder die Liste.
    /// </summary>
    public async Task BerichtigeAsync(string vorgangId, decimal? menge, string? grund, CancellationToken abbruch)
    {
        var handel = ablage.Zeilen().Handel.FirstOrDefault(h => Uebernehmer.HandelId(h.Id) == vorgangId)
            ?? throw new Importablehnung("Berichtigen lässt sich nur die Menge eines Kaufs, Verkaufs oder Tauschs.");
        var text = grund?.Trim() ?? "";
        if (menge is not null && (menge <= 0m || text.Length is 0 or > 300))
            throw new Importablehnung("Bitte eine Menge über null und einen Grund mit höchstens 300 Zeichen angeben.");
        // Bei einem Kauf ist das der bezahlte Euro-Betrag; der steht auf dem Beleg.
        if (menge is not null && Buchungsart.IstGeld(handel.VonSymbol))
            throw new Importablehnung("Der bezahlte Betrag eines Kaufs lässt sich hier nicht ändern.");
        var vorher = quelle.Lade();
        Aendere(b => b.MitBerichtigung(handel.Id, menge is { } m ? new Mengenberichtigung(m, text) : null));
        await HoleKurseAsync(vorher.FehlendeKurse, abbruch);
    }

    /// <summary>Hakt eine der notierten Fragen ab oder öffnet sie wieder.</summary>
    public void SetzeFrage(string? titel, bool erledigt)
    {
        var e = quelle.Lade().Entscheidungen;
        if (titel is null || e.OffenePunkte.Concat(e.ErledigtePunkte).All(p => p.Titel != titel))
            throw new Importablehnung("Diese Frage gibt es nicht mehr. Bitte die Seite neu laden.");
        ablage.Aendere(b => b.MitFrage(titel, erledigt));
    }

    /// <summary>Trägt eine einzelne Bewegung ein. Sie steht danach bei den Importen und lässt sich dort zurücknehmen.</summary>
    public async Task<Importergebnis> TrageEinAsync(Eigeneintrag eintrag, CancellationToken abbruch)
    {
        PruefeWallet(eintrag.Wallet);
        var coin = eintrag.Coin?.Trim().ToUpperInvariant() ?? "";
        if (coin.Length is < 2 or > 12 || !coin.All(char.IsAsciiLetterOrDigit) || Buchungsart.IstGeld(coin))
            throw new Importablehnung("Bitte das Kürzel eines Coins angeben, zum Beispiel BTC.");
        if (eintrag.Menge <= 0m || eintrag.Gebuehr < 0m || (eintrag.Eingang && eintrag.Gebuehr > 0m))
            throw new Importablehnung("Bitte eine Menge über null angeben. Eine Gebühr gibt es nur bei einem Ausgang.");
        var ortszeit = eintrag.Tag.ToDateTime(eintrag.Uhrzeit);
        if (eintrag.Tag.Year < 2009 || Wien.IsInvalidTime(ortszeit) || new DateTimeOffset(ortszeit, Wien.GetUtcOffset(ortszeit)) is var zeit && zeit > uhr.GetUtcNow())
            throw new Importablehnung("Bitte Tag und Uhrzeit prüfen. Beides darf nicht in der Zukunft liegen.");
        if (eintrag.Einstufung is null == eintrag.Gegenwallet is null || (eintrag.Einstufung is { } art && !Moeglich(eintrag.Eingang).Contains(art)))
            throw new Importablehnung("Bitte wählen, was es war.");
        if (eintrag.Gegenwallet is { } gegen)
        {
            PruefeWallet(gegen);
            if (gegen == eintrag.Wallet)
                throw new Importablehnung("Bitte ein anderes eigenes Wallet wählen.");
        }
        if (new[] { eintrag.Kommentar, eintrag.Transaktionsnummer, eintrag.Adresse }.Any(t => t?.Length > 300))
            throw new Importablehnung("Kommentar, Nummer und Adresse dürfen höchstens 300 Zeichen haben.");

        var vorher = quelle.Lade();
        zeit = zeit.ToUniversalTime();
        var fund = Passend((eintrag.Eingang
            ? Fund.Ein(zeit, coin, eintrag.Menge, eintrag.Transaktionsnummer?.Trim(), eintrag.Kommentar?.Trim())
            : Fund.Aus(zeit, coin, eintrag.Menge, eintrag.Gebuehr, eintrag.Transaktionsnummer?.Trim(), eintrag.Kommentar?.Trim())).An(eintrag.Adresse?.Trim()), vorher.Entscheidungen, eintrag.Wallet);
        if (Abgleich.Vergleiche([fund], ImWallet(ablage.Zeilen(), vorher.Entscheidungen, eintrag.Wallet))[0].Zustand == Zeilenzustand.Vorhanden)
            throw new Importablehnung("Diese Bewegung gibt es in diesem Wallet schon.");

        var id = Guid.NewGuid().ToString("n");
        Aendere(b => b.Mit(Lauf(id, eintrag.Wallet, SelbstEingetragen, [], [fund])).MitEinordnung(b.NaechsteId, eintrag.Einstufung, eintrag.Gegenwallet));
        return new Importergebnis(id, 1, 0, await HoleKurseAsync(vorher.FehlendeKurse, abbruch));
    }

    public static IReadOnlyList<Einstufung> Moeglich(bool eingang) => eingang
        ? [Einstufung.OhneKosten, Einstufung.LaufendeEinkunft, Einstufung.Unbelegt]
        : [Einstufung.Zahlung, Einstufung.Geschenk, Einstufung.Verloren, Einstufung.Gebuehr, Einstufung.Unbekannt];

    /// <summary>Holt Tageskurse, die durch eine Änderung nötig wurden.</summary>
    /// <param name="ohne">Diese fehlten schon vorher und werden nicht nebenbei nachgetragen.</param>
    /// <returns>Wie viele danach noch fehlen.</returns>
    public async Task<int> HoleKurseAsync(IReadOnlyCollection<(string Symbol, DateOnly Tag)> ohne, CancellationToken abbruch)
    {
        var grundlage = quelle.Lade();
        // Ein neuer Kurs darf kein festgeschriebenes Jahr verändern.
        var gesperrt = grundlage.Buch.Abschluesse().Select(a => a.Jahr).DefaultIfEmpty(0).Max();
        var fehlend = grundlage.FehlendeKurse.Except(ohne).Where(f => f.Tag.Year > gesperrt).ToList();
        var kurse = new Dictionary<string, decimal?>();
        try
        {
            foreach (var gruppe in fehlend.Chunk(8))
                foreach (var (f, kurs) in await Task.WhenAll(gruppe.Select(async f => (f, await tageskurse.TageskursAsync(f.Symbol, f.Tag, abbruch)))))
                    kurse[Grundlage.Kursschluessel(f.Symbol, f.Tag)] = kurs;
        }
        catch (Exception fehler) when (fehler is HttpRequestException || (fehler is OperationCanceledException && !abbruch.IsCancellationRequested))
        {
            // Ohne Verbindung bleiben sie offen; unter „Zu klären“ lassen sie sich später holen.
        }
        if (kurse.Count > 0)
            ablage.MerkeKurse(kurse);
        return fehlend.Count - kurse.Values.Count(k => k is not null);
    }

    private void Aendere(Func<Importbuch, Importbuch> aenderung)
    {
        if (Jahressperre.Beruehrt(quelle.Lade(), ablage.Probe(aenderung(ablage.Importbuch()))) is { } sperre)
            throw new Importablehnung(sperre);
        ablage.Aendere(aenderung);
    }

    private Importlauf Lauf(string id, string wallet, string herkunft, IReadOnlyList<Importdatei> dateien, IEnumerable<Fund> funde)
    {
        var liste = funde.ToList();
        return new Importlauf(id, uhr.GetUtcNow(), wallet, herkunft, dateien,
            liste.Where(f => f.Handel is not null).Select(f => f.Handel! with { Wallet = wallet }).ToList(),
            liste.Where(f => f.Bewegung is not null).Select(f => f.Bewegung! with { Wallet = wallet }).ToList());
    }

    /// <summary>
    /// Bringt eine Zeile in die Form dieses Wallets: Manche speichern ihre Zeiten seit jeher als Ortszeit.
    /// Coins, die laut Entscheidung nur ein Fehltausch waren, bleiben draußen.
    /// </summary>
    private static Fund Passend(Fund fund, Entscheidungen e, string wallet)
    {
        if (e.Ortszeit.Contains(wallet))
        {
            var zeit = new DateTimeOffset(TimeZoneInfo.ConvertTime(fund.Zeit, Wien).DateTime, TimeSpan.Zero);
            fund = fund with { Handel = fund.Handel is { } h ? h with { Zeit = zeit } : null, Bewegung = fund.Bewegung is { } b ? b with { Zeit = zeit } : null };
        }
        return fund.Ausgelassen is null && fund.Bewegung is { Einstufung: not null } z && e.Fehltausch.Values.Contains(z.Symbol)
            ? fund with { Ausgelassen = $"{z.Symbol} zählt laut deiner Entscheidung nicht." }
            : fund;
    }

    private static DateTimeOffset Weltzeit(DateTimeOffset zeit, Entscheidungen e, string wallet)
        => e.Ortszeit.Contains(wallet) ? new DateTimeOffset(zeit.DateTime, Wien.GetUtcOffset(zeit.DateTime)).ToUniversalTime() : zeit;

    /// <summary>
    /// Samt der Gegenseite von Überweisungen, für die eine Person nur das andere Wallet genannt hat.
    /// Wird dessen Liste später eingelesen, ist die Bewegung schon berücksichtigt.
    /// </summary>
    private static Daten ImWallet(Daten alle, Entscheidungen e, string wallet) => new(
        alle.Handel.Where(h => h.Wallet == wallet).ToList(),
        [
            .. alle.Transaktionen.Where(t => t.Wallet == wallet),
            .. alle.Transaktionen.Where(t => e.Gegenwallet.GetValueOrDefault(t.Id) == wallet)
                .Select(t => t with { Wallet = wallet, Eingang = !t.Eingang, Menge = t.Netto, Gebuehr = 0m })
        ]);

    private static Daten Mit(Daten daten, IEnumerable<Fund> funde)
    {
        var liste = funde.ToList();
        return new Daten([.. daten.Handel, .. liste.Where(f => f.Handel is not null).Select(f => f.Handel!)],
            [.. daten.Transaktionen, .. liste.Where(f => f.Bewegung is not null).Select(f => f.Bewegung!)]);
    }

    private static List<Walletbestand> Wirkung(
        Grundlage vorher, Grundlage nachher, string wallet, List<Vorschauzeile> zeilen, IReadOnlyDictionary<string, decimal>? kontostand)
    {
        Dictionary<string, decimal> Bestand(Grundlage g) => g.Ergebnis.Bestand.Where(p => p.Wallet == wallet).GroupBy(p => p.Symbol).ToDictionary(x => x.Key, x => x.Sum(p => p.Menge));
        var (alt, neu) = (Bestand(vorher), Bestand(nachher));
        var coins = zeilen.Where(z => z.Zustand is Zeilenzustand.Neu or Zeilenzustand.Pruefen)
            .SelectMany(z => z.Fund.Handel is { } h ? new[] { h.VonSymbol, h.NachSymbol, h.FremdSymbol ?? "" } : [z.Fund.Bewegung!.Symbol]);
        if (kontostand is not null)
            coins = coins.Concat(kontostand.Keys).Concat(neu.Keys);
        return coins.Distinct().Where(c => c != "" && !Buchungsart.IstGeld(c)).Order(StringComparer.Ordinal)
            .Select(c => new Walletbestand(c, alt.GetValueOrDefault(c), neu.GetValueOrDefault(c), kontostand is null ? null : kontostand.GetValueOrDefault(c))).ToList();
    }

    private static IEnumerable<string> Hinweise(Grundlage grundlage, Daten alle, string wallet, IReadOnlyList<Gelesen> gelesen, List<Vorschauzeile> zeilen)
    {
        var e = grundlage.Entscheidungen;
        var namen = new Walletnamen(e);
        string Text(string w) => $"{namen.Name(w)} von {namen.Person(w)}";

        foreach (var anbieter in gelesen.Select(g => g.Anbieter).OfType<string>().Distinct())
            if (!namen.Name(wallet).Contains(anbieter, StringComparison.OrdinalIgnoreCase) && e.Wallets.Any(w => namen.Name(w.Name).Contains(anbieter, StringComparison.OrdinalIgnoreCase)))
                yield return $"Diese Datei kommt von {anbieter}, gewählt ist aber {Text(wallet)}.";

        // Kennt ein anderes Wallet mehr dieser Zeilen, wurde vermutlich das falsche gewählt.
        var hier = zeilen.Count(z => z.Zustand == Zeilenzustand.Vorhanden);
        var funde = zeilen.Where(z => z.Zustand != Zeilenzustand.Ausgelassen).Select(z => z.Fund).ToList();
        foreach (var w in e.Wallets.Where(w => w.Name != wallet))
            if (Abgleich.Vergleiche(funde, ImWallet(alle, e, w.Name)).Count(a => a.Zustand == Zeilenzustand.Vorhanden) is var anzahl && anzahl > hier)
                yield return anzahl == 1 ? $"Eine dieser Zeilen gibt es schon bei {Text(w.Name)}." : $"{anzahl} dieser Zeilen gibt es schon bei {Text(w.Name)}.";
    }

    private static string Pruefsumme(byte[] inhalt) => Convert.ToHexString(SHA256.HashData(inhalt)).ToLowerInvariant();
}
