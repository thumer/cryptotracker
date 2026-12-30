using ClosedXML.Excel;
using CryptoTracker.Application;
using static CryptoTracker.Infrastructure.Schreibweise;

namespace CryptoTracker.Infrastructure;

/// <summary>Der Nachweis als Mappe: vorne das Ergebnis, dahinter jede Zeile, aus der es entstanden ist.</summary>
internal static class ExcelNachweis
{
    private const string EuroFormat = "#,##0.00 €;[Red]-#,##0.00 €", MengenFormat = "#,##0.########", GanzesFormat = "#,##0", TagFormat = "dd.mm.yyyy", ZeitFormat = "dd.mm.yyyy hh:mm";
    private static readonly XLColor Kopf = XLColor.FromHtml("#E7F1ED");
    private static readonly XLColor Leise = XLColor.FromHtml("#5B6470");

    private enum Art { Text, Euro, Menge, Tag, Zeit, Zahl }

    internal static byte[] Schreibe(Nachweis n, Nachweisstand stand)
    {
        using var mappe = new XLWorkbook();
        mappe.Properties.Title = $"Nachweis Kryptowährungen {n.Jahr}";
        mappe.Properties.Author = n.Person;
        // Das Blatt mit den Teilen kommt vor der Übersicht zustande, weil deren Gegenrechnung darauf verweist.
        var uebersicht = mappe.AddWorksheet("Übersicht");
        Tabelle(mappe, "Veräußerungen", stand, n,
            [("Datum", Art.Tag, 12), ("Vorgang", Art.Text, 10), ("Art", Art.Text, 10), ("Wallet", Art.Text, 20), ("Coin", Art.Text, 9), ("Menge", Art.Menge, 16),
                ("Topf", Art.Text, 13), ("Angeschafft", Art.Tag, 13), ("Erlös", Art.Euro, 14), ("Anschaffungskosten", Art.Euro, 20), ("Gewinn", Art.Euro, 14),
                ("Behandlung", Art.Text, 20), ("Kennzahl", Art.Zahl, 11), ("Notiz", Art.Text, 40)],
            n.Veraeusserungen.SelectMany(v => v.Teile.Select(t => new object?[]
            {
                v.Tag, v.VorgangId, Text(v.Art), v.Walletname, v.Symbol, t.Menge, t.Topf.ToString(), t.Angeschafft, t.Erloes, t.Kosten, t.Gewinn,
                Steuerlich(t), t.Kennzahl, v.NachSymbol is null ? v.Notiz : $"Getauscht in {v.NachSymbol}"
            })));
        Tabelle(mappe, "Herkunft", stand, n,
            [("Veräußert am", Art.Tag, 13), ("Vorgang", Art.Text, 10), ("Weg", Art.Zahl, 7), ("Schritt", Art.Zahl, 8), ("Datum", Art.Tag, 12), ("Was", Art.Text, 20),
                ("Wallet", Art.Text, 20), ("Coin", Art.Text, 9), ("Menge", Art.Menge, 16), ("Ursprünglich eingesetzt", Art.Euro, 23), ("Buchung", Art.Text, 10)],
            n.Veraeusserungen.SelectMany(v => v.Herkunft.SelectMany((f, w) => f.Schritte.Select((s, i) => new object?[]
            {
                v.Tag, v.VorgangId, w + 1, i + 1, s.Tag, Text(s.Art), s.Walletname, s.Symbol, s.Menge, i == 0 ? f.Einstand : null, s.VorgangId
            }))));
        Tabelle(mappe, "Laufende Einkünfte", stand, n,
            [("Datum", Art.Tag, 12), ("Vorgang", Art.Text, 10), ("Coin", Art.Text, 9), ("Menge", Art.Menge, 16), ("Wert bei Zufluss", Art.Euro, 18)],
            n.Laufend.Select(l => new object?[] { l.Tag, l.VorgangId, l.Symbol, l.Menge, l.Wert }));
        Tabelle(mappe, "Bestände", stand, n,
            [("Coin", Art.Text, 9), ("Wallet", Art.Text, 22), ("Topf", Art.Text, 13), ($"Menge am 01.01.{n.Jahr}", Art.Menge, 22), ($"Menge am 31.12.{n.Jahr}", Art.Menge, 22),
                ($"Anschaffungskosten am 31.12.{n.Jahr}", Art.Euro, 34)],
            n.Bestand.Select(b => new object?[] { b.Symbol, b.Walletname, b.Topf.ToString(), b.Anfang, b.Ende, b.KostenEnde is null ? Kosten(b) : b.KostenEnde }));
        Tabelle(mappe, "Alle Vorgänge", stand, n,
            [("Datum", Art.Tag, 12), ("Vorgang", Art.Text, 10), ("Art", Art.Text, 20), ("Von", Art.Text, 24), ("Nach", Art.Text, 24), ("Weg: Coin", Art.Text, 11),
                ("Weg: Menge", Art.Menge, 16), ("Dazu: Coin", Art.Text, 11), ("Dazu: Menge", Art.Menge, 16), ("Wert", Art.Euro, 14), ("Notiz", Art.Text, 40)],
            n.Vorgaenge.Select(z => new object?[]
            {
                z.Tag, z.Id, Text(z.Art), $"{z.Person}: {z.Walletname}", z.NachWalletname is null ? null : $"{z.NachPerson}: {z.NachWalletname}",
                z.VonSymbol, z.VonMenge, z.NachSymbol, z.NachMenge, z.WertEur, z.Notiz
            }));
        Tabelle(mappe, "Eigene Zuordnungen", stand, n,
            [("Datum", Art.Tag, 12), ("Vorgang", Art.Text, 10), ("Art", Art.Text, 14), ("Coin", Art.Text, 9), ("Menge", Art.Menge, 16), ("Festgelegt am", Art.Zeit, 18),
                ("Altbestand freigegeben", Art.Text, 24), ("Begründung", Art.Text, 50)],
            n.Festlegungen.Select(f => new object?[] { f.Tag, f.VorgangId, Text(f.Art), f.Symbol, f.Menge, f.Festgelegt, f.AltbestandFreigegeben ? "ja" : "nein", f.Begruendung }));
        Tabelle(mappe, "Kurse", stand, n,
            [("Datum", Art.Tag, 12), ("Coin", Art.Text, 9), ("Kurs", Art.Menge, 16), ("Quelle", Art.Text, 110)],
            n.Kurse.Select(k => new object?[] { k.Tag, k.Symbol, k.Euro, n.Beispiel ? "Erfundener Kurs" : Kursquelle }));

        Uebersicht(uebersicht, n, stand);
        using var strom = new MemoryStream();
        mappe.SaveAs(strom, new SaveOptions { EvaluateFormulasBeforeSaving = true });
        return strom.ToArray();
    }

