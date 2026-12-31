using System.Globalization;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application.Import;

/// <summary>Alle Zeilen, aus denen gerechnet wird.</summary>
public sealed record Daten(IReadOnlyList<Handelszeile> Handel, IReadOnlyList<Transaktionszeile> Transaktionen);

/// <summary>Eine eingelesene Datei; das Original liegt unverändert in der Ablage.</summary>
public sealed record Importdatei(string Name, string Sha256);

/// <summary>Was bei einem Import dazugekommen ist.</summary>
public sealed record Importlauf(
    string Id, DateTimeOffset Zeit, string Wallet, string Quelle, IReadOnlyList<Importdatei> Dateien,
    IReadOnlyList<Handelszeile> Handel, IReadOnlyList<Transaktionszeile> Transaktionen);

/// <summary>Eine andere abgegebene Menge für einen Handel, dessen Liste nicht stimmt. Die Zeile selbst bleibt, wie sie ist.</summary>
public sealed record Mengenberichtigung(decimal Menge, string Grund);

/// <summary>Ein Wallet, das in der Anwendung angelegt wurde.</summary>
public sealed record NeuesWallet(string Name, string Person, string Anzeige);

/// <summary>
/// Alles, was seit der Übernahme eingelesen wurde. Die übernommenen Zeilen selbst werden nie angefasst;
/// deshalb lässt sich jeder Import wieder zurücknehmen.
/// </summary>
public sealed record Importbuch
{
    /// <summary>Weit über den Nummern der bisherigen Datenbank, damit sich beide nie überschneiden.</summary>
    public const int ErsteId = 1_000_001;

    public static readonly Importbuch Leer = new();

    /// <summary>Wird nie zurückgesetzt: An einer Nummer hängen Zuordnungen, auch wenn ihr Import zurückgenommen wurde.</summary>
    public int NaechsteId { get; init; } = ErsteId;
    public IReadOnlyList<Importlauf> Importe { get; init; } = [];
    public IReadOnlyList<NeuesWallet> Wallets { get; init; } = [];
    /// <summary>Von der Person festgelegt, was ein Ein- oder Ausgang war.</summary>
    public IReadOnlyDictionary<int, Einstufung> Einstufungen { get; init; } = new Dictionary<int, Einstufung>();
    /// <summary>Ein- und Ausgänge, deren andere Seite ein eigenes Wallet ist, für das keine Zeile da ist.</summary>
    public IReadOnlyDictionary<int, string> Gegenwallets { get; init; } = new Dictionary<int, string>();

    /// <summary>Zeiträume, aus denen laut Angabe der Person alles da ist.</summary>
    public IReadOnlyList<Zeitraumangabe> Zeitraeume { get; init; } = [];
    /// <summary>Wallets, für die es keine Liste zum Einlesen gibt.</summary>
    public IReadOnlyList<string> OhneListe { get; init; } = [];
    /// <summary>Was an einem Tag wirklich in einem Wallet war; dient nur dem Vergleich.</summary>
    public IReadOnlyList<Standeintrag> Staende { get; init; } = [];

    /// <summary>Adressen zu Zeilen, die beim ersten Einlesen keine hatten. Ändern nichts am Bestand.</summary>
    public IReadOnlyDictionary<int, string> Adressen { get; init; } = new Dictionary<int, string>();

    /// <summary>Berichtigte Mengen nach der Nummer des Handels.</summary>
    public IReadOnlyDictionary<int, Mengenberichtigung> Berichtigungen { get; init; } = new Dictionary<int, Mengenberichtigung>();
    /// <summary>Titel der offenen Fragen, die eine Person als erledigt markiert hat.</summary>
    public IReadOnlyList<string> ErledigteFragen { get; init; } = [];

    /// <summary>Fügt einen Import an und gibt seinen Zeilen ihre endgültigen Nummern.</summary>
    public Importbuch Mit(Importlauf lauf)
    {
        var id = NaechsteId;
        var fertig = lauf with
        {
            Handel = lauf.Handel.Select(h => h with { Id = id++ }).ToList(),
            Transaktionen = lauf.Transaktionen.Select(t => t with { Id = id++ }).ToList()
        };
        return this with { Importe = [.. Importe, fertig], NaechsteId = id };
    }

    public Importbuch Ohne(string importId)
    {
        var ids = Importe.Where(i => i.Id == importId).SelectMany(i => i.Transaktionen).Select(t => t.Id).ToHashSet();
        var handel = Importe.Where(i => i.Id == importId).SelectMany(i => i.Handel).Select(h => h.Id).ToHashSet();
        return this with
        {
            Importe = Importe.Where(i => i.Id != importId).ToList(),
            Einstufungen = Einstufungen.Where(e => !ids.Contains(e.Key)).ToDictionary(),
            Gegenwallets = Gegenwallets.Where(e => !ids.Contains(e.Key)).ToDictionary(),
            Adressen = Adressen.Where(e => !ids.Contains(e.Key)).ToDictionary(),
            Berichtigungen = Berichtigungen.Where(e => !handel.Contains(e.Key)).ToDictionary(),
            Zeitraeume = Zeitraeume.Where(z => z.ImportId != importId).ToList()
        };
    }

