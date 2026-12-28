using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Parameters;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class KdbLegacyCipherTests
{
    // Convert an independently produced KeePass AES fixture to the KDB 1.x Twofish variant.
    // AES and Twofish are implemented here independently of the KDB reader.
    private static byte[] ConvertToTwofish(byte[] original, byte[]? keyFile)
    {
        byte[] header = original[..124];
        byte[] password = Encoding.ASCII.GetBytes("synthetic-fixture");
        byte[]? plain = null, oldKey = null, newKey = null;
        static byte[] Derive(byte[] header, byte[] password, byte[]? keyFile)
        {
            byte[] raw = SHA256.HashData(password);
            try
            {
                if (keyFile != null)
                {
                    byte[] combined = [.. raw, .. keyFile];
                    try { CryptographicOperations.ZeroMemory(raw); raw = SHA256.HashData(combined); }
                    finally { CryptographicOperations.ZeroMemory(combined); }
                }
                using var aes = Aes.Create();
                aes.Key = header[88..120]; aes.Mode = CipherMode.ECB; aes.Padding = PaddingMode.None;
                using var transform = aes.CreateEncryptor();
                byte[] buffer = new byte[32];
                try
                {
                    uint rounds = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(120, 4));
                    for (uint i = 0; i < rounds; i++)
                    {
                        transform.TransformBlock(raw, 0, 32, buffer, 0);
                        (raw, buffer) = (buffer, raw);
                    }
                    byte[] transformed = SHA256.HashData(raw);
                    byte[] salted = [.. header.AsSpan(16, 16), .. transformed];
                    try { return SHA256.HashData(salted); }
                    finally { CryptographicOperations.ZeroMemory(transformed); CryptographicOperations.ZeroMemory(salted); }
                }
                finally { CryptographicOperations.ZeroMemory(buffer); }
            }
            finally { CryptographicOperations.ZeroMemory(raw); }
        }
        try
        {
            oldKey = Derive(header, password, null);
            using (var aes = Aes.Create())
            {
                aes.Key = oldKey;
                plain = aes.DecryptCbc(original.AsSpan(124), header.AsSpan(32, 16), PaddingMode.PKCS7);
            }
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8, 4), 9);
            byte[] hdata = [.. header.AsSpan(0, 56), .. header.AsSpan(88, 36)];
            byte[] hash = SHA256.HashData(hdata);
            try
            {
                int offset = 0;
                while (offset < plain.Length)
                {
                    ushort type = BinaryPrimitives.ReadUInt16LittleEndian(plain.AsSpan(offset, 2));
                    int size = BinaryPrimitives.ReadInt32LittleEndian(plain.AsSpan(offset + 2, 4));
                    offset += 6;
                    if (size < 0 || size > plain.Length - offset) throw new InvalidDataException();
                    if (type == 0)
                    {
                        int end = offset + size;
                        for (int p = offset; p < end;)
                        {
                            ushort ext = BinaryPrimitives.ReadUInt16LittleEndian(plain.AsSpan(p, 2));
                            int len = BinaryPrimitives.ReadInt32LittleEndian(plain.AsSpan(p + 2, 4));
                            p += 6;
                            if (len < 0 || len > end - p) throw new InvalidDataException();
                            if (ext == 1 && len == 32) hash.CopyTo(plain, p);
                            p += len;
                        }
                    }
                    offset += size;
                }
            }
            finally { CryptographicOperations.ZeroMemory(hash); CryptographicOperations.ZeroMemory(hdata); }
            SHA256.HashData(plain, header.AsSpan(56, 32));
            newKey = Derive(header, password, keyFile);
            var engine = new TwofishEngine();
            engine.Init(true, new KeyParameter(newKey));
            int padding = 16 - plain.Length % 16;
            byte[] input = new byte[plain.Length + padding], output = new byte[input.Length], previous = header[32..48];
            try
            {
                plain.CopyTo(input, 0); input.AsSpan(plain.Length).Fill((byte)padding);
                for (int i = 0; i < input.Length; i += 16)
                {
                    for (int j = 0; j < 16; j++) input[i + j] ^= previous[j];
                    engine.ProcessBlock(input, i, output, i);
                    output.AsSpan(i, 16).CopyTo(previous);
                }
                return [.. header, .. output];
            }
            finally
            {
                CryptographicOperations.ZeroMemory(input); CryptographicOperations.ZeroMemory(output);
                CryptographicOperations.ZeroMemory(previous);
            }
        }
        finally
        {
            foreach (byte[]? b in new[] { password, plain, oldKey, newKey, header })
                if (b != null) CryptographicOperations.ZeroMemory(b);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportsTwofishKdbWithPasswordAndOptionalKeyFile(bool useKeyFile)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".kdb");
        string keyPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".key");
        byte[] key = SHA256.HashData("synthetic key file"u8);
        using var source = typeof(KdbLegacyCipherTests).Assembly.GetManifestResourceStream(
            "SQLitePass.Tests.Fixtures.keepass-profiles.KeePassKdb1Metadata.kdb")!;
        using var ms = new MemoryStream(); await source.CopyToAsync(ms);
        byte[] original = ms.ToArray(); byte[]? converted = null;
        try
        {
            converted = ConvertToTwofish(original, useKeyFile ? key : null);
            await File.WriteAllBytesAsync(path, converted);
            if (useKeyFile) await File.WriteAllBytesAsync(keyPath, key);
            using var plan = await ImportExportService.ImportFromFilePlanAsync(path, VaultImportFormat.KeePassKdb,
                Guid.NewGuid(), sourcePassword: "synthetic-fixture", sourceKeyFile: useKeyFile ? keyPath : null);
            Assert.True(plan.SourceDatabaseSettingsNotApplied);
            Assert.Equal("Portal", Assert.Single(plan.Entries).Title);
            await Assert.ThrowsAsync<CryptographicException>(() => ImportExportService.ImportFromFilePlanAsync(
                path, VaultImportFormat.KeePassKdb, Guid.NewGuid(), sourcePassword: "wrong-synthetic"));
        }
        finally
        {
            File.Delete(path); File.Delete(keyPath);
            CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(original);
            if (converted != null) CryptographicOperations.ZeroMemory(converted);
        }
    }
}
