using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CryptoTracker.Application;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Infrastructure;

/// <summary>Die Zeilen der bisherigen Datenbank, wie sie das Werkzeug „holen“ ablegt.</summary>
public sealed record Daten(IReadOnlyList<Handelszeile> Handel, IReadOnlyList<Transaktionszeile> Transaktionen);

/// <summary>
/// Der Ordner mit den eigenen Daten; er liegt nur auf diesem Rechner. Gerechnet wird neu, sobald sich eine Datei ändert.
/// </summary>
public sealed class LokalerOrdner(string ordner) : IGrundlagenquelle, INachweisablage, ISicherungsquelle
{
    private const string DatenDatei = "daten.json", EntscheidungenDatei = "entscheidungen.json", KurseDatei = "kurse.json", ZuordnungenDatei = "zuordnungen.json", Nachweise = "finanzamt", SicherungDatei = "sicherung.json", Unfertig = ".neu";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNameCaseInsensitive = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, Converters = { new JsonStringEnumConverter() }
    };

    private readonly Lock _sperre = new();
    private (string Stand, Grundlage Grundlage)? _gerechnet;

    public bool Vorhanden => File.Exists(Pfad(DatenDatei)) && File.Exists(Pfad(EntscheidungenDatei));

    public Grundlage Lade()
    {
        lock (_sperre)
        {
            var stand = string.Join('|', new[] { DatenDatei, EntscheidungenDatei, KurseDatei, ZuordnungenDatei }.Select(d => File.GetLastWriteTimeUtc(Pfad(d)).Ticks));
            if (_gerechnet is { } g && g.Stand == stand)
                return g.Grundlage;
            var daten = LiesDaten();
            var grundlage = Grundlage.Berechne(Lies<Entscheidungen>(EntscheidungenDatei), daten.Handel, daten.Transaktionen, LiesKurse(), LiesBuch());
            _gerechnet = (stand, grundlage);
            return grundlage;
        }
    }

    public void Aendere(Func<Zuordnungsbuch, Zuordnungsbuch> aenderung)
    {
        lock (_sperre)
        {
            Ersetze(Pfad(ZuordnungenDatei), JsonSerializer.SerializeToUtf8Bytes(aenderung(LiesBuch()), Json));
            _gerechnet = null;
        }
    }

    public void Lege(string name, byte[] inhalt)
    {
        Directory.CreateDirectory(Pfad(Nachweise));
        Ersetze(Nachweis(name), inhalt);
    }

    public byte[]? Hole(string name) => File.Exists(Nachweis(name)) ? File.ReadAllBytes(Nachweis(name)) : null;

    public Datenabzug Abzug()
    {
        // Gerechnet und gelesen wird unter derselben Sperre, damit beides vom selben Stand ist.
        lock (_sperre)
            return new Datenabzug(Gesichert().Select(p => new Abzugsdatei(Path.GetRelativePath(ordner, p).Replace('\\', '/'), File.ReadAllBytes(p))).ToList(), Lade());
    }

    public DateTimeOffset LetzteAenderung() => Gesichert().Select(File.GetLastWriteTimeUtc).Max();

    /// <summary>Alles im Ordner. Nur der Zugang der NAS bleibt hier: Er gehört zu diesem Rechner und wird auf einem neuen neu angelegt.</summary>
    private IEnumerable<string> Gesichert() => Directory.EnumerateFiles(ordner, "*", SearchOption.AllDirectories)
        .Where(p => !p.EndsWith(Unfertig, StringComparison.Ordinal) && p != Pfad(SicherungDatei)).Order(StringComparer.Ordinal);

    public Sicherungseinstellung Einstellung()
    {
        lock (_sperre)
            return File.Exists(Pfad(SicherungDatei)) ? Lies<Sicherungseinstellung>(SicherungDatei) : Sicherungseinstellung.Leer;
    }

    public void Aendere(Func<Sicherungseinstellung, Sicherungseinstellung> aenderung)
    {
        lock (_sperre)
            Ersetze(Pfad(SicherungDatei), JsonSerializer.SerializeToUtf8Bytes(aenderung(Einstellung()), Json));
    }

    private string Nachweis(string name) => Path.Combine(Pfad(Nachweise), Path.GetFileName(name));

    /// <summary>Erst vollständig daneben schreiben, dann austauschen: Ein Absturz mittendrin darf keine Entscheidung kosten.</summary>
    private static void Ersetze(string pfad, byte[] inhalt)
    {
        File.WriteAllBytes(pfad + Unfertig, inhalt);
        File.Move(pfad + Unfertig, pfad, overwrite: true);
    }

    private Zuordnungsbuch LiesBuch() => File.Exists(Pfad(ZuordnungenDatei)) ? Lies<Zuordnungsbuch>(ZuordnungenDatei) : Zuordnungsbuch.Leer;

    public Daten LiesDaten() => Lies<Daten>(DatenDatei);

    public Dictionary<string, decimal?> LiesKurse() => File.Exists(Pfad(KurseDatei)) ? Lies<Dictionary<string, decimal?>>(KurseDatei) : [];

    public void Schreibe(Daten daten) => Schreib(DatenDatei, daten);

    public void Schreibe(Dictionary<string, decimal?> kurse) => Schreib(KurseDatei, kurse);

    public string Pfad(string datei) => Path.Combine(ordner, datei);

    private T Lies<T>(string datei) => JsonSerializer.Deserialize<T>(File.ReadAllText(Pfad(datei)), Json)
        ?? throw new InvalidDataException($"{datei} ist leer.");

    private void Schreib<T>(string datei, T wert) => Ersetze(Pfad(datei), JsonSerializer.SerializeToUtf8Bytes(wert, Json));
}
