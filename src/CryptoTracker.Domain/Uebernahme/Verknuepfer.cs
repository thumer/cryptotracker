namespace CryptoTracker.Domain.Uebernahme;

/// <summary>Findet zu jedem Abgang den Zugang im anderen Wallet.</summary>
public static class Verknuepfer
{
    /// <summary>So lange darf ein Transfer unterwegs sein, wenn nur Menge und Zeit für ihn sprechen.</summary>
    public static readonly TimeSpan Zeitfenster = TimeSpan.FromHours(3);

    public static IReadOnlyList<Verknuepfung> Verknuepfe(IReadOnlyList<Transaktionszeile> zeilen)
    {
        var ergebnis = new List<Verknuepfung>();
        var abgaenge = zeilen.Where(z => !z.Eingang).ToDictionary(z => z.Id);
        var zugaenge = zeilen.Where(z => z.Eingang).ToDictionary(z => z.Id);

        void Nimm(Transaktionszeile a, Transaktionszeile z, VerknuepftDurch durch)
        {
            abgaenge.Remove(a.Id);
            zugaenge.Remove(z.Id);
            ergebnis.Add(new Verknuepfung(a.Id, z.Id, durch, z.Zeit - a.Zeit, a.Netto - z.Netto));
        }

        foreach (var a in abgaenge.Values.ToList())
        {
            if (a.GegenId is { } id && zugaenge.TryGetValue(id, out var z))
                Nimm(a, z, VerknuepftDurch.Datenbank);
        }

        foreach (var a in abgaenge.Values.Where(a => !string.IsNullOrWhiteSpace(a.TransactionId)).ToList())
        {
            var treffer = zugaenge.Values
                .Where(z => z.TransactionId == a.TransactionId && z.Symbol == a.Symbol && z.Wallet != a.Wallet).ToList();
            if (treffer.Count == 1)
                Nimm(a, treffer[0], VerknuepftDurch.TransactionId);
        }

        // Das Paar mit dem kleinsten zeitlichen Abstand zuerst; so trennen sich auch gleich hohe Transfers desselben Tages.
        var paare = abgaenge.Values
            .SelectMany(a => zugaenge.Values.Where(z => Passt(a, z)).Select(z => (a, z)))
            .OrderBy(p => (p.z.Zeit - p.a.Zeit).Duration()).ThenBy(p => p.a.Id).ThenBy(p => p.z.Id)
            .ToList();
        foreach (var (a, z) in paare)
        {
            if (abgaenge.ContainsKey(a.Id) && zugaenge.ContainsKey(z.Id))
                Nimm(a, z, VerknuepftDurch.MengeUndZeit);
        }

        return ergebnis;
    }

    /// <summary>Angekommen ist höchstens der Bruttobetrag und mindestens der Betrag abzüglich doppelter Gebühr.</summary>
    private static bool Passt(Transaktionszeile a, Transaktionszeile z)
        => a.Symbol == z.Symbol
           && a.Wallet != z.Wallet
           && (z.Zeit - a.Zeit).Duration() <= Zeitfenster
           && z.Netto <= a.Menge
           && z.Netto >= a.Menge - 2 * a.Gebuehr - 0.00000002m;
}
