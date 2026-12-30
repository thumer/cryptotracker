using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <summary>Eine Station der verkauften Coins: Kauf, Transfer oder Tausch.</summary>
public sealed record Herkunftsschritt(string VorgangId, DateOnly Tag, BewegungArt Art, string Walletname, string Symbol, decimal Menge);

/// <summary>Der Weg eines Teils vom ersten Kauf bis unmittelbar vor der Veräußerung.</summary>
/// <param name="Menge">So viel davon wurde veräußert.</param>
/// <param name="Einstand">Ursprünglich dafür eingesetzte Euro.</param>
public sealed record Herkunftsfaden(IReadOnlyList<Herkunftsschritt> Schritte, decimal Menge, decimal Einstand);

/// <param name="Kennzahl">Des Formulars E 1kv; <c>null</c>, wenn der Teil dort nicht hingehört.</param>
public sealed record Nachweisteil(
    Topf Topf, DateOnly Angeschafft, decimal Menge, decimal? Erloes, decimal? Kosten, decimal? Gewinn, Behandlung Behandlung, int? Kennzahl);

/// <summary>Ein Verkauf, eine Zahlung oder ein Tausch von Altbestand.</summary>
/// <param name="NachSymbol">Nur bei einem Tausch.</param>
/// <param name="Festlegung">Die eigene Wahl der Coins; <c>null</c> bei der Standardregel.</param>
public sealed record Veraeusserung(
    string VorgangId, DateOnly Tag, RealisierungArt Art, string Walletname, string Symbol, decimal Menge, string? NachSymbol,
    decimal? Erloes, decimal? Kosten, decimal? Gewinn, IReadOnlyList<Nachweisteil> Teile, IReadOnlyList<Herkunftsfaden> Herkunft,
    Zuordnungseintrag? Festlegung, string? Notiz);

/// <param name="KostenEnde">Steuerliche Anschaffungskosten am Jahresende; <c>null</c>, wenn ein Kurs fehlt.</param>
public sealed record Bestandszeile(string Symbol, string Walletname, Topf Topf, decimal Anfang, decimal Ende, decimal? KostenEnde);

public sealed record Kursangabe(string Symbol, DateOnly Tag, decimal Euro);

/// <summary>Eine eigene Wahl, die sich auf das Jahr oder auf die darin veräußerten Coins auswirkt.</summary>
public sealed record Festlegung(string VorgangId, DateOnly Tag, Vorgangsart Art, string Symbol, decimal Menge, DateTimeOffset Festgelegt, bool AltbestandFreigegeben, string? Begruendung);

public enum Erklaerungsbedarf { Nichts, Kleinbetrag, NurVerlust, Unklar, Erklaeren }

/// <param name="Bedarf">Was nach den erfassten Kryptos für dieses Jahr zu tun ist.</param>
/// <param name="Saetze">Dasselbe in Worten, mit dem, was die Anwendung nicht wissen kann.</param>
public sealed record Einschaetzung(Erklaerungsbedarf Bedarf, IReadOnlyList<string> Saetze);

