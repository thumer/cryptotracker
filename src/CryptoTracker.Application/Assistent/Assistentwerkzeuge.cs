using CryptoTracker.Application.Import;
using CryptoTracker.Domain;

namespace CryptoTracker.Application.Assistent;

/// <param name="Schritt">Was die Person sieht, während nachgesehen wird.</param>
public sealed record Werkzeug(Werkzeugangebot Angebot, string Schritt, Func<Angaben, CancellationToken, Task<object>> Ausfuehren);

/// <summary>
/// Was das Sprachmodell nachsehen darf. Alles liest nur, und alle Zahlen hat der Fachkern gerechnet. Transaktionsnummern, Adressen
/// und Notizen sind nie dabei.
/// </summary>
public sealed class Assistentwerkzeuge(IGrundlagenquelle quelle, IKursquelle kurse, IImportablage ablage, Importdienst import, Finanzamt finanzamt, TimeProvider uhr)
{
    private const int HoechstensZeilen = 80;

    private const string Person = """ "person":{"type":"string","description":"Name wie in bestand_lesen"}""", Coin = """ "coin":{"type":"string","description":"Kürzel, z. B. BTC"}""",
        Wallet = """ "wallet":{"type":"string","description":"Name des Wallets wie in bestand_lesen"}""", Jahr = """ "jahr":{"type":"integer"}""";

    private static string Schema(string felder, string pflicht = "") => $$"""{"type":"object","properties":{{{felder}}},"required":[{{pflicht}}],"additionalProperties":false}""";

    public IReadOnlyList<Werkzeug> Alle() =>
    [
        new(new("bestand_lesen", "Heutiger Bestand je Person, Coin und Wallet, getrennt nach Altbestand und Neubestand, mit Wert, Kosten und Steuer bei einem Verkauf heute.", Schema(Person)),
            "sieht den Bestand an", BestandAsync),
        new(new("vorgaenge_suchen", $"Käufe, Verkäufe, Tausche, Transfers und andere Vorgänge, der neueste zuerst, höchstens {HoechstensZeilen}. „gefunden“ sagt, wie viele es insgesamt sind.",
                Schema($$"""{{Person}},{{Coin}},{{Wallet}},{{Jahr}},"art":{"type":"string","enum":[{{string.Join(',', Enum.GetNames<Vorgangsart>().Select(n => $"\"{n}\""))}}]},"von":{"type":"string","description":"JJJJ-MM-TT"},"bis":{"type":"string","description":"JJJJ-MM-TT"},"nur_steuerpflichtig":{"type":"boolean"}""")),
            "sucht Vorgänge", (a, _) => Fertig(Vorgaenge(a))),
        new(new("vorgang_ansehen", "Ein Vorgang mit der Herkunft seiner Coins und den Teilen, die weggingen.", Schema(""" "id":{"type":"string","description":"z. B. X34"}""", "\"id\"")),
            "verfolgt die Herkunft", (a, _) => Fertig(Vorgang(a))),
        new(new("steuerjahre_lesen", "Alle Steuerjahre mit Kennzahlen des Formulars E 1kv, Einschätzung und ob sie festgeschrieben sind. Mit person und jahr zusätzlich alle Veräußerungen und Hinweise dieses Jahres.", Schema($"{Person},{Jahr}")),
            "liest die Steuerjahre", (a, _) => Fertig(Steuerjahre(a))),
        new(new("zu_klaeren_lesen", "Was in den Daten unklar ist: nicht eingeordnete Bewegungen, Coins ohne Beleg, fehlende Kurse. Von der Person selbst festgehaltene Punkte stehen nur auf der Seite „Zu klären“; hier kommt ihre Anzahl.", Schema("")),
            "sieht nach, was offen ist", KlaerungAsync),
        new(new("auffaelligkeiten_suchen", "Prüft alle Vorgänge mit festen Regeln: mögliche Doppelte, ungewöhnliche Kurse, Abgänge ohne Bestand, fehlende Werte. Ein Fund ist ein Verdacht.", Schema($"{Person},{Jahr}")),
            "prüft auf Auffälligkeiten", (a, _) => Fertig(Auffaellig(a))),
        new(new("zeitraeume_lesen", "Welche Zeiträume je Wallet laut Angabe vollständig eingelesen sind und wo etwas fehlt oder unklar ist.", Schema(Person)),
            "sieht die eingelesenen Zeiträume an", (a, _) => Fertig(Zeitraeume(a))),
        new(new("verkauf_rechnen", "Rechnet einen Verkauf durch, ohne ihn zu buchen: welche Coins gingen, Gewinn und Steuer. Ohne kurs gilt der heutige. Altbestand ist gesperrt, außer die Person fragt ausdrücklich danach.",
                Schema($$"""{{Person}},{{Wallet}},{{Coin}},"menge":{"type":"number"},"kurs":{"type":"number","description":"Euro je Coin"},"mit_altbestand":{"type":"boolean"}""", "\"person\",\"wallet\",\"coin\",\"menge\"")),
            "rechnet einen Verkauf durch", VerkaufAsync)
    ];