    private static void Uebersicht(IXLWorksheet blatt, Nachweis n, Nachweisstand stand)
    {
        blatt.Column(1).Width = 14;
        blatt.Column(2).Width = 62;
        blatt.Column(3).Width = 18;
        blatt.Column(4).Width = 34;
        var zeile = 1;
        blatt.Cell(zeile, 1).SetValue($"Nachweis Kryptowährungen {n.Jahr}").Style.Font.SetBold().Font.SetFontSize(16);
        blatt.Cell(++zeile, 1).SetValue(n.Person).Style.Font.SetBold();
        blatt.Cell(++zeile, 1).SetValue(Stand(stand)).Style.Font.SetFontColor(Leise);
        if (n.Beispiel)
            blatt.Cell(++zeile, 1).SetValue("Erfundene Beispieldaten").Style.Font.SetFontColor(XLColor.Red);

        zeile += 2;
        if (!n.MitKennzahlen)
            Kopfzeile(blatt, zeile, ["", "Ergebnis", "Betrag"]);
        else
            Kopfzeile(blatt, zeile, ["Kennzahl", "Formular E 1kv, Einkünfte aus Kryptowährungen", "Betrag", "Gegenrechnung aus den Blättern"]);
        blatt.Range(zeile, 3, zeile, 4).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
        foreach (var (kennzahl, text, betrag) in n.MitKennzahlen ? Kennzahlen(n.Ergebnis) : [])
        {
            blatt.Cell(++zeile, 1).SetValue(int.Parse(kennzahl, System.Globalization.CultureInfo.InvariantCulture)).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
            blatt.Cell(zeile, 2).SetValue(text);
            Betrag(blatt.Cell(zeile, 3), betrag);
            blatt.Cell(zeile, 4).Style.NumberFormat.SetFormat(EuroFormat);
            if (kennzahl == "172")
                blatt.Cell(zeile, 4).FormulaA1 = "SUM('Laufende Einkünfte'!E:E)";
            else if (kennzahl != "171")
                blatt.Cell(zeile, 4).FormulaA1 = $"ABS(SUMIFS('Veräußerungen'!K:K,'Veräußerungen'!M:M,A{zeile}))";
        }

        zeile += n.MitKennzahlen ? 1 : 0;
        foreach (var (text, betrag) in new (string, decimal)[]
                 {
                     ("Steuer mit 27,5 %, soweit keine KESt abgezogen wurde", n.Ergebnis.OffeneSteuer),
                     ("In den Kennzahlen enthalten: Gewinn oder Verlust aus Zahlungen mit Coins", n.Ergebnis.DavonZahlungen),
                     ("Spekulationsgeschäfte innerhalb eines Jahres (§ 31 EStG)", n.Ergebnis.Spekulation),
                     ("Steuerfreier Erlös", n.Ergebnis.SteuerfreierErloes)
                 }.Skip(n.MitKennzahlen ? 0 : 2))
        {
            blatt.Cell(++zeile, 2).SetValue(text);
            Betrag(blatt.Cell(zeile, 3), betrag);
        }

        Absaetze(blatt, ref zeile, "Einschätzung", n.Einschaetzung.Saetze);
        Absaetze(blatt, ref zeile, "Offen", n.Offen);
        Absaetze(blatt, ref zeile, "So wurde gerechnet", [.. n.Hinweise, .. FehltNichtNoetig(n) ? [OhneKosten] : Array.Empty<string>()]);
        Absaetze(blatt, ref zeile, "Prüfsumme der Daten", [n.Pruefsumme]);
        Druck(blatt, n, stand, quer: false);
    }

