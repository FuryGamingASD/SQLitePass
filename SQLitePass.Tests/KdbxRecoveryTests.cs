using System.Buffers.Binary;
using System.Security.Cryptography;
using DgNet.Keepass;
using SQLitePass.Core.Services;
using KdbxDatabase = DgNet.Keepass.Database;

namespace SQLitePass.Tests;

public sealed class KdbxRecoveryTests
{
    private const string Password = "synthetic-recovery-fixture";

    private static byte[] Create(KdbxFormat format, CipherAlgorithm cipher, bool compressed)
    {
        using var kdf = new AesKdf(new byte[32], 5);
        using var db = KdbxDatabase.Create(Password, new Settings
        {
            Format = format, Cipher = cipher, IsCompressed = compressed, Kdf = kdf
        });
        db.RootGroup.AddEntry(new Entry { Title = "First", Password = "synthetic-first" });
        db.RootGroup.AddEntry(new Entry
        {
            Title = "Second", Notes = Convert.ToBase64String(RandomNumberGenerator.GetBytes(1_600_000))
        });
        using var output = new MemoryStream();
        new KdbxWriter(db).WriteTo(output);
        return output.ToArray();
    }

    private static int HeaderLength(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var header = KdbxHeader.Read(new BinaryReader(stream));
        return checked((int)stream.Position);
    }

    [Theory]
    [InlineData(KdbxFormat.Kdbx3, CipherAlgorithm.Aes256Cbc, false)]
    [InlineData(KdbxFormat.Kdbx3, CipherAlgorithm.Aes256Cbc, true)]
    [InlineData(KdbxFormat.Kdbx3, CipherAlgorithm.Twofish256Cbc, false)]
    [InlineData(KdbxFormat.Kdbx3, CipherAlgorithm.ChaCha20, false)]
    [InlineData(KdbxFormat.Kdbx4, CipherAlgorithm.Aes256Cbc, false)]
    [InlineData(KdbxFormat.Kdbx4, CipherAlgorithm.Aes256Cbc, true)]
    [InlineData(KdbxFormat.Kdbx4, CipherAlgorithm.ChaCha20, false)]
    [InlineData(KdbxFormat.Kdbx4, CipherAlgorithm.Twofish256Cbc, false)]
    public async Task RecoveryKeepsOnlyCompleteEntriesFromVerifiedPrefix(KdbxFormat format, CipherAlgorithm cipher, bool compressed)
    {
        byte[] bytes = Create(format, cipher, compressed);
        int header = HeaderLength(bytes);
        if (format == KdbxFormat.Kdbx4)
        {
            int firstSize = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(header + 64 + 32, 4));
            Array.Resize(ref bytes, header + 64 + 36 + firstSize + 10);
        }
        else Array.Resize(ref bytes, header + 1_100_000);
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".kdbx");
        try
        {
            await File.WriteAllBytesAsync(path, bytes);
            await Assert.ThrowsAnyAsync<Exception>(() => KdbxImportService.ReadAsync(path, Password));
            using var plan = await KdbxImportService.ReadRecoveryAsync(path, Password);
            Assert.Contains(plan.Report.UnsupportedData, x => x.TextKey == "KdbxRecoveryPartial");
            Assert.Equal(1, plan.Report.EntriesImported);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
            await Assert.ThrowsAnyAsync<Exception>(() => KdbxImportService.ReadRecoveryAsync(path, "wrong-synthetic-password"));
        }
        finally { File.Delete(path); CryptographicOperations.ZeroMemory(bytes); }
    }

    [Fact]
    public void RecoveryRejectsUnauthenticatedFirstBlockAndHeader()
    {
        byte[] bytes = Create(KdbxFormat.Kdbx4, CipherAlgorithm.Aes256Cbc, false);
        int header = HeaderLength(bytes);
        bytes[header + 64] ^= 1;
        using var db = new KdbxDatabase(Password);
        using var input = new MemoryStream(bytes, writable: false);
        Assert.ThrowsAny<Exception>(() => new KdbxReader(db).ReadForRecovery(input));
        CryptographicOperations.ZeroMemory(bytes);
    }
}
