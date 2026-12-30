namespace CryptoTracker.Domain;

public sealed record PlanTeil(string PostenId, Topf Topf, DateOnly Angeschafft, decimal Menge, decimal Erloes, decimal? Anschaffungskosten, Behandlung Behandlung)
{
    public decimal? Gewinn => Erloes - Anschaffungskosten;
}

/// <summary>Was ein Verkauf bringen würde, ohne etwas zu buchen.</summary>
/// <param name="Fehlmenge">Menge, die der freigegebene Bestand nicht hergibt.</param>
/// <param name="ZuordnungPasst"><c>false</c>, wenn die gewünschten Posten gesperrt oder zu klein sind und die Standardregel ergänzt hat.</param>
public sealed record Verkaufsplan(IReadOnlyList<PlanTeil> Teile, decimal Fehlmenge, bool ZuordnungPasst)
{
    /// <summary>Steuerpflichtiger Gewinn oder Verlust nach § 27b; <c>null</c>, wenn Anschaffungskosten fehlen.</summary>
    public decimal? SteuerpflichtigerGewinn
        => Teile.Any(t => t.Behandlung == Behandlung.Kryptoeinkunft && t.Gewinn is null)
            ? null
            : Teile.Where(t => t.Behandlung == Behandlung.Kryptoeinkunft).Sum(t => t.Gewinn!.Value);

    public decimal? Steuer => SteuerpflichtigerGewinn is { } g ? Steuerregeln.AufCent(Math.Max(0m, g) * Steuerregeln.Steuersatz) : null;

    /// <summary>Alles von diesem Coin in diesem Wallet, der Altbestand eingeschlossen.</summary>
    public static List<Posten> Verfuegbar(IEnumerable<Posten> bestand, string wallet, string symbol)
        => bestand.Where(p => p.Wallet == wallet && p.Symbol == symbol).ToList();

    /// <summary>
    /// Der Altbestand ist gesperrt, solange er nicht ausdrücklich freigegeben ist, auch für eine Zuordnung.
    /// Reicht der Neubestand nicht, bleibt eine Fehlmenge.
    /// </summary>
    public static Verkaufsplan Berechne(
        IEnumerable<Posten> bestand, string wallet, string symbol, decimal menge, decimal kursEur, DateTimeOffset zeit,
        Topf zuerst = Topf.Neubestand, bool altbestandFreigegeben = false, IReadOnlyList<Zuordnung>? zuordnung = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(menge);
        if (zuerst == Topf.Altbestand && !altbestandFreigegeben)
            throw new ArgumentException("Der Altbestand muss dafür freigegeben sein.", nameof(altbestandFreigegeben));

        var verfuegbar = Entnahme.MitDurchschnittspreis(Verfuegbar(bestand, wallet, symbol), zeit)
            .Where(p => altbestandFreigegeben || p.Topf == Topf.Neubestand);
        var auswahl = Entnahme.Waehle(verfuegbar, menge, zuerst, zuordnung);
        var teile = new List<PlanTeil>();
        var (bisher, verteilt) = (0m, 0m);
        foreach (var p in auswahl.Teile)
        {
            // Gerundet wird die laufende Summe, damit die Teile zusammen auf den Cent den Erlös ergeben.
            bisher += p.Menge;
            var erloes = Steuerregeln.AufCent(bisher * kursEur) - verteilt;
            verteilt += erloes;
            teile.Add(new PlanTeil(
                p.Id, p.Topf, Steuerregeln.Tag(p.Angeschafft), p.Menge, erloes,
                p.Anschaffungskosten is { } k ? Steuerregeln.AufCent(k) : null,
                Steuerregeln.BehandlungFuer(p.Topf, p.Angeschafft, zeit)));
        }

        return new Verkaufsplan(teile, auswahl.Fehlmenge, auswahl.ZuordnungPasst);
    }
}