    private static void Absaetze(IXLWorksheet blatt, ref int zeile, string titel, IReadOnlyList<string> saetze)
    {
        if (saetze.Count == 0)
            return;
        zeile += 2;
        blatt.Cell(zeile, 1).SetValue(titel).Style.Font.SetBold();
        foreach (var satz in saetze)
        {
            var bereich = blatt.Range(++zeile, 1, zeile, 4).Merge();
            bereich.FirstCell().SetValue(satz);
            bereich.Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            // Verbundene Zellen passen ihre Höhe nicht selbst an; rund 125 Zeichen gehen in eine Zeile.
            blatt.Row(zeile).Height = 15.5 * Math.Ceiling(satz.Length / 125.0);
        }
    }

    private static void Tabelle(
        XLWorkbook mappe, string name, Nachweisstand stand, Nachweis n, (string Titel, Art Art, double Breite)[] spalten, IEnumerable<object?[]> zeilen)
    {
        var blatt = mappe.AddWorksheet(name);
        Kopfzeile(blatt, 1, spalten.Select(s => s.Titel).ToArray());
        for (var i = 0; i < spalten.Length; i++)
        {
            blatt.Column(i + 1).Width = spalten[i].Breite;
            if (spalten[i].Art is Art.Euro or Art.Menge)
                blatt.Cell(1, i + 1).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
        }

        var nr = 1;
        foreach (var werte in zeilen)
        {
            nr++;
            for (var i = 0; i < spalten.Length; i++)
                Setze(blatt.Cell(nr, i + 1), spalten[i].Art, werte[i]);
        }

        // Text gleich nach einer rechtsbündigen Zahl braucht Abstand, sonst liest man beides zusammen.
        for (var i = 1; i < spalten.Length; i++)
            if (spalten[i - 1].Art is Art.Euro or Art.Menge && spalten[i].Art is not (Art.Euro or Art.Menge))
                blatt.Range(1, i + 1, nr, i + 1).Style.Alignment.SetIndent(1);

        if (nr == 1)
            blatt.Cell(2, 1).SetValue("In diesem Jahr gibt es dazu nichts.").Style.Font.SetFontColor(Leise);
        else
            blatt.Range(1, 1, nr, spalten.Length).SetAutoFilter();
        blatt.SheetView.FreezeRows(1);
        Druck(blatt, n, stand, quer: true);
        blatt.PageSetup.SetRowsToRepeatAtTop(1, 1);
    }

    private static void Setze(IXLCell zelle, Art art, object? wert)
    {
        zelle.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Top);
        switch (wert)
        {
            case null:
                if (art == Art.Euro)
                    zelle.Style.NumberFormat.SetFormat(EuroFormat);
                return;
            case DateOnly tag:
                zelle.SetValue(tag.ToDateTime(TimeOnly.MinValue)).Style.NumberFormat.SetFormat(TagFormat);
                break;
            case DateTimeOffset zeit:
                zelle.SetValue(Ortszeit(zeit)).Style.NumberFormat.SetFormat(ZeitFormat);
                break;
            case decimal zahl:
                zelle.SetValue(zahl).Style.NumberFormat.SetFormat(
                    art == Art.Euro ? EuroFormat : zahl == decimal.Truncate(zahl) ? GanzesFormat : MengenFormat); // Sonst zeigt Excel „20,“.
                return;
            case int zahl:
                zelle.SetValue(zahl);
                break;
            default:
                // Als Text gesetzt, damit eine Notiz aus einer Börse nie als Formel gelesen wird.
                zelle.SetValue(wert.ToString()).Style.Alignment.SetWrapText();
                break;
        }
        zelle.Style.Alignment.SetHorizontal(art == Art.Euro ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left);
    }

    private static void Betrag(IXLCell zelle, decimal betrag) => zelle.SetValue(betrag).Style.NumberFormat.SetFormat(EuroFormat);

    private static void Kopfzeile(IXLWorksheet blatt, int zeile, string[] titel)
    {
        for (var i = 0; i < titel.Length; i++)
            blatt.Cell(zeile, i + 1).SetValue(titel[i]);
        blatt.Range(zeile, 1, zeile, titel.Length).Style.Font.SetBold().Fill.SetBackgroundColor(Kopf);
    }

    private static void Druck(IXLWorksheet blatt, Nachweis n, Nachweisstand stand, bool quer)
    {
        blatt.PageSetup.PaperSize = XLPaperSize.A4Paper;
        blatt.PageSetup.PageOrientation = quer ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        blatt.PageSetup.FitToPages(1, 0);
        blatt.PageSetup.Header.Left.AddText($"Kryptowährungen {n.Jahr}, {n.Person}".Replace("&", "&&"));
        blatt.PageSetup.Header.Right.AddText(blatt.Name);
        blatt.PageSetup.Footer.Left.AddText(Stand(stand));
        blatt.PageSetup.Footer.Right.AddText("Seite &P von &N");
    }
}
