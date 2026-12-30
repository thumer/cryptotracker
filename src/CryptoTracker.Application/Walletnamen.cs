using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application;

/// <summary>Wem ein Wallet gehört und wie es in der Oberfläche heißt.</summary>
public sealed class Walletnamen(Entscheidungen entscheidungen)
{
    private readonly Dictionary<string, Wallet> _wallets = entscheidungen.Wallets.ToDictionary(w => w.Name);

    public string Name(string wallet) => entscheidungen.Walletnamen.GetValueOrDefault(wallet, wallet);

    public string Person(string wallet) => _wallets.TryGetValue(wallet, out var w) ? w.Person : "Ohne Zuordnung";
}