    public Importbuch Mit(Zeitraumangabe zeitraum) => this with { Zeitraeume = [.. Zeitraeume, zeitraum] };

    public Importbuch OhneZeitraum(string id) => this with { Zeitraeume = Zeitraeume.Where(z => z.Id != id).ToList() };

    public Importbuch MitListe(string wallet, bool vorhanden)
    {
        var rest = OhneListe.Where(w => w != wallet);
        return this with { OhneListe = vorhanden ? rest.ToList() : rest.Append(wallet).ToList() };
    }

    public Importbuch MitAdressen(IReadOnlyDictionary<int, string> adressen) => adressen.Count == 0 ? this : this with { Adressen = Vereint(Adressen, adressen) };

    public Importbuch Mit(NeuesWallet wallet) => this with { Wallets = [.. Wallets, wallet] };

    /// <summary>Beides leer heißt: wieder offen.</summary>
    public Importbuch MitEinordnung(int id, Einstufung? einstufung, string? gegenwallet)
    {
        var einstufungen = new Dictionary<int, Einstufung>(Einstufungen);
        var wallets = new Dictionary<int, string>(Gegenwallets);
        einstufungen.Remove(id);
        wallets.Remove(id);
        if (gegenwallet is not null)
            wallets[id] = gegenwallet;
        else if (einstufung is { } e)
            einstufungen[id] = e;
        return this with { Einstufungen = einstufungen, Gegenwallets = wallets };
    }

    /// <summary>Ohne Berichtigung gilt wieder die Liste.</summary>
    public Importbuch MitBerichtigung(int id, Mengenberichtigung? berichtigung)
    {
        var neu = new Dictionary<int, Mengenberichtigung>(Berichtigungen);
        neu.Remove(id);
        if (berichtigung is not null)
            neu[id] = berichtigung;
        return this with { Berichtigungen = neu };
    }

    public Importbuch MitFrage(string titel, bool erledigt)
    {
        var rest = ErledigteFragen.Where(t => t != titel);
        return this with { ErledigteFragen = erledigt ? rest.Append(titel).ToList() : rest.ToList() };
    }

    public Daten Ergaenze(Daten daten) => new(
        daten.Handel.Concat(Importe.SelectMany(i => i.Handel)).Select(h => Berichtigungen.TryGetValue(h.Id, out var b)
            ? h with { VonMenge = b.Menge, VonGebuehr = 0m, Notiz = $"Berichtigt, laut Liste {(h.VonMenge + h.VonGebuehr).ToString("0.##########", Deutsch)} {h.VonSymbol}. {b.Grund}" } : h).ToList(),
        daten.Transaktionen.Concat(Importe.SelectMany(i => i.Transaktionen)).Select(t => t.Adresse is null && Adressen.TryGetValue(t.Id, out var a) ? t with { Adresse = a } : t).ToList());

    public Entscheidungen Ergaenze(Entscheidungen e) => e with
    {
        Wallets = [.. e.Wallets, .. Wallets.Select(w => new Wallet(w.Name, w.Person))],
        Walletnamen = Vereint(e.Walletnamen, Wallets.Select(w => KeyValuePair.Create(w.Name, w.Anzeige))),
        Einstufungen = Vereint(e.Einstufungen, Einstufungen),
        Gegenwallet = Vereint(e.Gegenwallet, Gegenwallets),
        OffenePunkte = e.OffenePunkte.Where(p => !ErledigteFragen.Contains(p.Titel)).ToList(),
        ErledigtePunkte = e.OffenePunkte.Where(p => ErledigteFragen.Contains(p.Titel)).ToList()
    };

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-AT");

    private static Dictionary<TKey, TWert> Vereint<TKey, TWert>(IReadOnlyDictionary<TKey, TWert> a, IEnumerable<KeyValuePair<TKey, TWert>> b) where TKey : notnull
    {
        var ergebnis = new Dictionary<TKey, TWert>(a);
        foreach (var (k, v) in b)
            ergebnis[k] = v;
        return ergebnis;
    }
}

/// <summary>Bewahrt das Importbuch, die eingelesenen Originale und die Tageskurse auf.</summary>
public interface IImportablage
{
    Importbuch Importbuch();

    /// <summary>Alle Zeilen, die übernommenen und die eingelesenen.</summary>
    Daten Zeilen();

    /// <summary>Rechnet mit einem anderen Importbuch, ohne es zu speichern.</summary>
    Grundlage Probe(Importbuch buch);

    /// <param name="originale">Werden vor dem Buch abgelegt, unter ihrer Prüfsumme.</param>
    void Aendere(Func<Importbuch, Importbuch> aenderung, IReadOnlyList<Abzugsdatei>? originale = null);

    void MerkeKurse(IReadOnlyDictionary<string, decimal?> kurse);
}

/// <summary>Schlusskurse in Euro. Hinaus gehen nur Coin und Datum.</summary>
public interface ITageskurse
{
    /// <returns><c>null</c>, wenn der Coin an diesem Tag nicht gehandelt wurde.</returns>
    Task<decimal?> TageskursAsync(string symbol, DateOnly tag, CancellationToken abbruch = default);
}
