using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CryptoTracker.Application;
using CryptoTracker.Application.Assistent;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain.Uebernahme;
using CryptoTracker.Infrastructure.Import;

namespace CryptoTracker.Infrastructure;

/// <summary>Die eigenen Daten. Gerechnet wird neu, sobald sich etwas daran ändert.</summary>
public class Datenablage(IDateispeicher speicher) : IGrundlagenquelle, INachweisablage, ISicherungsquelle, IImportablage, IBoersenzugaenge, IAssistentablage
{
    protected const string DatenDatei = "daten.json", EntscheidungenDatei = "entscheidungen.json", KurseDatei = "kurse.json";
    private const string ZuordnungenDatei = "zuordnungen.json", Nachweise = "finanzamt/", ImporteDatei = "importe.json", Originale = "importe/";
    private const string SicherungDatei = "sicherung.json", BinanceDatei = "binance.json", AssistentDatei = "assistent.json";

    /// <summary>Der Zugang der NAS, die Schlüssel zu Binance und die Gespräche mit dem Assistenten. Auf einem neuen System beginnen sie neu.</summary>
    internal static readonly IReadOnlySet<string> Einstellungen = new HashSet<string> { SicherungDatei, BinanceDatei, AssistentDatei };

    /// <summary>Woraus gerechnet wird.</summary>
    private static readonly IReadOnlySet<string> Grunddateien = new HashSet<string> { DatenDatei, EntscheidungenDatei, KurseDatei, ZuordnungenDatei, ImporteDatei };

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNameCaseInsensitive = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, Converters = { new JsonStringEnumConverter() }
    };

    private readonly Lock _sperre = new();
    private (string Stand, Grundlage Grundlage)? _gerechnet;

    public bool Vorhanden => speicher.Stand().Count(d => d.Name is DatenDatei or EntscheidungenDatei) == 2;

    public Grundlage Lade()
    {
        lock (_sperre)
        {
            var stand = string.Join('|', speicher.Stand().Where(d => Grunddateien.Contains(d.Name)).Select(d => $"{d.Name}:{d.Nummer}"));
            if (_gerechnet is { } g && g.Stand == stand)
                return g.Grundlage;
            var grundlage = Probe(Importbuch());
            _gerechnet = (stand, grundlage);
            return grundlage;
        }
    }

    public Importbuch Importbuch()
    {
        lock (_sperre)
            return Lies<Importbuch>(ImporteDatei) ?? Application.Import.Importbuch.Leer;
    }

    public Daten Zeilen()
    {
        lock (_sperre)
            return Importbuch().Ergaenze(LiesDaten());
    }

    public Grundlage Probe(Importbuch buch)
    {
        lock (_sperre)
        {
            var daten = buch.Ergaenze(LiesDaten());
            return Grundlage.Berechne(buch.Ergaenze(Lies<Entscheidungen>(EntscheidungenDatei) ?? new Entscheidungen()), daten.Handel, daten.Transaktionen, LiesKurse(), LiesBuch());
        }
    }

    public void Aendere(Func<Importbuch, Importbuch> aenderung, IReadOnlyList<Abzugsdatei>? originale = null)
    {
        lock (_sperre)
            speicher.Schreibe(
            [
                .. (originale ?? []).Select(o => o with { Name = Originale + Convert.ToHexStringLower(SHA256.HashData(o.Inhalt)) + Path.GetExtension(o.Name).ToLowerInvariant() }).DistinctBy(o => o.Name),
                Datei(ImporteDatei, aenderung(Importbuch()))
            ]);
    }

    public void MerkeKurse(IReadOnlyDictionary<string, decimal?> kurse)
    {
        lock (_sperre)
        {
            var alle = LiesKurse();
            foreach (var (schluessel, kurs) in kurse)
                alle[schluessel] = kurs;
            Schreibe(alle);
        }
    }

    public Boersenzugang? Zugang(string wallet)
    {
        lock (_sperre)
            return Zugaenge().GetValueOrDefault(wallet) is { } z ? z with { Geheimnis = Geheimnisschutz.Oeffne(z.Geheimnis ?? "") } : null;
    }

    public void Merke(string wallet, Boersenzugang? zugang)
    {
        lock (_sperre)
        {
            var alle = Zugaenge();
            alle.Remove(wallet);
            if (zugang is not null)
                alle[wallet] = zugang with { Geheimnis = Geheimnisschutz.Schuetze(zugang.Geheimnis ?? "") };
            speicher.SchreibeEinstellung(BinanceDatei, alle.Count == 0 ? null : Bytes(alle));
        }
    }

    public Assistentbuch Assistentbuch()
    {
        lock (_sperre)
            return Lies<Assistentbuch>(speicher.LiesEinstellung(AssistentDatei), AssistentDatei) ?? Application.Assistent.Assistentbuch.Leer;
    }

    public void Aendere(Func<Assistentbuch, Assistentbuch> aenderung)
    {
        lock (_sperre)
            speicher.SchreibeEinstellung(AssistentDatei, Bytes(aenderung(Assistentbuch())));
    }

    private Dictionary<string, Boersenzugang> Zugaenge() => Lies<Dictionary<string, Boersenzugang>>(speicher.LiesEinstellung(BinanceDatei), BinanceDatei) ?? [];

    public void Aendere(Func<Zuordnungsbuch, Zuordnungsbuch> aenderung)
    {
        lock (_sperre)
            speicher.Schreibe([Datei(ZuordnungenDatei, aenderung(LiesBuch()))]);
    }

    public void Lege(string name, byte[] inhalt) => speicher.Schreibe([new Abzugsdatei(Nachweise + Path.GetFileName(name), inhalt)]);

    public byte[]? Hole(string name) => speicher.Lies(Nachweise + Path.GetFileName(name));

    public Datenabzug Abzug()
    {
        // Gerechnet und gelesen wird unter derselben Sperre, damit beides vom selben Stand ist.
        lock (_sperre)
            return new Datenabzug(speicher.Stand().Select(d => new Abzugsdatei(d.Name, speicher.Lies(d.Name)!)).ToList(), Lade());
    }

    public DateTimeOffset LetzteAenderung() => speicher.Stand().Select(d => d.Zeit).DefaultIfEmpty(DateTimeOffset.UnixEpoch).Max();

    public Sicherungseinstellung Einstellung()
    {
        lock (_sperre)
            return Lies<Sicherungseinstellung>(speicher.LiesEinstellung(SicherungDatei), SicherungDatei) ?? Sicherungseinstellung.Leer;
    }

    public void Aendere(Func<Sicherungseinstellung, Sicherungseinstellung> aenderung)
    {
        lock (_sperre)
            speicher.SchreibeEinstellung(SicherungDatei, Bytes(aenderung(Einstellung())));
    }

    public bool Leer => speicher.Stand().Count == 0;

    public void SpieleEin(IReadOnlyList<Abzugsdatei> dateien)
    {
        lock (_sperre)
        {
            if (!Leer)
                throw new Sicherungsfehler("Hier sind schon Daten. Eingespielt wird nur, solange noch nichts da ist.");
            speicher.Schreibe(dateien);
        }
    }

    private Zuordnungsbuch LiesBuch() => Lies<Zuordnungsbuch>(ZuordnungenDatei) ?? Zuordnungsbuch.Leer;

    /// <summary>Die Zeilen der bisherigen Datenbank, wie sie das Werkzeug „holen“ abgelegt hat.</summary>
    public Daten LiesDaten() => Lies<Daten>(DatenDatei) ?? new Daten([], []);

    public Dictionary<string, decimal?> LiesKurse() => Lies<Dictionary<string, decimal?>>(KurseDatei) ?? [];

    public void Schreibe(Daten daten) => speicher.Schreibe([Datei(DatenDatei, daten)]);

    public void Schreibe(Dictionary<string, decimal?> kurse) => speicher.Schreibe([Datei(KurseDatei, kurse)]);

    private T? Lies<T>(string datei) where T : class => Lies<T>(speicher.Lies(datei), datei);

    /// <returns><c>null</c> nur, wenn es die Datei nicht gibt.</returns>
    private static T? Lies<T>(byte[]? inhalt, string datei) where T : class => inhalt is null ? null
        : JsonSerializer.Deserialize<T>(inhalt.AsSpan(inhalt.AsSpan().StartsWith(Bom) ? Bom.Length : 0), Json) ?? throw new InvalidDataException($"{datei} ist leer.");

    /// <summary>Von Hand bearbeitete Dateien fangen unter Windows manchmal damit an.</summary>
    private static ReadOnlySpan<byte> Bom => [0xEF, 0xBB, 0xBF];

    private static byte[] Bytes<T>(T wert) => JsonSerializer.SerializeToUtf8Bytes(wert, Json);

    private static Abzugsdatei Datei<T>(string name, T wert) => new(name, Bytes(wert));
}

/// <summary>Ein Ordner mit den eigenen Daten auf diesem Rechner: für die Werkzeuge und zum Nachsehen in einer zurückgespielten Sicherung.</summary>
public sealed class LokalerOrdner(string ordner) : Datenablage(new Ordnerspeicher(ordner))
{
    public string Pfad(string datei) => Path.Combine(ordner, datei);
}