    private static Task<object> Fertig(object ergebnis) => Task.FromResult(ergebnis);

    private static bool Passt(string? gesucht, string? wert) => gesucht is null || string.Equals(gesucht, wert, StringComparison.OrdinalIgnoreCase);

    private async Task<object> BestandAsync(Angaben a, CancellationToken abbruch)
    {
        var bestand = Bestandsauskunft.Erstelle(quelle.Lade(), await kurse.LadeAsync(abbruch));
        return new
        {
            kursstand = bestand.Kursstand,
            personen = bestand.Personen.Where(p => Passt(a.Text("person"), p.Person)).Select(p => new
            {
                p.Person, wertEuro = p.Wert, p.Altbestand, p.Neubestand,
                coins = p.Coins.Select(c => new { c.Symbol, c.Menge, kursEuro = c.Kurs, wertEuro = c.Wert, plaetze = c.Plaetze.Select(x => new { wallet = x.Walletname, x.Topf, x.Menge, x.Kosten, eingesetzt = x.Einstand, x.Wert, steuerBeiVerkauf = x.Steuer }) })
            })
        };
    }

    private object Vorgaenge(Angaben a)
    {
        var (von, bis) = (a.Tag("von"), a.Tag("bis"));
        var treffer = Vorgangsliste.Erstelle(quelle.Lade()).Where(z =>
            (Passt(a.Text("person"), z.Person) || Passt(a.Text("person"), z.NachPerson)) && (Passt(a.Text("wallet"), z.Walletname) || Passt(a.Text("wallet"), z.NachWalletname))
            && (Passt(a.Text("coin"), z.VonSymbol) || Passt(a.Text("coin"), z.NachSymbol)) && Passt(a.Text("art"), z.Art.ToString())
            && (a.Zahl("jahr") is not { } jahr || z.Tag.Year == jahr) && (von is null || z.Tag >= von) && (bis is null || z.Tag <= bis) && (!a.Ja("nur_steuerpflichtig") || z.Steuerpflichtig)).ToList();
        return new { gefunden = treffer.Count, vorgaenge = treffer.Take(HoechstensZeilen).Select(Kurz) };
    }

    /// <summary>Ohne die Notiz: Darin kann alles stehen, was die Börse oder die Person dazugeschrieben hat. Auch ohne die Links, denn sie enthalten die Transaktionsnummer.</summary>
    private static object Kurz(Vorgangszeile z) => new
    {
        z.Id, z.Tag, z.Art, z.Person, wallet = z.Walletname, z.NachPerson, nachWallet = z.NachWalletname, z.VonSymbol, z.VonMenge, z.NachSymbol, z.NachMenge,
        wertEuro = z.WertEur, z.Topf, z.Steuerpflichtig, z.Gewinn, coinsSelbstGewaehlt = z.Festgelegt
    };

    private object Vorgang(Angaben a)
        => a.Text("id") is { } id && Herkunftsauskunft.ZumVorgang(quelle.Lade(), id) is { } h
            ? new
            {
                vorgang = h.Vorgang is { } v ? Kurz(v) : null, eingesetztEuro = h.Einstand, herkunft = h.Saetze,
                teile = h.Teile.Select(t => new { t.Topf, t.Angeschafft, t.Menge, t.Erloes, t.Kosten, t.Gewinn, t.Behandlung })
            }
            : new { fehler = "Diesen Vorgang gibt es nicht." };

    private object Steuerjahre(Angaben a)
    {
        var (person, jahr) = (a.Text("person"), a.Zahl("jahr"));
        var zeilen = finanzamt.Jahre().Where(j => Passt(person, j.Person) && (jahr is null || j.Jahr == jahr)).ToList();
        var einzeln = person is not null && jahr is { } && zeilen.Count == 1 ? finanzamt.Zeige(zeilen[0].Person, zeilen[0].Jahr) : null;
        return new
        {
            jahre = zeilen.Select(j => new { j.Person, j.Jahr, laeuftNoch = j.Laeuft, j.Bedarf, j.Ergebnis, steuerOhneAbzug = j.Ergebnis.OffeneSteuer, j.Veraeusserungen, j.Festgeschrieben, datenSeitherGeaendert = j.WeichtAb, alsVerjaehrtVermerkt = j.Verjaehrt }),
            einzelheiten = einzeln is null ? null : new
            {
                einschaetzung = einzeln.Nachweis.Einschaetzung.Saetze, offen = einzeln.Nachweis.Offen, hinweise = einzeln.Nachweis.Hinweise, einzeln.Abweichung,
                veraeusserungen = einzeln.Nachweis.Veraeusserungen.Take(HoechstensZeilen).Select(v => new
                {
                    id = v.VorgangId, v.Tag, v.Art, wallet = v.Walletname, v.Symbol, v.Menge, v.NachSymbol, v.Erloes, v.Kosten, v.Gewinn,
                    teile = v.Teile.Select(t => new { t.Topf, t.Angeschafft, t.Menge, t.Gewinn, t.Behandlung, t.Kennzahl })
                })
            }
        };
    }

