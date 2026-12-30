namespace CryptoTracker.Domain;

/// <summary>Kennzahlen des Formulars E 1kv für eine Person und ein Jahr.</summary>
/// <param name="Vollstaendig"><c>false</c>, solange ein Kurs oder Anschaffungskosten fehlen.</param>
public sealed record Jahresergebnis(
    string Person, int Jahr, decimal Kz171, decimal Kz172, decimal Kz173, decimal Kz174, decimal Kz175, decimal Kz176,
    decimal Spekulation, decimal SteuerfreierErloes, decimal DavonZahlungen, bool Vollstaendig)
{
    /// <summary>Was ohne KESt-Abzug noch zu versteuern ist, nach Ausgleich mit den Verlusten desselben Jahres.</summary>
    public decimal OffeneSteuer => Steuerregeln.AufCent(Math.Max(0m, Kz172 + Kz174 - Kz176) * Steuerregeln.Steuersatz);

    public static Jahresergebnis Berechne(Ergebnis ergebnis, string person, int jahr)
    {
        var alle = ergebnis.Realisierungen.Where(r => r.Person == person && r.Tag.Year == jahr).ToList();
        var krypto = alle.Where(r => r.Behandlung == Behandlung.Kryptoeinkunft).ToList();
        var laufend = ergebnis.LaufendeEinkuenfte.Where(l => l.Person == person && l.Tag.Year == jahr).ToList();

        decimal Gewinne(bool kest) => krypto.Where(r => r.KestAbgezogen == kest && r.Gewinn > 0m).Sum(r => r.Gewinn!.Value);
        decimal Verluste(bool kest) => -krypto.Where(r => r.KestAbgezogen == kest && r.Gewinn < 0m).Sum(r => r.Gewinn!.Value);

        return new Jahresergebnis(
            person, jahr, 0m, laufend.Sum(l => l.Wert ?? 0m), Gewinne(true), Gewinne(false), Verluste(true), Verluste(false),
            alle.Where(r => r.Behandlung == Behandlung.Spekulation).Sum(r => r.Gewinn ?? 0m),
            alle.Where(r => r.Behandlung == Behandlung.Steuerfrei && r.Art != RealisierungArt.Tausch).Sum(r => r.Erloes ?? 0m),
            krypto.Where(r => r.Art == RealisierungArt.Zahlung).Sum(r => r.Gewinn ?? 0m),
            alle.All(r => r.Behandlung == Behandlung.Steuerfrei || r.Gewinn is not null) && laufend.All(l => l.Wert is not null));
    }
}
