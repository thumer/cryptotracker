namespace CryptoTracker.Application;

/// <summary>Wie die Anwendung läuft.</summary>
public enum OperatingMode
{
    /// <summary>Echter Betrieb mit Datenbank und Anmeldung. Gilt, wenn nichts anderes eingestellt ist.</summary>
    Normal = 0,

    /// <summary>Erfundene Beispieldaten im Speicher, automatisch angemeldet. Nur auf diesem Rechner.</summary>
    Demo = 1,

    /// <summary>Ein Ordner mit Dateien, automatisch angemeldet: zum Nachsehen in einer zurückgespielten Sicherung. Nur auf diesem Rechner.</summary>
    Lokal = 2,
}

public sealed class AppOptions
{
    public const string SectionName = "App";

    public OperatingMode Mode { get; set; } = OperatingMode.Normal;

    /// <summary>
    /// Public address of the application, used in links sent by e-mail and as the domain of passkeys.
    /// When empty, the address of the current request is used, which is only acceptable during local development.
    /// </summary>
    public string? PublicUrl { get; set; }

    /// <summary>
    /// E-mail address of the first administrator. The account is created at startup if it
    /// does not exist yet; the person then sets a password through "forgot password".
    /// </summary>
    public string? InitialAdminEmail { get; set; }

    /// <summary>
    /// How many sign-in and password requests one network address may send per minute.
    /// Slows down password guessing and flooding a mailbox with reset links.
    /// </summary>
    public int AuthRequestsPerMinute { get; set; } = 20;
}
