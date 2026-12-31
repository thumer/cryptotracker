using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application.Import;

/// <summary>
/// Eine Zeile aus einer Datei oder von der Börse, schon in der Form, in der gerechnet wird. Zeiten sind UTC;
/// Nummer und Wallet stehen erst beim Speichern fest.
/// </summary>
/// <param name="Ausgelassen">Warum die Zeile für den Bestand keine Rolle spielt; sie wird nie gespeichert.</param>
/// <param name="Vorbehalt">Warum eine Person sie ansehen soll, bevor sie gespeichert wird.</param>
public sealed record Fund(Handelszeile? Handel, Transaktionszeile? Bewegung, string? Ausgelassen = null, string? Vorbehalt = null)
{
    public DateTimeOffset Zeit => Handel?.Zeit ?? Bewegung!.Zeit;

    public static Fund Tausch(
        DateTimeOffset zeit, string von, decimal vonMenge, string nach, decimal nachMenge, IEnumerable<(string Coin, decimal Menge)> gebuehren,
        bool nachOhneGebuehr = false, string? vorbehalt = null)
    {
        decimal vonGebuehr = 0m, nachGebuehr = 0m, fremdGebuehr = 0m;
        string? fremd = null;
        foreach (var (coin, menge) in gebuehren.Where(g => g.Menge > 0m).GroupBy(g => g.Coin).Select(g => (g.Key, g.Sum(x => x.Menge))))
        {
            if (coin == von)
                vonGebuehr = menge;
            else if (coin == nach)
                nachGebuehr = menge;
            else if (fremd is null)
                (fremd, fremdGebuehr) = (coin, menge);
            else
                vorbehalt ??= "Die Gebühr verteilt sich auf mehrere fremde Coins; hier steht nur eine davon.";
        }
        return new Fund(new Handelszeile(0, zeit, "", von, vonMenge, vonGebuehr, nach, nachMenge + (nachOhneGebuehr ? nachGebuehr : 0m), nachGebuehr, fremd, fremdGebuehr), null, null, vorbehalt);
    }

    /// <param name="adresse">Wohin die Coins gingen; ohne Angabe bleibt alles, wie es ist.</param>
    public Fund An(string? adresse) => Bewegung is { } b && Leer(adresse) is { } a ? this with { Bewegung = b with { Adresse = a } } : this;

    /// <param name="netto">Bei einem Ausgang das, was beim Empfänger ankommt; die Gebühr kommt dazu.</param>
    public static Fund Ein(DateTimeOffset zeit, string coin, decimal netto, string? hash, string? kommentar, Einstufung? einstufung = null)
        => new(null, new Transaktionszeile(0, zeit, "", true, coin, netto, 0m, Leer(hash), null, Leer(kommentar), einstufung));

    public static Fund Aus(DateTimeOffset zeit, string coin, decimal netto, decimal gebuehr, string? hash, string? kommentar, Einstufung? einstufung = null)
        => new(null, new Transaktionszeile(0, zeit, "", false, coin, netto + gebuehr, gebuehr, Leer(hash), null, Leer(kommentar), einstufung));

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>Was eine Datei oder ein Abruf hergegeben hat.</summary>
/// <param name="Anbieter">Von wem sie stammt, z. B. „Binance“; <c>null</c> bei einer eigenen Vorlage.</param>
/// <param name="Art">Was darin steht, z. B. „Auszahlungen“.</param>
/// <param name="Rang">Je kleiner, desto genauer. Genauere Listen kommen zuerst, die übrigen werden damit abgeglichen.</param>
public sealed record Gelesen(string Name, string? Anbieter, string Art, int Rang, IReadOnlyList<Fund> Funde);

/// <summary>Die Datei lässt sich nicht verwenden; der Text sagt, was stattdessen geht.</summary>
public sealed class NichtLesbar(string text) : Exception(text);

/// <summary>Erkennt die Exporte der Börsen und Wallets und liest sie.</summary>
public interface IDateileser
{
    /// <exception cref="NichtLesbar"/>
    Gelesen Lies(string name, byte[] inhalt);
}
