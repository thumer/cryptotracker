using CryptoTracker.Application;
using CryptoTracker.Domain;
using QuestPDF;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using static CryptoTracker.Infrastructure.Schreibweise;

namespace CryptoTracker.Infrastructure;

/// <summary>Der Nachweis zum Lesen und Ausdrucken: Ergebnis, jeder Verkauf mit dem Weg seiner Coins, Bestände und Rechenweise.</summary>
internal static class PdfNachweis
{
    private const string Tinte = "#1F2933", Leise = "#5B6470", Linie = "#D5DBE1", Akzent = "#1B6B58", Flaeche = "#F1F6F4", Warnung = "#8A4B08";

    // Die Community-Lizenz deckt den privaten Gebrauch dieses offenen Projekts.
    static PdfNachweis() => Settings.License = LicenseType.Community;

    internal static byte[] Schreibe(Nachweis n, Nachweisstand stand) => Document.Create(d => d.Page(seite =>
        {
            seite.Size(PageSizes.A4);
            seite.MarginHorizontal(2f, Unit.Centimetre);
            seite.MarginVertical(1.8f, Unit.Centimetre);
            seite.DefaultTextStyle(s => s.FontSize(9.5f).FontColor(Tinte).LineHeight(1.35f));
            seite.Content().Column(inhalt =>
            {
                inhalt.Spacing(18);
                inhalt.Item().Element(c => Kopf(c, n, stand));
                inhalt.Item().Element(c => Ergebnis(c, n));
                if (n.Offen.Count > 0)
                    inhalt.Item().Element(c => Abschnitt(c, "Offen", s => Saetze(s, n.Offen, Warnung)));
                Veraeusserungen(inhalt, n);
                if (n.Laufend.Count > 0)
                    inhalt.Item().Element(c => Abschnitt(c, "Laufende Einkünfte", s => Tabelle(s.Item(), [("Datum", 2, false), ("Coin", 2, false), ("Menge", 3, true), ("Wert bei Zufluss", 3, true)],
                        n.Laufend.Select(l => new[] { Tag(l.Tag), l.Symbol, Menge(l.Menge), Euro(l.Wert) }))));
                inhalt.Item().Element(c => Bestand(c, n));
                if (n.Festlegungen.Count > 0)
                    inhalt.Item().Element(c => Abschnitt(c, "Eigene Zuordnungen", s =>
                    {
                        s.Item().Text("Bei diesen Vorgängen wurde selbst festgelegt, welche Coins weggehen.");
                        Tabelle(s.Item(), [("Vorgang", 4, false), ("Menge", 3, true), ("Festgelegt am", 3, false), ("Begründung", 5, false)],
                            n.Festlegungen.Select(f => new[] { $"{Text(f.Art)} {Tag(f.Tag)}", $"{Menge(f.Menge)} {f.Symbol}", Zeitpunkt(f.Festgelegt), Begruendung(f) }));
                    }));
                if (n.Kurse.Count > 0)
                    inhalt.Item().Element(c => Abschnitt(c, "Verwendete Tageskurse", s =>
                    {
                        s.Item().Text(n.Beispiel ? "Die Kurse sind erfunden." : Kursquelle);
                        Tabelle(s.Item(), [("Datum", 3, false), ("Coin", 2, false), ("Kurs", 3, true), ("", 6, false)],
                            n.Kurse.Select(k => new[] { Tag(k.Tag), k.Symbol, Kurs(k.Euro), "" }));
                    }));
                inhalt.Item().Element(c => Abschnitt(c, "So wurde gerechnet", s =>
                {
                    Saetze(s, n.Hinweise, Tinte);
                    s.Item().PaddingTop(4).Text($"Prüfsumme der Daten: {n.Pruefsumme}").FontSize(7.5f).FontColor(Leise);
                }));
            });
            seite.Footer().BorderTop(0.5f).BorderColor(Linie).PaddingTop(5).DefaultTextStyle(s => s.FontSize(8).FontColor(Leise)).Row(zeile =>
            {
                zeile.RelativeItem().Text($"Kryptowährungen {n.Jahr}, {n.Person}. {Stand(stand)}");
                zeile.AutoItem().Text(t =>
                {
                    t.Span("Seite ");
                    t.CurrentPageNumber();
                    t.Span(" von ");
                    t.TotalPages();
                });
            });
        }))
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Nachweis Kryptowährungen {n.Jahr}", Author = n.Person, Creator = "Cryptotracker", CreationDate = stand.Zeit, ModifiedDate = stand.Zeit
        })
        .GeneratePdf();

    private static void Kopf(IContainer c, Nachweis n, Nachweisstand stand) => c.Column(s =>
    {
        s.Item().Text($"Nachweis Kryptowährungen {n.Jahr}").FontSize(20).SemiBold();
        s.Item().PaddingTop(1).Text(Stand(stand)).FontColor(stand.Fassung is null ? Warnung : Leise);
        if (n.Beispiel)
            s.Item().Text("Erfundene Beispieldaten").FontColor(Warnung).SemiBold();
        s.Item().PaddingTop(10).Row(zeile =>
        {
            zeile.RelativeItem().Text(t => { t.Span("Person: ").FontColor(Leise); t.Span(n.Person).SemiBold(); });
            // Die Steuernummer kennt die Anwendung nicht; sie wird von Hand ergänzt.
            zeile.RelativeItem().Text(t => { t.Span("Steuernummer: ").FontColor(Leise); t.Span("______________________").FontColor(Linie); });
        });
    });

    private static void Ergebnis(IContainer c, Nachweis n) => Abschnitt(c, "Ergebnis", s =>
    {
        var j = n.Ergebnis;
        s.Item().Background(Flaeche).Padding(10).Column(k =>
        {
            k.Spacing(3);
            foreach (var satz in n.Einschaetzung.Saetze)
                k.Item().Text(satz);
        });
        if (n.MitKennzahlen)
            Tabelle(s.Item(), [("Kennzahl", 2, false), ("Formular E 1kv, Einkünfte aus Kryptowährungen", 8, false), ("Betrag", 3, true)],
            Kennzahlen(j).Select(k => new[] { k.Kennzahl, k.Text, Euro(k.Betrag) }));
        Tabelle(s.Item(), [(n.MitKennzahlen ? "Außerdem" : "Was", 10, false), ("Betrag", 3, true)],
        [
            ..n.MitKennzahlen ? new[]
            {
                new[] { "Steuer mit 27,5 %, soweit keine KESt abgezogen wurde", Euro(j.OffeneSteuer) },
                ["In den Kennzahlen enthalten: Gewinn oder Verlust aus Zahlungen mit Coins", Euro(j.DavonZahlungen)]
            } : [],
            ["Spekulationsgeschäfte innerhalb eines Jahres (§ 31 EStG)", Euro(j.Spekulation)],
            ["Steuerfreier Erlös", Euro(j.SteuerfreierErloes)]
        ]);
    });

    private static void Veraeusserungen(ColumnDescriptor inhalt, Nachweis n)
    {
        var verkaeufe = n.Veraeusserungen.Where(v => v.Art == RealisierungArt.Verkauf).ToList();
        if (verkaeufe.Count > 0)
            inhalt.Item().Element(c => Abschnitt(c, "Verkäufe gegen Euro", s =>
            {
                s.Spacing(14);
                foreach (var v in verkaeufe)
                    s.Item().Element(x => Verkauf(x, v));
            }));

        Sammlung(inhalt, "Zahlungen mit Coins", "Wert", n.Veraeusserungen.Where(v => v.Art == RealisierungArt.Zahlung).ToList());
        Sammlung(inhalt, "Tausche, die als Verkauf gelten", "Marktwert", n.Veraeusserungen.Where(v => v.Art == RealisierungArt.Tausch).ToList());
    }

    private static void Verkauf(IContainer c, Veraeusserung v) => c.EnsureSpace(110).Column(s =>
    {
        s.Spacing(5);
        s.Item().Text(t =>
        {
            t.Span($"{Tag(v.Tag)}: {Menge(v.Menge)} {v.Symbol} um {Euro(v.Erloes)}").SemiBold().FontSize(10.5f);
            t.Span($"   {v.Walletname}, Buchung {v.VorgangId}").FontColor(Leise);
        });
        Tabelle(s.Item(), [("Topf", 3, false), ("Angeschafft", 3, false), ("Menge", 3, true), ("Erlös", 3, true), ("Kosten", 3, true), ("Gewinn", 3, true), ("Steuerlich", 4, false)],
            v.Teile.Select(t => new[] { t.Topf.ToString(), Tag(t.Angeschafft), Menge(t.Menge), Euro(t.Erloes), Euro(t.Kosten), Euro(t.Gewinn), Steuerlich(t) }));
        s.Item().Text("Woher diese Coins kamen").SemiBold();
        foreach (var f in v.Herkunft)
            s.Item().Row(zeile =>
            {
                zeile.RelativeItem().PaddingRight(12).Text(Weg(f));
                zeile.ConstantItem(105).AlignRight().Text(f.Einstand == 0m ? "nichts eingesetzt" : $"{Euro(f.Einstand)} eingesetzt").FontColor(Leise);
            });
        s.Item().Text(v.Festlegung is { } e
            ? $"Diese Coins wurden am {Zeitpunkt(e.Zeit)} selbst festgelegt." + (e.Begruendung is { } g ? $" Begründung: {g}" : "")
            : "Die Coins wurden nach der Standardregel gewählt.").FontColor(Leise);
    });

    private static void Sammlung(ColumnDescriptor inhalt, string titel, string wertTitel, List<Veraeusserung> liste)
    {
        if (liste.Count == 0)
            return;
        inhalt.Item().Element(c => Abschnitt(c, titel, s =>
        {
            Tabelle(s.Item(), [("Datum", 3, false), ("Menge", 4, true), (wertTitel, 3, true), ("Kosten", 3, true), ("Gewinn", 3, true), ("Steuerlich", 5, false)],
                liste.Select(v => new[]
                {
                    Tag(v.Tag), $"{Menge(v.Menge)} {v.Symbol}", Euro(v.Erloes), Euro(v.Kosten), Euro(v.Gewinn),
                    string.Join(", ", v.Teile.Select(Steuerlich).Distinct())
                }).Append(["Summe", "", Summe(liste, v => v.Erloes), Summe(liste, v => v.Kosten), Summe(liste, v => v.Gewinn), ""]), mitSumme: true);
            s.Item().Text("Die Herkunft jedes Teils steht in der Excel-Datei auf dem Blatt „Herkunft“.").FontColor(Leise);
        }));
    }

    private static string Summe(List<Veraeusserung> liste, Func<Veraeusserung, decimal?> wert)
        => Euro(liste.Any(v => wert(v) is null) ? null : liste.Sum(v => wert(v)!.Value));

    private static void Bestand(IContainer c, Nachweis n) => Abschnitt(c, "Bestand zu Jahresbeginn und Jahresende", s =>
    {
        if (n.Bestand.Count == 0)
            s.Item().Text("Es war nichts da.");
        else
            Tabelle(s.Item(), [("Coin", 2, false), ("Wallet", 4, false), ("Topf", 3, false), ($"01.01.{n.Jahr}", 4, true), ($"31.12.{n.Jahr}", 4, true), ("Kosten am Ende", 4, true)],
                n.Bestand.Select(b => new[] { b.Symbol, b.Walletname, b.Topf.ToString(), Menge(b.Anfang), Menge(b.Ende), Kosten(b) }));
        if (FehltNichtNoetig(n))
            s.Item().Text(OhneKosten).FontColor(Leise);
    });

    private static string Begruendung(Festlegung f)
        => string.Join(". ", new[] { f.Begruendung, f.AltbestandFreigegeben ? "Altbestand freigegeben" : null }.Where(x => x is not null)) is { Length: > 0 } t ? t : "keine angegeben";

    private static void Abschnitt(IContainer c, string titel, Action<ColumnDescriptor> inhalt) => c.EnsureSpace(120).Column(s =>
    {
        s.Spacing(7);
        s.Item().BorderBottom(0.75f).BorderColor(Akzent).PaddingBottom(3).Text(titel).FontSize(12.5f).SemiBold().FontColor(Akzent);
        inhalt(s);
    });

    private static void Saetze(ColumnDescriptor s, IReadOnlyList<string> saetze, string farbe)
    {
        foreach (var satz in saetze)
            s.Item().Row(zeile =>
            {
                zeile.ConstantItem(12).Text("•").FontColor(farbe);
                zeile.RelativeItem().Text(satz).FontColor(farbe);
            });
    }

    private static void Tabelle(IContainer c, (string Titel, float Breite, bool Rechts)[] spalten, IEnumerable<string[]> zeilen, bool mitSumme = false) => c.Table(t =>
    {
        t.ColumnsDefinition(s =>
        {
            foreach (var spalte in spalten)
                s.RelativeColumn(spalte.Breite);
        });
        t.Header(kopf =>
        {
            for (var i = 0; i < spalten.Length; i++)
                Zelle(kopf.Cell().BorderBottom(0.75f).BorderColor(Linie), i).Text(spalten[i].Titel).FontSize(8.5f).FontColor(Leise);
        });
        var alle = zeilen.ToList();
        for (var z = 0; z < alle.Count; z++)
            for (var i = 0; i < spalten.Length; i++)
            {
                var text = Zelle(t.Cell().BorderBottom(0.5f).BorderColor(Linie), i).Text(alle[z][i]).FontSize(9);
                if (mitSumme && z == alle.Count - 1)
                    text.SemiBold();
            }

        // Text gleich nach einer rechtsbündigen Zahl braucht Abstand, sonst liest man beides zusammen.
        IContainer Zelle(IContainer zelle, int i)
        {
            var innen = zelle.PaddingVertical(2.5f).PaddingRight(3).PaddingLeft(i > 0 && spalten[i - 1].Rechts && !spalten[i].Rechts ? 12 : 3);
            return spalten[i].Rechts ? innen.AlignRight() : innen;
        }
    });
}
