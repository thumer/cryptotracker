using CryptoTracker.Domain;

namespace CryptoTracker.Application;

public enum Vorgangsart
{
    Kauf, Verkauf, Zahlung, Tausch, Umstellung, Transfer, Uebergabe, Zugang, LaufendeEinkunft, Unbelegt, Gebuehr, Geschenk, Verloren, Unbekannt, Fehltausch
}

/// <summary>Warum sich bei einem Abgang nicht wählen lässt, welche Coins gehen.</summary>
public enum OhneWahl
{
    /// <summary>Alles, was von diesem Coin im Wallet lag, ging weg.</summary>
    AllesWeg,
    /// <summary>Alles stammte aus einem einzigen Zugang.</summary>
    EinZugang,
    /// <summary>Von diesem Coin war im Wallet nichts erfasst.</summary>
    NichtsErfasst
}

/// <summary>Ein Vorgang für die Liste. Links steht, was weggeht, rechts, was ankommt.</summary>
/// <param name="WertEur">Bezahlt, erlöst oder Marktwert; <c>null</c>, wenn kein Kurs vorliegt oder keiner nötig ist.</param>
/// <param name="Topf">Woraus entnommen wurde, sonst wohin es kam; <c>null</c> bei beiden Töpfen.</param>
/// <param name="Steuerpflichtig">Nach § 27b oder als Spekulation zu versteuern oder als Verlust anzusetzen.</param>
/// <param name="Waehlbar">Es waren mehrere Posten da; welche davon gehen, lässt sich ändern.</param>
/// <param name="OhneWahl">Warum es bei einem Abgang nichts zu wählen gibt; <c>null</c>, wenn es etwas gibt oder nichts weggeht.</param>
/// <param name="Festgelegt">Die Person hat die Coins selbst gewählt oder bestätigt.</param>
/// <param name="Links">Zur Überweisung im Blockexplorer; zwei, wenn Abgang und Zugang verschiedene Nummern haben. Der Assistent bekommt sie nicht.</param>
/// <param name="Empfaenger">Die Adresse, an die die Coins gingen. Auch sie bekommt der Assistent nicht.</param>
/// <param name="Gegenwallet">Gesetzt, wenn sich das Wallet auf der anderen Seite nennen oder ändern lässt, weil es dafür keine Liste gibt.</param>
/// <param name="NurIntern">Statt einer Nummer aus der Blockchain steht nur eine interne Angabe der Börse da.</param>
public sealed record Vorgangszeile(
    string Id, DateTimeOffset Zeit, DateOnly Tag, Vorgangsart Art, string Person, string? NachPerson, string Walletname, string? NachWalletname,
    string? VonSymbol, decimal? VonMenge, string? NachSymbol, decimal? NachMenge, decimal? WertEur, Topf? Topf, bool Steuerpflichtig, decimal? Gewinn,
    string? Notiz, bool Waehlbar, OhneWahl? OhneWahl, bool Festgelegt,
    IReadOnlyList<Kettenlink> Links, bool NurIntern, Empfaenger? Empfaenger = null, GenanntesWallet? Gegenwallet = null);

/// <summary>Ein Wallet, das nur genannt ist, weil es davon keine Liste gibt.</summary>
/// <param name="Wallet"><c>null</c>, wenn noch keines genannt ist: Die Coins gelten als verloren, könnten aber an ein eigenes Wallet gegangen sein.</param>
/// <param name="Ziel">Dorthin ging es; sonst kam es von dort.</param>
/// <param name="Gegenueber">Das Wallet mit der Liste.</param>
public sealed record GenanntesWallet(string? Wallet, bool Ziel, string Gegenueber);

public static class Vorgangsliste
{
    /// <summary>Beim Einlesen in die alte Anwendung ging das „ä“ aus „Käufe“ verloren. Die Daten bleiben, wie sie sind; nur die Anzeige wird lesbar.</summary>
    internal static string? Lesbar(string? notiz) => notiz?.Replace("K\uFFFDufe", "Käufe", StringComparison.Ordinal);

    /// <summary>Alle Vorgänge, der neueste zuerst.</summary>
    public static IReadOnlyList<Vorgangszeile> Erstelle(Grundlage grundlage)
    {
        var namen = new Walletnamen(grundlage.Entscheidungen);
        var realisierungen = grundlage.Ergebnis.Realisierungen.ToLookup(r => r.VorgangId);
        var bewegungen = grundlage.Ergebnis.Bewegungen.ToLookup(b => b.VorgangId);
        return grundlage.Uebernahme.Vorgaenge
            .OrderByDescending(v => v.Zeit).ThenBy(v => v.Id, StringComparer.Ordinal)
            .Select(v => Zeile(v, grundlage, namen, realisierungen[v.Id].ToList(), bewegungen[v.Id].ToList()))
            .ToList();
    }

    public static Vorgangszeile? Finde(Grundlage grundlage, string id)
        => grundlage.Uebernahme.Vorgaenge.FirstOrDefault(v => v.Id == id) is { } v
            ? Zeile(v, grundlage, new Walletnamen(grundlage.Entscheidungen),
                grundlage.Ergebnis.Realisierungen.Where(r => r.VorgangId == id).ToList(),
                grundlage.Ergebnis.Bewegungen.Where(b => b.VorgangId == id).ToList())
            : null;

