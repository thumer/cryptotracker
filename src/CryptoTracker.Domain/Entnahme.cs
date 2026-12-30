namespace CryptoTracker.Domain;

/// <summary>Entscheidet, welche Posten bei einem Abgang gehen.</summary>
internal static class Entnahme
{
    /// <summary>Kleiner als jede sinnvolle Menge; fängt Rundungsreste der Börsen ab.</summary>
    internal const decimal Toleranz = 0.000000001m;

    internal sealed record Auswahl(IReadOnlyList<Posten> Teile, decimal Fehlmenge, bool ZuordnungPasst);

    /// <summary>
    /// Zuerst die Zuordnung der Person, der Rest nach der Standardregel: bevorzugter Topf, darin der älteste Posten.
    /// </summary>
    internal static Auswahl Waehle(IEnumerable<Posten> verfuegbar, decimal menge, Topf zuerst, IReadOnlyList<Zuordnung>? zuordnung)
    {
        var posten = verfuegbar.ToDictionary(p => p.Id);
        var teile = new Dictionary<string, decimal>();
        var rest = menge;
        var passt = true;

        foreach (var z in zuordnung ?? [])
        {
            var frei = posten.TryGetValue(z.PostenId, out var p) ? p.Menge - teile.GetValueOrDefault(p.Id) : 0m;
            var nimm = Math.Max(0m, Math.Min(z.Menge, Math.Min(frei, rest)));
            if (nimm < z.Menge - Toleranz)
                passt = false;
            if (nimm <= 0m)
                continue;
            teile[z.PostenId] = teile.GetValueOrDefault(z.PostenId) + nimm;
            rest -= nimm;
        }

        var reihe = posten.Values
            .OrderBy(p => p.Topf == zuerst ? 0 : 1)
            .ThenBy(p => p.Angeschafft)
            .ThenBy(p => p.Id, StringComparer.Ordinal);
        foreach (var p in reihe)
        {
            if (rest <= 0m)
                break;
            var nimm = Math.Min(p.Menge - teile.GetValueOrDefault(p.Id), rest);
            if (nimm <= 0m)
                continue;
            teile[p.Id] = teile.GetValueOrDefault(p.Id) + nimm;
            rest -= nimm;
        }

        return new Auswahl(teile.Select(t => posten[t.Key].Teil(t.Value)).ToList(), rest > Toleranz ? rest : 0m, passt);
    }

    /// <summary>
    /// Gleitender Durchschnittspreis: Alle Einheiten des Neubestands desselben Coins im selben Wallet kosten gleich viel je Stück.
    /// Fehlt bei einem Posten der Kurs, bleibt alles, wie es ist; der Hinweis dazu besteht bereits.
    /// </summary>
    internal static IReadOnlyList<Posten> MitDurchschnittspreis(IReadOnlyList<Posten> posten, DateTimeOffset zeit)
    {
        var neu = posten.Where(p => p.Topf == Topf.Neubestand).ToList();
        if (Steuerregeln.Tag(zeit) < Steuerregeln.ErsterTagDurchschnittspreis || neu.Count < 2 || neu.Any(p => p.Anschaffungskosten is null))
            return posten.ToList();

        var menge = neu.Sum(p => p.Menge);
        var kosten = neu.Sum(p => p.Anschaffungskosten!.Value);
        return posten
            .Select(p => p.Topf == Topf.Neubestand ? p with { Anschaffungskosten = kosten * p.Menge / menge } : p)
            .ToList();
    }
}