    private async Task<object> KlaerungAsync(Angaben a, CancellationToken abbruch)
    {
        var k = Klaerung.Erstelle(quelle.Lade(), await kurse.LadeAsync(abbruch), ablage.Importbuch(), ablage.Zeilen());
        object Punkt(Klaerpunkt p) => new { p.Art, id = p.VorgangId, p.Tag, p.Person, wallet = p.Walletname, p.Symbol, p.Menge, betroffenEuro = p.Betroffen, p.Eingang };
        return new { offen = k.Offen.Take(HoechstensZeilen).Select(Punkt),
            // „Rest“ liegt laut Rechnung in einem Wallet ohne Liste, bei „Fehlt“ ging mehr weg, als da war.
            offeneWege = k.OffeneWege.Take(HoechstensZeilen).Select(w => new { w.Art, id = w.VorgangId, w.Tag, w.Person, wallet = w.Walletname, w.Symbol, w.Menge, wertEuro = w.Wert }), ohneFolgen = k.Erledigt.Count, k.FehlendeKurse,
            // Frei geschriebener Text einer Person geht nicht an das Modell; es erfährt nur, dass es ihn gibt.
            festgehaltenePunkteAufDerSeite = k.Notizen.Count };
    }

    private object Auffaellig(Angaben a)
    {
        var funde = Plausibilitaet.Pruefe(Vorgangsliste.Erstelle(quelle.Lade())).Where(f => Passt(a.Text("person"), f.Person) && (a.Zahl("jahr") is not { } jahr || f.Tag.Year == jahr)).ToList();
        return new { gefunden = funde.GroupBy(f => f.Art).ToDictionary(g => g.Key.ToString(), g => g.Count()), funde = funde.Take(HoechstensZeilen) };
    }

    private object Zeitraeume(Angaben a) => new
    {
        wallets = import.Abdeckung().Wallets.Where(w => Passt(a.Text("person"), w.Person))
            .Select(w => new { wallet = w.Anzeige, w.Person, ersterEintrag = w.Beginn, nichtsEinzulesen = w.OhneListe, w.Vollstaendig, unklarOderFehlt = w.Luecken })
    };

    private async Task<object> VerkaufAsync(Angaben a, CancellationToken abbruch)
    {
        var grundlage = quelle.Lade();
        var namen = new Walletnamen(grundlage.Entscheidungen);
        var wallet = grundlage.Entscheidungen.Wallets.FirstOrDefault(w => Passt(a.Text("person") ?? "", w.Person) && Passt(a.Text("wallet") ?? "", namen.Name(w.Name)));
        var coin = a.Text("coin") is { } text ? Kuerzel.Lies(text, ablage.Zeilen()) : null;
        if (wallet is null || coin is null || a.Dezimal("menge") is not { } menge)
            return new { fehler = "Person, Wallet, Coin und Menge müssen so angegeben sein wie in bestand_lesen." };
        if ((a.Dezimal("kurs") ?? (await kurse.LadeAsync(abbruch)).Fuer(coin)) is not { } kurs)
            return new { fehler = "Für diesen Coin gibt es gerade keinen Kurs. Frag nach dem Kurs." };
        var (plan, fehler) = Planen.Berechne(grundlage, new Planauftrag(wallet.Name, coin, menge, kurs, a.Ja("mit_altbestand")), uhr.GetUtcNow());
        return plan is null
            ? new { fehler }
            : new
            {
                plan.Person, wallet = plan.Walletname, coin, menge, kurs, plan.Frei, gesperrterAltbestand = plan.Gesperrt, plan.Fehlmenge, plan.Erloes, plan.Kosten, plan.Gewinn, plan.Steuer,
                plan.Jahr, ergebnisImJahrBisher = plan.ImJahrBisher, plan.ZusaetzlicheSteuer, plan.Bleibt,
                teile = plan.Teile.Select(t => new { t.Topf, t.Angeschafft, t.Menge, t.Kosten, t.Gewinn, t.Behandlung })
            };
    }
}
