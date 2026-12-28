using System.Security.Cryptography;
using DgNet.Keepass;

namespace SQLitePass.Core.Models;

public enum KdbxExportKeyDerivation
{
    Argon2id,
    Argon2d,
    Aes
}

/// <summary>
/// Optional KDBX export profile. The default matches the historical SQLitePass export:
/// KDBX 4.1, ChaCha20, compression and Argon2id.
/// </summary>
public sealed record KdbxExportOptions
{
    public KdbxFormat Format { get; init; } = KdbxFormat.Kdbx4;
    public ushort Kdbx4MinorVersion { get; init; } = 1;
    public CipherAlgorithm Cipher { get; init; } = CipherAlgorithm.ChaCha20;
    public bool IsCompressed { get; init; } = true;
    public ProtectedStreamAlgorithm InnerStreamAlgorithm { get; init; } = ProtectedStreamAlgorithm.ChaCha20;
    public KdbxExportKeyDerivation KeyDerivation { get; init; } = KdbxExportKeyDerivation.Argon2id;
    public int Argon2Iterations { get; init; } = 2;
    public int Argon2MemoryKib { get; init; } = 64 * 1024;
    public int Argon2Parallelism { get; init; } = 2;
    public Argon2Version Argon2Version { get; init; } = Argon2Version.Version13;
    public ulong AesKdfRounds { get; init; } = 6_000;

    internal Settings CreateSettings()
    {
        Validate();
        IKdf kdf = KeyDerivation switch
        {
            KdbxExportKeyDerivation.Argon2id => new Argon2Kdf(RandomNumberGenerator.GetBytes(32),
                Argon2Parallelism, Argon2MemoryKib, Argon2Iterations, Argon2Type.Id, Argon2Version),
            KdbxExportKeyDerivation.Argon2d => new Argon2Kdf(RandomNumberGenerator.GetBytes(32),
                Argon2Parallelism, Argon2MemoryKib, Argon2Iterations, Argon2Type.D, Argon2Version),
            KdbxExportKeyDerivation.Aes => new AesKdf(RandomNumberGenerator.GetBytes(32), AesKdfRounds),
            _ => throw new InvalidDataException("L'algoritmo KDF KDBX non è supportato.")
        };
        return new Settings
        {
            Format = Format,
            Kdbx4MinorVersion = Kdbx4MinorVersion,
            Cipher = Cipher,
            IsCompressed = IsCompressed,
            InnerStreamAlgorithm = InnerStreamAlgorithm,
            Kdf = kdf
        };
    }

    public void Validate()
    {
        if (Kdbx4MinorVersion > 1) throw new InvalidDataException("La versione minore KDBX 4 non è supportata.");
        if (!Enum.IsDefined(Format)) throw new InvalidDataException("Il formato KDBX non è supportato.");
        if (!Enum.IsDefined(Cipher)) throw new InvalidDataException("Il cifrario KDBX non è supportato.");
        if (!Enum.IsDefined(InnerStreamAlgorithm)) throw new InvalidDataException("Il protected stream KDBX non è supportato.");
        if (!Enum.IsDefined(KeyDerivation)) throw new InvalidDataException("L'algoritmo KDF KDBX non è supportato.");
        if (Format == KdbxFormat.Kdbx3 && KeyDerivation != KdbxExportKeyDerivation.Aes)
            throw new InvalidDataException("KDBX 3.1 richiede AES-KDF.");
        if (KeyDerivation == KdbxExportKeyDerivation.Aes && AesKdfRounds is < 1 or > 20_000_000)
            throw new InvalidDataException("I round AES-KDF devono essere compresi tra 1 e 20.000.000.");
        if ((KeyDerivation is KdbxExportKeyDerivation.Argon2id or KdbxExportKeyDerivation.Argon2d) &&
            (!Enum.IsDefined(Argon2Version) || Argon2Iterations is < 1 or > 10 || Argon2MemoryKib < Math.Max(8, Argon2Parallelism * 8) ||
             Argon2MemoryKib > 512 * 1024 || Argon2Parallelism is < 1 or > 16))
            throw new InvalidDataException("I parametri Argon2 devono rispettare i limiti sicuri di import/export KDBX.");
    }
}
