using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Azure;
using Azure.Security.KeyVault.Secrets;
using CryptoTracker.Application.Import;

namespace CryptoTracker.Infrastructure.Import;

/// <summary>
/// Die Leseschlüssel zu den Börsen im Key Vault. In der Datenbank und in der Sicherung steht davon nichts. Beim Entfernen wird der
/// Eintrag auch aus dem Papierkorb des Key Vaults gelöscht.
/// </summary>
internal sealed class KeyVaultZugaenge(SecretClient tresor) : IBoersenzugaenge
{
    private const int Versuche = 6;
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2), Loeschdauer = TimeSpan.FromMinutes(1);

    public Boersenzugang? Zugang(string wallet)
    {
        try
        {
            return JsonSerializer.Deserialize<Boersenzugang>(tresor.GetSecret(Name(wallet)).Value.Value);
        }
        catch (RequestFailedException e) when (e.Status == 404)
        {
            return null;
        }
    }

    public void Merke(string wallet, Boersenzugang? zugang)
    {
        var name = Name(wallet);
        if (zugang is null)
        {
            Entferne(name);
            return;
        }
        for (var versuch = 1; ; versuch++)
        {
            try
            {
                tresor.SetSecret(name, JsonSerializer.Serialize(zugang));
                return;
            }
            catch (RequestFailedException e) when (e.Status == 409 && versuch < Versuche)
            {
                // Ein früher entfernter Eintrag desselben Namens ist noch nicht ganz weg.
                LeerePapierkorb(name);
                Thread.Sleep(Pause);
            }
        }
    }

    private void Entferne(string name)
    {
        try
        {
            using var frist = new CancellationTokenSource(Loeschdauer);
            tresor.StartDeleteSecret(name, frist.Token).WaitForCompletion(frist.Token);
        }
        catch (RequestFailedException e) when (e.Status == 404)
        {
        }
        LeerePapierkorb(name);
    }

    private void LeerePapierkorb(string name)
    {
        try
        {
            tresor.PurgeDeletedSecret(name);
        }
        catch (RequestFailedException e) when (e.Status == 404)
        {
        }
    }

    /// <summary>
    /// Namen im Key Vault erlauben nur Buchstaben, Ziffern und Bindestriche; der Name des Wallets selbst steht nicht darin. „binance“ steht
    /// bei jeder Börse davor: Es war die erste, und ein geänderter Name würde schon hinterlegte Schlüssel nicht mehr finden.
    /// </summary>
    internal static string Name(string wallet) => "binance-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(wallet)))[..32];
}
