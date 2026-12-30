namespace CryptoTracker.Application;

/// <param name="Id"><c>null</c>, wenn die Anwendung selbst schreibt.</param>
public sealed record Bearbeiter(Guid? Id, string Name)
{
    public static readonly Bearbeiter System = new(null, "System");
}

/// <summary>Wer gerade etwas ändert; steht bei jeder gespeicherten Fassung.</summary>
public interface IBearbeiterquelle
{
    Bearbeiter Aktuell { get; }
}