/// <summary>Alles, was das Finanzamt zu einer Person und einem Jahr auf Verlangen bekommt. Excel, PDF und Oberfläche zeigen dasselbe.</summary>
/// <param name="Offen">Das ist unsicher oder fehlt noch; steht auch im Nachweis.</param>
/// <param name="Hinweise">Wie gerechnet und was eingestuft wurde.</param>
public sealed record Nachweis(
    string Person, int Jahr, bool Beispiel, Jahresergebnis Ergebnis, Einschaetzung Einschaetzung,
    IReadOnlyList<Veraeusserung> Veraeusserungen, IReadOnlyList<LaufendeEinkunft> Laufend, IReadOnlyList<Bestandszeile> Bestand,
    IReadOnlyList<Vorgangszeile> Vorgaenge, IReadOnlyList<Festlegung> Festlegungen, IReadOnlyList<Kursangabe> Kurse,
    IReadOnlyList<string> Offen, IReadOnlyList<string> Hinweise, string Pruefsumme)
{
    /// <summary>Kapitaleinkünfte sind erst darüber zu erklären, alle zusammen (Erläuterungen zum Formular E 1kv).</summary>
    public const decimal FreigrenzeKapital = 22m;

    /// <summary>Spekulationsgeschäfte bleiben bis dahin steuerfrei (§ 31 Abs. 3 EStG).</summary>
    public const decimal FreigrenzeSpekulation = 440m;

    /// <summary>Davor gab es für Kryptowährungen weder den besonderen Steuersatz noch eigene Kennzahlen.</summary>
    public bool MitKennzahlen => HatKennzahlen(Jahr);

    public static bool HatKennzahlen(int jahr) => jahr >= Steuerregeln.ErsterTagKryptobesteuerung.Year;

    public static Nachweis Erstelle(Grundlage grundlage, string person, int jahr)
    {
        var namen = new Walletnamen(grundlage.Entscheidungen);
        var ergebnis = grundlage.Ergebnis;
        var vorgaenge = grundlage.Uebernahme.Vorgaenge.ToDictionary(v => v.Id);
        var jahresergebnis = Jahresergebnis.Berechne(ergebnis, person, jahr);
        var veraeusserungen = ergebnis.Realisierungen.Where(r => r.Person == person && r.Tag.Year == jahr)
            .GroupBy(r => r.VorgangId).Select(g => AusRealisierung(grundlage, namen, vorgaenge[g.Key], g.ToList()))
            .OrderBy(v => v.Tag).ThenBy(v => v.VorgangId, StringComparer.Ordinal).ToList();
        var laufend = ergebnis.LaufendeEinkuenfte.Where(l => l.Person == person && l.Tag.Year == jahr).OrderBy(l => l.Tag).ToList();
        var imJahr = Vorgangsliste.Erstelle(grundlage).Where(z => z.Tag.Year == jahr && (z.Person == person || z.NachPerson == person)).Reverse().ToList();
        var beteiligt = veraeusserungen.SelectMany(v => v.Herkunft).SelectMany(f => f.Schritte).Select(s => s.VorgangId)
            .Concat(imJahr.Select(z => z.Id)).ToHashSet();

        return new Nachweis(
            person, jahr, grundlage.Beispiel, jahresergebnis, Schaetze(jahresergebnis, veraeusserungen, laufend), veraeusserungen, laufend,
            Bestaende(grundlage, namen, person, jahr), imJahr, SammleFestlegungen(grundlage, beteiligt), SammleKurse(grundlage, vorgaenge, beteiligt),
            Offenes(grundlage, namen, person, jahr, veraeusserungen, jahresergebnis),
            Erklaere(grundlage, person, jahr, veraeusserungen, imJahr), Jahressperre.Pruefsumme(grundlage, person, jahr));
    }

    private static Veraeusserung AusRealisierung(Grundlage grundlage, Walletnamen namen, Vorgang vorgang, List<Realisierung> teile)
    {
        var weg = Weg.ZumVorgang(grundlage.Ergebnis, vorgang.Id);
        var bloecke = weg.Bloecke.ToDictionary(b => b.PostenId);
        var gemeint = teile.Select(r => r.PostenId).ToHashSet();
        // Beim Tausch endet der Faden im neuen Coin; der Nachweis zeigt den Weg des alten bis dorthin.
        var faeden = weg.Faeden
            .Select(f => (Schritte: vorgang is Tausch ? f.Schritte.SkipLast(1).ToList() : f.Schritte, f.Einstand))
            .Where(f => f.Schritte.Count > 0 && gemeint.Contains(f.Schritte[^1].PostenId))
            .Select(f => new Herkunftsfaden(
                f.Schritte.Select(s => (Schritt: s, Block: bloecke[s.PostenId])).Select(x => new Herkunftsschritt(
                    x.Block.VorgangId, Steuerregeln.Tag(x.Block.Zeit), x.Block.Art, namen.Name(x.Block.Wallet), x.Block.Symbol, x.Schritt.Menge)).ToList(),
                f.Schritte[^1].Menge, Steuerregeln.AufCent(f.Einstand)))
            .OrderBy(f => f.Schritte[0].Tag).ToList();
        var r0 = teile[0];
        return new Veraeusserung(
            vorgang.Id, r0.Tag, r0.Art, namen.Name(r0.Wallet), r0.Symbol, teile.Sum(r => r.Menge), (vorgang as Tausch)?.NachSymbol,
            Summe(teile, r => r.Erloes), Summe(teile, r => r.Anschaffungskosten), Summe(teile, r => r.Gewinn),
            teile.Select(r => new Nachweisteil(r.Topf, r.Angeschafft, r.Menge, r.Erloes, r.Anschaffungskosten, r.Gewinn, r.Behandlung, Kennzahl(r))).ToList(),
            faeden, grundlage.Buch.Gueltig(vorgang.Id), vorgang.Notiz);
    }

    private static decimal? Summe(List<Realisierung> teile, Func<Realisierung, decimal?> wert)
        => teile.Any(r => wert(r) is null) ? null : teile.Sum(r => wert(r)!.Value);

    private static int? Kennzahl(Realisierung r) => r switch
    {
        { Behandlung: not Behandlung.Kryptoeinkunft } or { Gewinn: null or 0m } => null,
        { Gewinn: > 0m } => r.KestAbgezogen ? 173 : 174,
        _ => r.KestAbgezogen ? 175 : 176
    };

    private static List<Bestandszeile> Bestaende(Grundlage grundlage, Walletnamen namen, string person, int jahr)
    {
        ILookup<(string Symbol, string Wallet, Topf Topf), Posten> Am(DateOnly tag) => Bestandsrechner.Berechne(
                grundlage.Entscheidungen.Wallets, grundlage.Uebernahme.Vorgaenge.Where(v => Steuerregeln.Tag(v.Zeit) <= tag), grundlage.Buch.Zuordnungen())
            .Bestand.Where(p => namen.Person(p.Wallet) == person).ToLookup(p => (p.Symbol, p.Wallet, p.Topf));
        var (anfang, ende) = (Am(new DateOnly(jahr - 1, 12, 31)), Am(new DateOnly(jahr, 12, 31)));
        return anfang.Select(g => g.Key).Union(ende.Select(g => g.Key))
            .Select(k => new Bestandszeile(
                k.Symbol, namen.Name(k.Wallet), k.Topf, anfang[k].Sum(p => p.Menge), ende[k].Sum(p => p.Menge),
                ende[k].Any(p => p.Anschaffungskosten is null) ? null : Steuerregeln.AufCent(ende[k].Sum(p => p.Anschaffungskosten!.Value))))
            .OrderBy(z => z.Symbol, StringComparer.Ordinal).ThenBy(z => z.Walletname, StringComparer.Ordinal).ThenBy(z => z.Topf)
            .ToList();
    }

    private static List<Festlegung> SammleFestlegungen(Grundlage grundlage, HashSet<string> beteiligt)
        => beteiligt.Select(grundlage.Buch.Gueltig).OfType<Zuordnungseintrag>()
            .Select(e => (Eintrag: e, Zeile: Vorgangsliste.Finde(grundlage, e.VorgangId)))
            .Where(x => x.Zeile is not null)
            .Select(x => new Festlegung(
                x.Eintrag.VorgangId, x.Zeile!.Tag, x.Zeile.Art, x.Zeile.VonSymbol!, x.Eintrag.Teile!.Sum(t => t.Menge), x.Eintrag.Zeit,
                x.Eintrag.AltbestandFreigegeben, x.Eintrag.Begruendung))
            .OrderBy(f => f.Tag).ThenBy(f => f.VorgangId, StringComparer.Ordinal).ToList();

    /// <summary>Nur Kurse, die einen Betrag bestimmt haben: Marktwert eines Tauschs, Wert einer Zahlung oder eines Zuflusses.</summary>
    private static List<Kursangabe> SammleKurse(Grundlage grundlage, Dictionary<string, Vorgang> vorgaenge, HashSet<string> beteiligt)
        => beteiligt.Select(id => vorgaenge[id]).SelectMany(v => v switch
            {
                Tausch { MarktwertEur: not null } t => new[] { (t.Symbol, t.Zeit), (Symbol: t.NachSymbol, t.Zeit) },
                Verkauf { Zahlung: true } z => [(z.Symbol, z.Zeit)],
                Zugang { Art: ZugangArt.LaufendeEinkunft } z => [(z.Symbol, z.Zeit)],
                _ => []
            })
            .Select(x => (x.Symbol, Tag: Steuerregeln.Tag(x.Zeit))).Distinct()
            .Where(grundlage.GenutzteKurse.ContainsKey)
            .Select(k => new Kursangabe(k.Symbol, k.Tag, grundlage.GenutzteKurse[k]))
            .OrderBy(k => k.Tag).ThenBy(k => k.Symbol, StringComparer.Ordinal).ToList();

    private static Einschaetzung Schaetze(Jahresergebnis j, List<Veraeusserung> veraeusserungen, List<LaufendeEinkunft> laufend)
    {
        var saetze = new List<string>();
        var bedarf = Erklaerungsbedarf.Nichts;
        void Mindestens(Erklaerungsbedarf b) => bedarf = b > bedarf ? b : bedarf;

        if (!j.Vollstaendig)
        {
            Mindestens(Erklaerungsbedarf.Unklar);
            saetze.Add("Ob etwas zu erklären ist, steht noch nicht fest, weil Tageskurse fehlen. Alle Beträge sind vorläufig.");
        }

        var (einkuenfte, verluste) = (j.Kz171 + j.Kz172 + j.Kz173 + j.Kz174, j.Kz175 + j.Kz176);
        if (j.Kz172 + j.Kz174 > 0m && einkuenfte > FreigrenzeKapital)
        {
            Mindestens(Erklaerungsbedarf.Erklaeren);
            saetze.Add($"Die Kennzahlen gehören in das Formular E\u00a01kv, die Beilage zur Einkommensteuererklärung E\u00a01 für {j.Jahr}.");
        }
        else if (einkuenfte > 0m && einkuenfte <= FreigrenzeKapital)
        {
            Mindestens(Erklaerungsbedarf.Kleinbetrag);
            saetze.Add("Kapitaleinkünfte sind erst über 22 € einzutragen. Diese Grenze gilt für alle zusammen, also auch mit Zinsen und Dividenden, die hier nicht erfasst sind.");
        }
        else if (einkuenfte > 0m)
            saetze.Add("Von den Gewinnen wurde die Kapitalertragsteuer schon abgezogen.");

        if (j.Kz171 + j.Kz173 + j.Kz175 > 0m)
            saetze.Add("Bei Einkünften mit Steuerabzug gehört die einbehaltene Steuer in die Kennzahl 899. Der Betrag steht in der Bestätigung der Börse.");
        if (verluste > 0m)
        {
            if (einkuenfte == 0m)
                Mindestens(Erklaerungsbedarf.NurVerlust);
            saetze.Add("Verluste lassen sich nur mit Kapitaleinkünften desselben Jahres ausgleichen, etwa mit Kursgewinnen oder Dividenden, aber nicht mit Sparzinsen. In spätere Jahre mitnehmen lassen sie sich nicht.");
        }

        if (j.Spekulation > FreigrenzeSpekulation)
        {
            Mindestens(Erklaerungsbedarf.Erklaeren);
            saetze.Add("Der Gewinn aus Verkäufen innerhalb eines Jahres liegt über der Freigrenze von 440 €. Er gehört als Spekulationsgeschäft in das Formular E\u00a01 und wird mit dem normalen Tarif besteuert.");
        }
        else if (j.Spekulation > 0m)
        {
            Mindestens(Erklaerungsbedarf.Kleinbetrag);
            saetze.Add("Gewinne aus Verkäufen innerhalb eines Jahres sind bis 440 € im Jahr steuerfrei. Die Grenze gilt für alle Spekulationsgeschäfte zusammen.");
        }
        else if (j.Spekulation < 0m)
            saetze.Add("Ein Verlust aus Verkäufen innerhalb eines Jahres lässt sich mit nichts anderem ausgleichen.");

        if (bedarf == Erklaerungsbedarf.Nichts && saetze.Count == 0)
            saetze.Add(veraeusserungen.Count + laufend.Count == 0
                ? "In diesem Jahr wurde nichts verkauft und nichts bezahlt, und es gab keine laufenden Einkünfte."
                : "Was in diesem Jahr wegging, war nicht steuerpflichtig.");
        return new Einschaetzung(bedarf, saetze);
    }

    private static List<string> Offenes(
        Grundlage grundlage, Walletnamen namen, string person, int jahr, List<Veraeusserung> veraeusserungen, Jahresergebnis j)
    {
        var saetze = new List<string>();
        if (!j.Vollstaendig)
            saetze.Add($"Bei {Anzahl(veraeusserungen.Count(v => v.Teile.Any(t => t.Behandlung != Behandlung.Steuerfrei && t.Gewinn is null)), "einem Vorgang", "Vorgängen")} fehlt ein Tageskurs. Das Ergebnis ist deshalb unvollständig.");

        var anfaenge = veraeusserungen.SelectMany(v => v.Herkunft).Select(f => f.Schritte[0]).ToList();
        var ohneBeleg = anfaenge.Where(s => s.Art == BewegungArt.Unbelegt).Select(s => s.VorgangId).Distinct().Count();
        if (ohneBeleg > 0)
            saetze.Add($"Bei {Anzahl(ohneBeleg, "einem Zugang", "Zugängen")} der veräußerten Coins fehlt der Beleg. Dafür sind Anschaffungskosten von null angesetzt.");

        var hinweise = grundlage.Ergebnis.Hinweise.Where(h => Steuerregeln.Tag(h.Zeit).Year == jahr && namen.Person(h.Wallet) == person).ToList();
        int Zaehle(HinweisCode code) => hinweise.Where(h => h.Code == code).Select(h => h.VorgangId).Distinct().Count();
        if (Zaehle(HinweisCode.ZuordnungPasstNicht) is > 0 and var unpassend)
            saetze.Add($"{Anzahl(unpassend, "Eine eigene Festlegung passt", "eigene Festlegungen passen")} nicht mehr zum Bestand. Die Standardregel hat ergänzt.");
        if (Zaehle(HinweisCode.VerbleibUnbekannt) is > 0 and var verschwunden)
            saetze.Add($"Bei {Anzahl(verschwunden, "einem Abgang", "Abgängen")} ist der Verbleib nicht belegt. Es ist kein Verlust angesetzt.");
        var altVerkauft = veraeusserungen.Where(v => v.Art == RealisierungArt.Verkauf).Select(v => v.VorgangId).ToHashSet();
        if (hinweise.Count(h => h.Code == HinweisCode.AltbestandVerwendet && altVerkauft.Contains(h.VorgangId)) is > 0 and var alt)
            saetze.Add($"Bei {Anzahl(alt, "einem Verkauf", "Verkäufen")} hat der Neubestand nicht gereicht. Der Rest kam ohne ausdrückliche Festlegung aus dem Altbestand.");
        var ohneEinstufung = grundlage.Uebernahme.Klaerfaelle.Count(k => Steuerregeln.Tag(k.Zeile.Zeit).Year == jahr && namen.Person(k.Zeile.Wallet) == person);
        if (ohneEinstufung > 0)
            saetze.Add($"{Anzahl(ohneEinstufung, "Eine Bewegung ist", "Bewegungen sind")} noch nicht eingeordnet.");
        return saetze;
    }

    private static List<string> Erklaere(
        Grundlage grundlage, string person, int jahr, List<Veraeusserung> veraeusserungen, List<Vorgangszeile> imJahr)
    {
        var saetze = new List<string>();
        if (jahr >= Steuerregeln.ErsterTagNeubestand.Year)
        {
            saetze.Add("Altbestand sind Coins, die bis 28.02.2021 angeschafft wurden, Neubestand alle späteren. Lässt sich das Kaufdatum nicht belegen, gelten sie als Neubestand.");
            saetze.Add("Ohne eigene Festlegung gehen zuerst Coins aus dem Neubestand weg, darin die ältesten.");
        }
        else
            saetze.Add("Ohne eigene Festlegung gehen die ältesten Coins zuerst weg.");
        if (jahr <= Steuerregeln.ErsterTagKryptobesteuerung.Year)
            saetze.Add((jahr == Steuerregeln.ErsterTagKryptobesteuerung.Year ? "Bis 28.02.2022 galt: " : "")
                       + "Ein Verkauf oder Tausch ist nur steuerpflichtig, wenn zwischen Anschaffung und Verkauf höchstens ein Jahr liegt (§ 31 EStG).");
        if (jahr >= Steuerregeln.ErsterTagKryptobesteuerung.Year)
        {
            saetze.Add("Der Tausch in einen anderen Coin löst im Neubestand seit 01.03.2022 keine Steuer aus; die Anschaffungskosten gehen auf den neuen Coin über (§ 27b EStG). Der Tausch von Altbestand gilt als Verkauf und Neukauf zum Marktwert.");
            saetze.Add("Altbestand ist steuerfrei, wenn er länger als ein Jahr gehalten wurde (§ 31 EStG).");
        }
        saetze.Add(jahr >= Steuerregeln.ErsterTagDurchschnittspreis.Year
            ? "Im Neubestand gilt je Coin und Wallet der gleitende Durchschnittspreis (§ 2 Kryptowährungsverordnung)."
            : "Es zählen die Anschaffungskosten jedes einzelnen Kaufs.");
        if (veraeusserungen.Any(v => v.Art == RealisierungArt.Zahlung))
            saetze.Add("Mit Coins zu bezahlen gilt als Verkauf zum Kurs dieses Tages.");

        var pfad = veraeusserungen.SelectMany(v => v.Herkunft).SelectMany(f => f.Schritte).Select(s => s.VorgangId).ToHashSet();
        // Ein Fehltausch steht nur da, wenn Coins davon veräußert wurden oder er in dieses Jahr fällt.
        var fehltausch = grundlage.Uebernahme.Vorgaenge.OfType<Abgang>().Where(a => a.Art == AbgangArt.Schwund).ToList();
        foreach (var a in fehltausch.Where(a => Steuerregeln.Tag(a.Zeit).Year == jahr && imJahr.Any(z => z.Id == a.Id)
                     || veraeusserungen.Any(v => v.Symbol == a.Symbol && v.Tag >= Steuerregeln.Tag(a.Zeit))
                        && Jahressperre.Personen(grundlage, a).Contains(person)))
            saetze.Add($"{a.Symbol}: Ein Hin- und Rücktausch bis {Steuerregeln.Tag(a.Zeit):dd.MM.yyyy} ist als technischer Fehltausch eingestuft. Kaufdatum und Kosten der Coins blieben deshalb gleich; nur die dabei verlorene Menge ist abgezogen.");
        foreach (var u in grundlage.Ergebnis.Uebergaben.Where(u => (u.VonPerson == person || u.AnPerson == person) && (u.Tag.Year == jahr || pfad.Contains(u.VorgangId))))
            saetze.Add($"Am {u.Tag:dd.MM.yyyy} gingen {u.Menge.ToString("#,0.########", Deutsch)} {u.Symbol} ({u.Topf}) unentgeltlich von {u.VonPerson} an {u.AnPerson}. "
                       + (u.Treuhand ? $"Sie gehörten {u.AnPerson} schon vorher und lagen nur im fremden Wallet." : "Kaufdatum und Kosten gingen mit."));
        return saetze;
    }

    private static readonly System.Globalization.CultureInfo Deutsch = System.Globalization.CultureInfo.GetCultureInfo("de-DE");

    private static string Anzahl(int n, string eins, string viele) => n == 1 ? eins : $"{n} {viele}";
}
