namespace CryptoTracker.Domain;

/// <summary>
/// Stichtage und Sätze für Kryptowährungen im Privatvermögen (Österreich).
/// </summary>
public static class Steuerregeln
{
    /// <summary>Was ab diesem Tag angeschafft wurde, ist Neubestand (§ 124b Z 384 EStG).</summary>
    public static readonly DateOnly ErsterTagNeubestand = new(2021, 3, 1);

    /// <summary>Ab diesem Tag gilt § 27b EStG; der Tausch Coin gegen Coin ist im Neubestand keine Realisierung mehr.</summary>
    public static readonly DateOnly ErsterTagKryptobesteuerung = new(2022, 3, 1);

    /// <summary>Ab diesem Tag gilt der gleitende Durchschnittspreis (§§ 2 und 7 KryptowährungsVO).</summary>
    public static readonly DateOnly ErsterTagDurchschnittspreis = new(2023, 1, 1);

    /// <summary>Besonderer Steuersatz (§ 27a Abs. 1 EStG).</summary>
    public const decimal Steuersatz = 0.275m;

    private static readonly TimeZoneInfo Wien = TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    /// <summary>Der Kalendertag in Österreich, der für alle Stichtage zählt.</summary>
    public static DateOnly Tag(DateTimeOffset zeit)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(zeit, Wien).DateTime);

    public static Topf TopfFuer(DateTimeOffset angeschafft)
        => Tag(angeschafft) < ErsterTagNeubestand ? Topf.Altbestand : Topf.Neubestand;

    /// <summary>Kaufmännisch auf Cent.</summary>
    public static decimal AufCent(decimal betrag) => Math.Round(betrag, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Wie eine Realisierung zu behandeln ist. Neubestand ab 1.3.2022 fällt unter § 27b, alles andere
    /// ist ein Spekulationsgeschäft nach § 31 EStG, wenn höchstens ein Jahr zwischen Anschaffung und Veräußerung liegt.
    /// </summary>
    public static Behandlung BehandlungFuer(Topf topf, DateTimeOffset angeschafft, DateTimeOffset realisiert)
    {
        if (topf == Topf.Neubestand && Tag(realisiert) >= ErsterTagKryptobesteuerung)
            return Behandlung.Kryptoeinkunft;

        return Tag(realisiert) <= Tag(angeschafft).AddYears(1) ? Behandlung.Spekulation : Behandlung.Steuerfrei;
    }
}
