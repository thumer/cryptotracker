using System.Globalization;
using CryptoTracker.Application;
using CryptoTracker.Domain;

namespace CryptoTracker.Infrastructure;

/// <summary>Wie Zahlen und Fachbegriffe in den Nachweisen stehen.</summary>
internal static class Schreibweise
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");
    private static readonly TimeZoneInfo Wien = TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    internal static string Euro(decimal? betrag) => betrag is { } b ? b.ToString("#,0.00", Deutsch).Replace('-', '−') + " €" : "offen";
    internal static string Menge(decimal menge) => menge.ToString("#,0.########", Deutsch);
    internal static string Kurs(decimal euro) => euro.ToString("#,0.00######", Deutsch) + " €";

    /// <summary>Beim Altbestand sind die Kosten ohne Bedeutung; fehlen sie, ist deshalb nichts offen.</summary>
    internal static string Kosten(Bestandszeile zeile) => zeile is { KostenEnde: null, Topf: Topf.Altbestand } ? "–" : Euro(zeile.KostenEnde);
    internal const string OhneKosten = "Ein Strich steht bei Altbestand aus einem Tausch ohne Tageskurs. Die Kosten sind dort nicht nötig, weil sein Verkauf nach einem Jahr steuerfrei ist.";
    internal static bool FehltNichtNoetig(Nachweis n) => n.Bestand.Any(b => b is { KostenEnde: null, Topf: Topf.Altbestand });

    internal static string Tag(DateOnly tag) => tag.ToString("dd.MM.yyyy", Deutsch);
    internal static DateTime Ortszeit(DateTimeOffset zeit) => TimeZoneInfo.ConvertTime(zeit, Wien).DateTime;
    internal static string Zeitpunkt(DateTimeOffset zeit) => Ortszeit(zeit).ToString("dd.MM.yyyy, HH:mm", Deutsch);

    internal static string Stand(Nachweisstand stand) => stand.Fassung is { } f
        ? $"Fassung {f}, festgeschrieben am {Zeitpunkt(stand.Zeit)}"
        : $"Entwurf vom {Zeitpunkt(stand.Zeit)}, nicht festgeschrieben";

    internal static string Text(RealisierungArt art) => art switch
    {
        RealisierungArt.Verkauf => "Verkauf",
        RealisierungArt.Zahlung => "Bezahlt",
        _ => "Tausch"
    };

    internal static string Text(BewegungArt art) => art switch
    {
        BewegungArt.Kauf => "Kauf",
        BewegungArt.Zugang => "Kostenlos erhalten",
        BewegungArt.Unbelegt => "Zugang ohne Beleg",
        BewegungArt.Tausch => "Tausch",
        BewegungArt.Transfer => "Transfer",
        _ => art.ToString()
    };

    internal static string Text(Vorgangsart art) => art switch
    {
        Vorgangsart.Zahlung => "Bezahlt",
        Vorgangsart.Uebergabe => "Übergabe",
        Vorgangsart.Zugang => "Kostenlos erhalten",
        Vorgangsart.LaufendeEinkunft => "Laufende Einkunft",
        Vorgangsart.Unbelegt => "Zugang ohne Beleg",
        Vorgangsart.Gebuehr => "Gebühr",
        Vorgangsart.Unbekannt => "Verbleib unbekannt",
        _ => art.ToString()
    };

    internal static string Steuerlich(Nachweisteil teil) => teil.Behandlung switch
    {
        Behandlung.Kryptoeinkunft => teil.Kennzahl is { } k ? $"Kennzahl {k}" : "kein Gewinn",
        Behandlung.Spekulation => "Spekulation (§\u00a031)",
        _ => "steuerfrei"
    };

    /// <summary>„Kauf 28.11.2022, Marktplatz: 1,25 ETH → Transfer 09.03.2023, Börse → …“</summary>
    internal static string Weg(Herkunftsfaden faden) => string.Join(" → ", faden.Schritte.Select((s, i) =>
        $"{Text(s.Art)} {Tag(s.Tag)}, {s.Walletname}" + (i == 0 || faden.Schritte[i - 1].Symbol != s.Symbol ? $": {Menge(s.Menge)} {s.Symbol}" : "")));

    internal static IReadOnlyList<(string Kennzahl, string Text, decimal Betrag)> Kennzahlen(Jahresergebnis j) =>
    [
        ("171", "Laufende Einkünfte mit KESt-Abzug", j.Kz171), ("172", "Laufende Einkünfte ohne KESt-Abzug", j.Kz172),
        ("173", "Gewinne mit KESt-Abzug", j.Kz173), ("174", "Gewinne ohne KESt-Abzug", j.Kz174),
        ("175", "Verluste mit KESt-Abzug", j.Kz175), ("176", "Verluste ohne KESt-Abzug", j.Kz176)
    ];

    internal const string Kursquelle =
        "Schlusskurs des Tages an der Börse Binance in Euro; wo es kein Euro-Paar gab, über den Dollar umgerechnet. An den Dollar gebundene Coins zählen als ein Dollar.";
}

/// <summary>Beide Formate zeigen denselben Nachweis.</summary>
public sealed class Nachweisschreiber : INachweisschreiber
{
    public byte[] Excel(Nachweis nachweis, Nachweisstand stand) => ExcelNachweis.Schreibe(nachweis, stand);
    public byte[] Pdf(Nachweis nachweis, Nachweisstand stand) => PdfNachweis.Schreibe(nachweis, stand);
}