    private static Vorgangszeile Zeile(
        Vorgang vorgang, Grundlage grundlage, Walletnamen namen, List<Realisierung> realisierungen, List<Bewegung> bewegungen)
    {
        var toepfe = bewegungen
            .Where(b => b.Art != BewegungArt.Unbelegt || bewegungen.Count == 1)
            .Select(b => grundlage.Ergebnis.Entstanden[(b.VonPostenId ?? b.NachPostenId)!].Topf).Distinct().ToList();
        var pflichtig = realisierungen.Where(r => r.Behandlung != Behandlung.Steuerfrei).ToList();
        var zeile = new Vorgangszeile(
            vorgang.Id, vorgang.Zeit, Steuerregeln.Tag(vorgang.Zeit), Art(vorgang, namen), "", null, "", null, null, null, null, null, null,
            toepfe.Count == 1 ? toepfe[0] : null,
            pflichtig.Count > 0,
            pflichtig.Count == 0 || pflichtig.Any(r => r.Gewinn is null) ? null : Steuerregeln.AufCent(pflichtig.Sum(r => r.Gewinn!.Value)),
            Lesbar(vorgang.Notiz), Zuordnen.Waehlbar(grundlage, vorgang.Id), Zuordnen.WarumOhneWahl(grundlage, vorgang.Id), grundlage.Buch.Gueltig(vorgang.Id) is not null, [], false);

        Vorgangszeile In(string wallet) => zeile with { Person = namen.Person(wallet), Walletname = namen.Name(wallet) };

        return MitLinks(vorgang, vorgang switch
        {
            Kauf k => In(k.Wallet) with { NachSymbol = k.Symbol, NachMenge = k.Menge, WertEur = k.KostenEur },
            Verkauf v => In(v.Wallet) with
            {
                VonSymbol = v.Symbol, VonMenge = v.Menge, WertEur = v.ErloesEur
            },
            Tausch t => In(t.Wallet) with
            {
                VonSymbol = t.Symbol, VonMenge = t.Menge, NachSymbol = t.NachSymbol, NachMenge = t.NachMenge, WertEur = t.MarktwertEur
            },
            Transfer t => In(t.VonWallet) with
            {
                NachPerson = namen.Person(t.NachWallet), NachWalletname = namen.Name(t.NachWallet),
                VonSymbol = t.Symbol, VonMenge = t.Menge, NachSymbol = t.Symbol, NachMenge = t.NachMenge,
                Gegenwallet = !int.TryParse(t.Id.AsSpan(1), out var nr) || grundlage.Entscheidungen.Gegenwallet.GetValueOrDefault(nr) is not { } genannt ? null
                    : genannt == t.NachWallet ? new(genannt, true, t.VonWallet) : new(genannt, false, t.NachWallet)
            },
            Zugang z => In(z.Wallet) with
            {
                NachSymbol = z.Symbol, NachMenge = z.Menge, WertEur = z.WertEur
            },
            Abgang a => In(a.Wallet) with
            {
                // Nur was als eigene Zeile eingelesen oder eingetragen wurde, lässt sich verbinden.
                Gegenwallet = a.Art is AbgangArt.Verloren or AbgangArt.Unbekannt && a.Id.StartsWith('X') ? new(null, true, a.Wallet) : null,
                VonSymbol = a.Symbol, VonMenge = a.Menge
            },
            _ => throw new InvalidOperationException($"Unbekannter Vorgang {vorgang.GetType().Name}")
        });
    }

    internal static Vorgangsart Art(Vorgang vorgang, Walletnamen namen) => vorgang switch
    {
        Kauf => Vorgangsart.Kauf,
        Verkauf v => v.Zahlung ? Vorgangsart.Zahlung : Vorgangsart.Verkauf,
        Tausch t => t.Umstellung ? Vorgangsart.Umstellung : Vorgangsart.Tausch,
        Transfer t => namen.Person(t.VonWallet) == namen.Person(t.NachWallet) ? Vorgangsart.Transfer : Vorgangsart.Uebergabe,
        Zugang { Art: ZugangArt.OhneKosten } => Vorgangsart.Zugang,
        Zugang { Art: ZugangArt.LaufendeEinkunft } => Vorgangsart.LaufendeEinkunft,
        Zugang => Vorgangsart.Unbelegt,
        Abgang { Art: AbgangArt.Geschenk } => Vorgangsart.Geschenk,
        Abgang { Art: AbgangArt.Gebuehr } => Vorgangsart.Gebuehr,
        Abgang { Art: AbgangArt.Verloren } => Vorgangsart.Verloren,
        Abgang { Art: AbgangArt.Schwund } => Vorgangsart.Fehltausch,
        Abgang => Vorgangsart.Unbekannt,
        _ => throw new InvalidOperationException($"Unbekannter Vorgang {vorgang.GetType().Name}")
    };

    private static Vorgangszeile MitLinks(Vorgang vorgang, Vorgangszeile zeile)
    {
        var (_, links, empfaenger) = Blockexplorer.Fuer(vorgang);
        return zeile with
        {
            Links = links, Empfaenger = empfaenger,
            NurIntern = links.Count == 0 && (Blockexplorer.Intern(zeile.VonSymbol, vorgang.AbgangNummer) || Blockexplorer.Intern(zeile.NachSymbol, vorgang.ZugangNummer))
        };
    }
}
