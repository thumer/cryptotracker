using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CryptoTracker.Application.Import;

namespace CryptoTracker.Infrastructure.Import;

/// <summary>Eine Tabelle aus CSV oder Excel, noch ohne Deutung.</summary>
internal static class Tabelle
{
    /// <param name="deutsch">Mit Strichpunkt getrennt: So speichert ein deutsches Excel, mit Komma vor den Nachkommastellen.</param>
    public static List<string[]> Lies(string name, byte[] inhalt, out bool deutsch)
    {
        deutsch = false;
        // Eine xlsx-Datei ist ein ZIP; der Inhalt zählt, nicht die Endung.
        if (inhalt is [0x50, 0x4B, ..])
            return AusExcel(name, inhalt);
        if (inhalt is [0xD0, 0xCF, 0x11, 0xE0, ..])
            throw new NichtLesbar($"„{name}“ ist eine alte oder mit Passwort geschützte Excel-Datei. Bitte in Excel als .xlsx oder .csv ohne Passwort speichern.");
        if (inhalt is [0x25, 0x50, 0x44, 0x46, ..])
            throw new NichtLesbar($"„{name}“ ist ein PDF. Bitte denselben Export als CSV oder Excel laden.");
        var text = Text(inhalt);
        var trenner = new[] { ';', '\t', ',' }.MaxBy(t => text.Split('\n').Take(30).Max(z => z.Count(c => c == t)));
        deutsch = trenner == ';';
        return AusText(text, trenner);
    }

    private static List<string[]> AusExcel(string name, byte[] inhalt)
    {
        try
        {
            using var mappe = new XLWorkbook(new MemoryStream(inhalt));
            var blatt = mappe.Worksheets.First();
            return blatt.RowsUsed().Select(z => Enumerable.Range(1, z.LastCellUsed()!.Address.ColumnNumber).Select(s => Zelle(z.Cell(s).Value)).ToArray()).ToList();
        }
        catch (Exception e) when (e is not NichtLesbar)
        {
            throw new NichtLesbar($"„{name}“ lässt sich nicht als Excel-Datei öffnen.");
        }
    }

    private static string Zelle(XLCellValue wert)
        => wert.IsDateTime ? wert.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : wert.IsNumber ? ((decimal)wert.GetNumber()).ToString(CultureInfo.InvariantCulture)
            : wert.ToString(CultureInfo.InvariantCulture).Trim();

    /// <summary>Neuere Exporte sind UTF-8, ältere aus Excel gespeicherte haben die Windows-Kodierung.</summary>
    private static string Text(byte[] inhalt)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(inhalt).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(inhalt);
        }
    }

    private static List<string[]> AusText(string text, char trenner)
    {
        var zeilen = new List<string[]>();
        var zeile = new List<string>();
        var feld = new StringBuilder();
        var inAnfuehrung = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inAnfuehrung)
            {
                if (c != '"')
                    feld.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"')
                    feld.Append(text[++i]);
                else
                    inAnfuehrung = false;
            }
            else if (c == '"' && string.IsNullOrWhiteSpace(feld.ToString()))
                (inAnfuehrung, _) = (true, feld.Clear());
            else if (c == trenner)
                Feldende();
            else if (c == '\n')
                Zeilenende();
            else if (c != '\r')
                feld.Append(c);
        }
        Zeilenende();
        return zeilen;

        void Feldende()
        {
            zeile.Add(feld.ToString().Trim());
            feld.Clear();
        }

        void Zeilenende()
        {
            Feldende();
            if (zeile.Any(f => f != ""))
                zeilen.Add([.. zeile]);
            zeile.Clear();
        }
    }
}

/// <summary>Eine Zeile mit Zugriff über den Spaltennamen.</summary>
/// <param name="deutsch">In „1,234“ trennt das Komma die Nachkommastellen; sonst steht es für Tausender.</param>
internal sealed partial class Zeile(IReadOnlyDictionary<string, int> spalten, string[] werte, TimeSpan versatz, bool deutsch)
{
    /// <returns><c>null</c>, wenn es keine der Spalten gibt oder nichts darin steht.</returns>
    public string? Text(params string[] namen)
    {
        foreach (var name in namen)
            if (spalten.TryGetValue(name, out var i) && i < werte.Length && werte[i] is not ("" or "-"))
                return werte[i];
        return null;
    }

    public string Pflicht(params string[] namen) => Text(namen) ?? throw new FormatException(namen[0]);

    public decimal Menge(params string[] namen) => Zahl(Pflicht(namen));
    public decimal MengeOder0(params string[] namen) => Text(namen) is { } t ? Zahl(t) : 0m;

    /// <summary>„0.56LTC“, „1,8E+11 ABC“: eine Menge mit ihrem Coin dahinter. Ein Coin kann auch mit einer Ziffer beginnen.</summary>
    public (decimal Menge, string Coin) MitCoin(params string[] namen)
    {
        var t = MengeUndCoin().Match(Pflicht(namen));
        return t.Success ? (Zahl(t.Groups[1].Value), t.Groups[2].Value) : throw new FormatException(namen[0]);
    }

    /// <summary>Als UTC. Nennt der Wert seine Zeitzone nicht selbst, gilt die aus der Kopfzeile.</summary>
    public DateTimeOffset Zeit(params string[] namen)
    {
        var text = Pflicht(namen);
        if (DateTime.TryParseExact(text, Zeitformen, CultureInfo.InvariantCulture, DateTimeStyles.None, out var zeit))
            return new DateTimeOffset(DateTime.SpecifyKind(zeit, DateTimeKind.Unspecified), TimeSpan.Zero) - versatz;
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var mitZone) && text.Contains('T')
            ? mitZone.ToUniversalTime()
            : throw new FormatException(namen[0]);
    }

    private decimal Zahl(string text)
    {
        var t = text.Replace("\u00A0", "").Replace(" ", "").Replace("€", "");
        var (punkt, komma) = (t.LastIndexOf('.'), t.LastIndexOf(','));
        // Kommt beides vor, steht das Dezimalzeichen hinten.
        t = komma > punkt && (deutsch || punkt >= 0 || !Tausender().IsMatch(t)) ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
        return decimal.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static readonly string[] Zeitformen =
    [
        "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd", "yy-MM-dd HH:mm:ss", "yyyy/MM/dd HH:mm:ss",
        "dd.MM.yyyy HH:mm:ss", "dd.MM.yyyy HH:mm", "dd.MM.yyyy", "d.M.yyyy H:mm", "d.M.yyyy H:mm:ss"
    ];

    [GeneratedRegex(@"^[-+]?[1-9]\d{0,2}(,\d{3})+$")]
    private static partial Regex Tausender();

    [GeneratedRegex(@"^([-+]?[\d.,]+(?:[eE][-+]?\d+)?)\s*(\S+)$")]
    private static partial Regex MengeUndCoin();
}
