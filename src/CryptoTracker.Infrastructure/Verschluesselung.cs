using System.Buffers.Binary;
using System.Security.Cryptography;

namespace CryptoTracker.Infrastructure;

/// <summary>Die Sicherung ist beschädigt, abgeschnitten oder für einen anderen Schlüssel.</summary>
public sealed class Sicherungsfehler(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

/// <summary>
/// Verschlüsselt für einen öffentlichen RSA-Schlüssel; lesen kann nur, wer den privaten hat. Das Format „HBK1“ ist das der
/// Buchhaltung, damit dasselbe Abholprogramm auf der NAS beide sichert und die Dateien ohne Schlüssel prüfen kann.
/// </summary>
/// <remarks>
/// <code>
/// "HBK1"                 4 Bytes
/// Kennung                32 Bytes  SHA-256 des öffentlichen Schlüssels
/// Länge, Datenschlüssel  2 + n     256 Bit zufällig, RSA-OAEP mit SHA-256
/// Nonce-Anfang           4 Bytes   zufällig
/// Blöcke: Art (1 = weitere folgen, 2 = letzter), Länge (4), AES-256-GCM, Tag (16)
/// </code>
/// Mit jedem Block werden Kopf, Art und Nummer mitgeprüft. Blöcke lassen sich deshalb weder vertauschen noch weglassen.
/// </remarks>
public static class Verschluesselung
{
    public const int MindestBits = 3072;

    private const int Block = 256 * 1024, GroessterBlock = 1024 * 1024, TagLaenge = 16, KennungLaenge = 32, NonceAnfang = 4;
    private const byte Weitere = 1, Letzter = 2;
    private static ReadOnlySpan<byte> Marke => "HBK1"u8;

    public static string Kennung(RSA schluessel) => Convert.ToHexStringLower(SHA256.HashData(schluessel.ExportSubjectPublicKeyInfo()));

    public static RSA LiesOeffentlich(string pem)
    {
        if (pem.Contains("PRIVATE", StringComparison.Ordinal))
            throw new Sicherungsfehler("Das ist ein privater Schlüssel. Er gehört nie in die Anwendung.");
        return Lies(pem, "Das ist kein öffentlicher Schlüssel.");
    }

    public static RSA LiesPrivat(string pem)
    {
        if (!pem.Contains("PRIVATE", StringComparison.Ordinal))
            throw new Sicherungsfehler("Das ist nicht die Datei mit dem privaten Schlüssel.");
        return Lies(pem, "Die Datei mit dem privaten Schlüssel lässt sich nicht lesen.");
    }

    private static RSA Lies(string pem, string meldung)
    {
        var rsa = RSA.Create();
        try
        {
            rsa.ImportFromPem(pem);
            return rsa.KeySize >= MindestBits ? rsa : throw new Sicherungsfehler($"Der Schlüssel ist zu kurz; nötig sind {MindestBits} Bit.");
        }
        catch (Exception e)
        {
            rsa.Dispose();
            throw e is ArgumentException or CryptographicException ? new Sicherungsfehler(meldung, e) : e;
        }
    }

    public static byte[] Verschluessle(byte[] klar, RSA oeffentlich)
    {
        var datenschluessel = RandomNumberGenerator.GetBytes(32);
        var verpackt = oeffentlich.Encrypt(datenschluessel, RSAEncryptionPadding.OaepSHA256);
        var ziel = new MemoryStream(klar.Length + 4096);
        ziel.Write(Marke);
        ziel.Write(SHA256.HashData(oeffentlich.ExportSubjectPublicKeyInfo()));
        Span<byte> laenge = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(laenge, (ushort)verpackt.Length);
        ziel.Write(laenge[..2]);
        ziel.Write(verpackt);
        var anfang = RandomNumberGenerator.GetBytes(NonceAnfang);
        ziel.Write(anfang);
        var kopf = SHA256.HashData(ziel.ToArray());

        using var aes = new AesGcm(datenschluessel, TagLaenge);
        var tag = new byte[TagLaenge];
        for (long nummer = 0; ; nummer++)
        {
            var ab = (int)(nummer * Block);
            var stueck = klar.AsSpan(ab, Math.Min(Block, klar.Length - ab));
            var art = ab + stueck.Length == klar.Length ? Letzter : Weitere;
            var geheim = new byte[stueck.Length];
            aes.Encrypt(Nonce(anfang, nummer), stueck, geheim, tag, Mitgeprueft(kopf, art, nummer));
            ziel.WriteByte(art);
            BinaryPrimitives.WriteUInt32BigEndian(laenge, (uint)stueck.Length);
            ziel.Write(laenge);
            ziel.Write(geheim);
            ziel.Write(tag);
            if (art == Letzter)
                break;
        }
        CryptographicOperations.ZeroMemory(datenschluessel);
        return ziel.ToArray();
    }

    public static byte[] Entschluessle(byte[] datei, RSA privat)
    {
        var stelle = 0;
        ReadOnlySpan<byte> Nimm(int anzahl)
        {
            if (anzahl > datei.Length - stelle)
                throw new Sicherungsfehler("Die Datei ist abgeschnitten.");
            stelle += anzahl;
            return datei.AsSpan(stelle - anzahl, anzahl);
        }

        if (!Nimm(Marke.Length).SequenceEqual(Marke))
            throw new Sicherungsfehler("Das ist keine verschlüsselte Sicherung.");
        var kennung = Convert.ToHexStringLower(Nimm(KennungLaenge));
        if (kennung != Kennung(privat))
            throw new Sicherungsfehler($"Diese Sicherung gehört zu einem anderen Schlüssel (Kennung {kennung[..16]}).");
        var verpackt = Nimm(BinaryPrimitives.ReadUInt16BigEndian(Nimm(2))).ToArray();
        var anfang = Nimm(NonceAnfang).ToArray();
        var kopf = SHA256.HashData(datei.AsSpan(0, stelle));

        try
        {
            using var aes = new AesGcm(privat.Decrypt(verpackt, RSAEncryptionPadding.OaepSHA256), TagLaenge);
            var klar = new MemoryStream(datei.Length);
            for (long nummer = 0; ; nummer++)
            {
                var art = Nimm(1)[0];
                var laenge = BinaryPrimitives.ReadUInt32BigEndian(Nimm(4));
                if (art is not (Weitere or Letzter) || laenge > GroessterBlock)
                    throw new Sicherungsfehler("Die Datei ist beschädigt.");
                var stueck = new byte[laenge];
                aes.Decrypt(Nonce(anfang, nummer), Nimm((int)laenge), Nimm(TagLaenge), stueck, Mitgeprueft(kopf, art, nummer));
                klar.Write(stueck);
                if (art == Letzter)
                    return stelle == datei.Length ? klar.ToArray() : throw new Sicherungsfehler("Nach dem Ende der Sicherung stehen noch Daten.");
            }
        }
        catch (CryptographicException e)
        {
            throw new Sicherungsfehler("Die Datei ist beschädigt oder wurde verändert.", e);
        }
    }

    private static byte[] Nonce(byte[] anfang, long nummer)
    {
        var nonce = new byte[NonceAnfang + 8];
        anfang.CopyTo(nonce, 0);
        BinaryPrimitives.WriteInt64BigEndian(nonce.AsSpan(NonceAnfang), nummer);
        return nonce;
    }

    private static byte[] Mitgeprueft(byte[] kopf, byte art, long nummer)
    {
        var daten = new byte[kopf.Length + 9];
        kopf.CopyTo(daten, 0);
        daten[kopf.Length] = art;
        BinaryPrimitives.WriteInt64BigEndian(daten.AsSpan(kopf.Length + 1), nummer);
        return daten;
    }
}
