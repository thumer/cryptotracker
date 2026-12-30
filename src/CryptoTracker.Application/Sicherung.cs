namespace CryptoTracker.Application;

/// <summary>Für ihn wird jede Sicherung verschlüsselt. Den privaten Teil kennt die Anwendung nie.</summary>
/// <param name="Oeffentlich">Der öffentliche Schlüssel als PEM.</param>
/// <param name="Kennung">SHA-256 des öffentlichen Schlüssels; sie steht auch in jeder Sicherung.</param>
public sealed record Sicherungsschluessel(string Oeffentlich, string Kennung, DateTimeOffset Seit);

/// <summary>Womit die NAS abholen darf.</summary>
/// <param name="Adresse">Unter dieser Adresse erreicht die NAS diesen Rechner; das Zertifikat gilt nur dafür.</param>
/// <param name="Pruefwert">SHA-256 des Zugangsschlüssels. Der Schlüssel selbst wird nicht aufbewahrt.</param>
/// <param name="Zertifikat">Zertifikat samt Schlüssel (PKCS#12, Base64) für die Verbindung im Heimnetz.</param>
public sealed record Sicherungszugang(string Adresse, string Pruefwert, string Zertifikat, DateTimeOffset Seit);

/// <param name="Zeit">Wann die NAS gemeldet hat, dass alles da ist.</param>
/// <param name="Stand">Von wann die Daten darin sind.</param>
public sealed record Sicherungslauf(DateTimeOffset Zeit, string Satz, DateTimeOffset Stand, long Bytes, string Kennung);

public sealed record Sicherungseinstellung(Sicherungsschluessel? Schluessel, Sicherungszugang? Zugang, IReadOnlyList<Sicherungslauf> Laeufe)
{
    private const int GemerkteLaeufe = 10;

    public static readonly Sicherungseinstellung Leer = new(null, null, []);

    /// <summary>Der letzte Lauf, den man mit dem heutigen Schlüssel lesen kann.</summary>
    public Sicherungslauf? Letzter => Laeufe.LastOrDefault(l => l.Kennung == Schluessel?.Kennung);

    public Sicherungseinstellung Mit(Sicherungslauf lauf) => this with { Laeufe = Laeufe.Append(lauf).TakeLast(GemerkteLaeufe).ToList() };
}

public enum Sicherungslage { NichtEingerichtet, Wartet, Aktuell, Ueberfaellig }

public static class Sicherungsregel
{
    /// <summary>Abgeholt wird täglich. Der Rechner darf dazwischen aus sein, solange sich nichts geändert hat.</summary>
    public static readonly TimeSpan MitAenderung = TimeSpan.FromHours(36), OhneAenderung = TimeSpan.FromDays(7);

    public static Sicherungslage Lage(Sicherungseinstellung e, DateTimeOffset letzteAenderung, DateTimeOffset jetzt)
    {
        if (e is not { Schluessel: { } schluessel, Zugang: { } zugang })
            return Sicherungslage.NichtEingerichtet;
        if (e.Letzter is not { } letzter)
            return jetzt - (schluessel.Seit > zugang.Seit ? schluessel.Seit : zugang.Seit) > MitAenderung ? Sicherungslage.Ueberfaellig : Sicherungslage.Wartet;
        return jetzt - letzter.Zeit > (letzteAenderung > letzter.Stand ? MitAenderung : OhneAenderung) ? Sicherungslage.Ueberfaellig : Sicherungslage.Aktuell;
    }
}

/// <param name="Name">Relativ zum Datenordner, mit „/“ getrennt.</param>
public sealed record Abzugsdatei(string Name, byte[] Inhalt);

/// <summary>Alles, was sich nicht neu erzeugen lässt, zu einem Zeitpunkt.</summary>
/// <param name="Grundlage">Was aus genau diesen Dateien gerechnet wurde.</param>
public sealed record Datenabzug(IReadOnlyList<Abzugsdatei> Dateien, Grundlage Grundlage);

public interface ISicherungsquelle
{
    Datenabzug Abzug();
    DateTimeOffset LetzteAenderung();
    Sicherungseinstellung Einstellung();
    void Aendere(Func<Sicherungseinstellung, Sicherungseinstellung> aenderung);
}
