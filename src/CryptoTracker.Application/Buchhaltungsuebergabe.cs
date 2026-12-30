using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <summary>
/// Ein festgeschriebenes Jahr für die Buchhaltung, beschrieben in <c>docs/BUCHHALTUNG.md</c>. Einzelne Vorgänge stehen nicht darin.
/// Wer ein Feld umbenennt oder seine Bedeutung ändert, erhöht <see cref="Version"/>.
/// </summary>
/// <param name="Kennzahlen">Des Formulars E 1kv; <c>null</c> vor 2022, weil es sie da noch nicht gab.</param>
/// <param name="Spekulation">Gewinn oder Verlust nach § 31 EStG. Er gehört nicht in die Kennzahlen, sondern in die E 1 selbst.</param>
/// <param name="EinbehalteneSteuerFehlt">Es gibt Einkünfte mit KESt-Abzug. Die Kennzahl 899 kennt der Cryptotracker nicht; eine Person muss sie ergänzen.</param>
/// <param name="Pruefsumme">Des Datenstands beim Festschreiben, siehe <see cref="Jahressperre.Pruefsumme"/>.</param>
/// <param name="Nachweise">Nur Name und Prüfsumme; damit lässt sich eine dazugelegte Datei wiedererkennen.</param>
public sealed record Buchhaltungsuebergabe(
    string Art, int Version, string Person, int Jahr, int Fassung, DateTimeOffset Festgeschrieben, IReadOnlyDictionary<string, decimal>? Kennzahlen,
    decimal Spekulation, bool EinbehalteneSteuerFehlt, string Pruefsumme, IReadOnlyList<Ablagedatei> Nachweise)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    public static Buchhaltungsuebergabe Aus(Jahreseintrag eintrag, Jahresabschluss abschluss)
    {
        var e = abschluss.Ergebnis;
        return new Buchhaltungsuebergabe(
            "cryptotracker-jahresergebnis", 1, eintrag.Person, eintrag.Jahr, abschluss.Fassung, eintrag.Zeit,
            Nachweis.HatKennzahlen(eintrag.Jahr)
                ? new Dictionary<string, decimal> { ["171"] = Cent(e.Kz171), ["172"] = Cent(e.Kz172), ["173"] = Cent(e.Kz173), ["174"] = Cent(e.Kz174), ["175"] = Cent(e.Kz175), ["176"] = Cent(e.Kz176) }
                : null,
            Cent(e.Spekulation), e.Kz171 + e.Kz173 + e.Kz175 > 0m, abschluss.Pruefsumme, [abschluss.Pdf, abschluss.Excel]);
    }

    /// <summary>Immer mit zwei Stellen, damit dasselbe Ergebnis immer dieselbe Datei ergibt.</summary>
    private static decimal Cent(decimal betrag) => Steuerregeln.AufCent(betrag) + 0.00m;

    public byte[] AlsJson() => JsonSerializer.SerializeToUtf8Bytes(this, Json);
}
