using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using DgNet.Keepass;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using KdbxDatabase = DgNet.Keepass.Database;

namespace SQLitePass.Tests;

public sealed class KdbxBoundaryContractTests
{
    public static IEnumerable<object[]> SupportedProfiles()
    {
        foreach (var cipher in new[] { CipherAlgorithm.Aes256Cbc, CipherAlgorithm.ChaCha20, CipherAlgorithm.Twofish256Cbc })
        foreach (var profile in new[]
        {
            (KdbxFormat.Kdbx3, 1, KdbxExportKeyDerivation.Aes),
            (KdbxFormat.Kdbx4, 0, KdbxExportKeyDerivation.Aes),
            (KdbxFormat.Kdbx4, 0, KdbxExportKeyDerivation.Argon2d),
            (KdbxFormat.Kdbx4, 0, KdbxExportKeyDerivation.Argon2id),
            (KdbxFormat.Kdbx4, 1, KdbxExportKeyDerivation.Aes),
            (KdbxFormat.Kdbx4, 1, KdbxExportKeyDerivation.Argon2d),
            (KdbxFormat.Kdbx4, 1, KdbxExportKeyDerivation.Argon2id)
        })
        foreach (int keyMode in new[] { 0, 1, 2 })
            yield return [cipher, profile.Item1, profile.Item2, profile.Item3, keyMode];
    }

    [Theory]
    [MemberData(nameof(SupportedProfiles))]
    public void ProfilesRoundTrip(CipherAlgorithm cipher, KdbxFormat format, int minor,
        KdbxExportKeyDerivation derivation, int keyMode)
    {
        using IKdfLifetime lifetime = new(derivation);
        using var source = KdbxDatabase.CreateWithKey(SyntheticKey(keyMode), new Settings
        {
            Format = format, Kdbx4MinorVersion = (ushort)minor, Cipher = cipher, Kdf = lifetime.Kdf
        });
        Guid previousParentUuid = Guid.NewGuid();
        var group = new DgNet.Keepass.Group
        {
            Name = "Synthetic previous parent",
            PreviousParentGroupUuid = previousParentUuid
        };
        var entry = new Entry
        {
            Title = "Synthetic",
            Password = "synthetic-secret",
            PreviousParentGroupUuid = previousParentUuid
        };
        entry.Binaries.Add(new EntryBinary { Name = "synthetic.bin", Data = [1, 2, 3], IsProtected = true });
        group.AddEntry(entry);
        source.RootGroup.AddGroup(group);
        var tombstone = new DeletedObject { Uuid = Guid.NewGuid(), DeletionTime = DateTime.UtcNow };
        source.Metadata.DeletedObjects.Add(tombstone);
        using var stream = new MemoryStream();
        new KdbxWriter(source).WriteTo(stream);
        stream.Position = 0;
        using var target = new KdbxDatabase(SyntheticKey(keyMode));
        new KdbxReader(target).ReadFrom(stream);
        Assert.Equal(format == KdbxFormat.Kdbx3 ? "3.1" : "4." + minor, target.Version.ToString());
        var resultGroup = Assert.Single(target.RootGroup.Groups);
        Assert.Equal(previousParentUuid, resultGroup.PreviousParentGroupUuid);
        var result = Assert.Single(resultGroup.Entries);
        Assert.Equal(previousParentUuid, result.PreviousParentGroupUuid);
        Assert.Equal(entry.Password, result.Password);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(result.Binaries).Data);
        Assert.Equal(tombstone.Uuid, Assert.Single(target.Metadata.DeletedObjects).Uuid);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("unknown")]
    [InlineData("length")]
    [InlineData("terminator")]
    [InlineData("missing")]
    public void RejectsMalformedOuterHeaders(string mutation)
    {
        using var header = KdbxHeader.CreateNew();
        using var output = new MemoryStream();
        header.Write(output);
        byte[] bytes = output.ToArray();
        // The first field begins after the 12-byte signature and version.
        int first = 12;
        int firstLength = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(first + 1, 4)));
        int fieldSize = 5 + firstLength;
        int end = bytes.Length - 9;
        byte[] invalid = mutation switch
        {
            "duplicate" => [.. bytes[..end], .. bytes[first..(first + fieldSize)], .. bytes[end..]],
            "unknown" => Mutate(bytes, first, 99),
            "length" => Mutate(bytes, first + 1, 15),
            "terminator" => Mutate(bytes, bytes.Length - 1, 0),
            "missing" => [.. bytes[..first], .. bytes[(first + fieldSize)..]],
            _ => throw new ArgumentOutOfRangeException(nameof(mutation))
        };
        using var reader = new BinaryReader(new MemoryStream(invalid));
        Assert.ThrowsAny<InvalidDataException>(() => KdbxHeader.Read(reader));
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("short")]
    [InlineData("trailing")]
    [InlineData("boolean")]
    public void RejectsMalformedVariantMaps(string mutation)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
        {
            writer.Write((ushort)0x0100);
            void Item()
            {
                writer.Write((byte)(mutation == "boolean" ? 0x08 : 0x04));
                writer.Write(1u);
                writer.Write((byte)'x');
                byte[] value = mutation == "short" ? [1] : mutation == "boolean" ? [2] : [1, 0, 0, 0];
                writer.Write((uint)value.Length);
                writer.Write(value);
            }
            Item();
            if (mutation == "duplicate") Item();
            writer.Write((byte)0);
            if (mutation == "trailing") writer.Write((byte)1);
        }
        Assert.Throws<InvalidDataException>(() => VariantMap.Read(stream.ToArray()));
    }

    [Theory]
    [InlineData("V")]
    [InlineData("P")]
    [InlineData("M")]
    [InlineData("I")]
    public void RejectsUnsafeArgonParametersBeforeDerivation(string field)
    {
        using var header = KdbxHeader.CreateNew();
        using var output = new MemoryStream();
        header.Write(output);
        byte[] bytes = output.ToArray();
        using var reader = new BinaryReader(new MemoryStream(bytes, writable: true));
        reader.BaseStream.Position = 12;
        while (true)
        {
            byte id = reader.ReadByte();
            int size = checked((int)reader.ReadUInt32());
            long end = reader.BaseStream.Position + size;
            if (id == 11) break;
            reader.BaseStream.Position = end;
        }
        Assert.Equal((ushort)0x0100, reader.ReadUInt16());
        while (true)
        {
            byte type = reader.ReadByte();
            Assert.NotEqual((byte)0, type);
            string key = Encoding.UTF8.GetString(reader.ReadBytes(checked((int)reader.ReadUInt32())));
            int size = checked((int)reader.ReadUInt32());
            long position = reader.BaseStream.Position;
            if (key == field)
            {
                if (field == "V" || field == "P") BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)position, size), 0);
                else BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan((int)position, size), ulong.MaxValue);
                break;
            }
            reader.BaseStream.Position = position + size;
        }
        using var parsed = KdbxHeader.Read(new BinaryReader(new MemoryStream(bytes)));
        Assert.ThrowsAny<Exception>(() => parsed.CreateKdf());
    }

    [Fact]
    public void RejectsModifiedV3HeaderHash()
    {
        using var lifetime = new IKdfLifetime(KdbxExportKeyDerivation.Aes);
        using var db = KdbxDatabase.Create("synthetic-profile", new Settings
        {
            Format = KdbxFormat.Kdbx3, Cipher = CipherAlgorithm.Aes256Cbc, Kdf = lifetime.Kdf
        });
        db.HeaderComment = "synthetic-comment";
        using var stream = new MemoryStream();
        new KdbxWriter(db).WriteTo(stream);
        byte[] bytes = stream.ToArray();
        int index = bytes.AsSpan().IndexOf("synthetic-comment"u8);
        Assert.True(index >= 0);
        bytes[index] = (byte)'S';
        using var target = new KdbxDatabase(new CompositeKey("synthetic-profile"));
        Assert.Throws<InvalidDataException>(() => new KdbxReader(target).ReadFrom(new MemoryStream(bytes)));
    }

    [Fact]
    public void ProtectedValuesFollowDocumentOrderEvenWhenHistoryComesFirst()
    {
        byte[] key = new byte[64];
        using var encrypt = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, key.ToArray());
        string Protect(string value)
        {
            byte[] plain = Encoding.UTF8.GetBytes(value);
            byte[] cipher = encrypt.Process(plain);
            try { return Convert.ToBase64String(cipher); }
            finally { CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(cipher); }
        }
        var previous = new XElement("Entry", Field("Password", Protect("old-synthetic")));
        var current = new XElement("Entry", new XElement("History", previous), Field("Password", Protect("new-synthetic")));
        using var db = new KdbxDatabase();
        using var decrypt = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, key.ToArray());
        using var xml = Xml(new XElement("Group", current));
        new KdbxXmlReader(db, decrypt, true).ReadFrom(xml);
        var entry = Assert.Single(db.RootGroup.Entries);
        Assert.Equal("new-synthetic", entry.Password);
        Assert.Equal("old-synthetic", Assert.Single(entry.History).Password);
    }

    [Theory]
    [InlineData("string")]
    [InlineData("binary")]
    [InlineData("unknown-protected")]
    public void RejectsInvalidEntryProperties(string kind)
    {
        XElement entry = kind switch
        {
            "string" => new XElement("Entry", Field("Title", "a", false), Field("Title", "b", false)),
            "binary" => new XElement("Entry", new XElement("Binary", new XElement("Key", "a"),
                new XElement("Value", new XAttribute("Ref", "2")))),
            _ => new XElement("Entry", new XElement("Other", new XAttribute("Protected", "True"), "AA=="))
        };
        using var db = new KdbxDatabase();
        using var ps = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, new byte[64]);
        using var xml = Xml(new XElement("Group", entry));
        Assert.Throws<InvalidDataException>(() => new KdbxXmlReader(db, ps, true).ReadFrom(xml));
    }

    [Theory]
    [InlineData("null", null)]
    [InlineData("True", true)]
    [InlineData("False", false)]
    public void ReadsKeePassInheritedGroupRules(string value, bool? expected)
    {
        using var db = new KdbxDatabase();
        using var ps = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, new byte[64]);
        using var xml = Xml(new XElement("Group", new XElement("EnableAutoType", value), new XElement("EnableSearching", value)));
        new KdbxXmlReader(db, ps, true).ReadFrom(xml);
        Assert.Equal(expected, db.RootGroup.EnableAutoType);
        Assert.Equal(expected, db.RootGroup.EnableSearching);
    }

    [Fact]
    public void CountsUnknownPropertiesWithoutExposingTheirValues()
    {
        using var lifetime = new IKdfLifetime(KdbxExportKeyDerivation.Aes);
        using var db = KdbxDatabase.CreateWithKey(SyntheticKey(0), new Settings
        {
            Format = KdbxFormat.Kdbx4,
            Kdbx4MinorVersion = 1,
            Kdf = lifetime.Kdf
        });
        using var ps = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, new byte[64]);
        using var xml = Xml(new XElement("Group", new XElement("Entry", new XElement("QualityCheck", "False"),
            new XElement("CustomData", new XElement("Item", new XElement("Key", "synthetic"),
                new XElement("Value", "synthetic"), new XElement("LastModificationTime", "synthetic"))),
            new XElement("UnknownPluginProperty", new XElement("Value", "synthetic")), new XAttribute("unknown", "synthetic"))));
        new KdbxXmlReader(db, ps, true).ReadFrom(xml);
        Assert.False(Assert.Single(db.RootGroup!.Entries).QualityCheck);
        Assert.Equal(3, db.Metadata.UnrepresentedPropertyCount);
    }

    [Fact]
    public void RejectsKdbx41QualityCheckInEarlierProfiles()
    {
        using var lifetime = new IKdfLifetime(KdbxExportKeyDerivation.Aes);
        using var db = KdbxDatabase.CreateWithKey(SyntheticKey(0), new Settings
        {
            Format = KdbxFormat.Kdbx4,
            Kdbx4MinorVersion = 0,
            Kdf = lifetime.Kdf
        });
        using var ps = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, new byte[64]);
        XElement entry = new("Entry", new XElement("QualityCheck", "False"));
        using var xml = Xml(new XElement("Group", entry));

        var error = Assert.Throws<InvalidDataException>(() => new KdbxXmlReader(db, ps, true).ReadFrom(xml));
        Assert.Contains("4.1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsMetadataCustomDataTimestampInKdbx40()
    {
        using var lifetime = new IKdfLifetime(KdbxExportKeyDerivation.Aes);
        using var db = KdbxDatabase.CreateWithKey(SyntheticKey(0), new Settings
        {
            Format = KdbxFormat.Kdbx4,
            Kdbx4MinorVersion = 0,
            Kdf = lifetime.Kdf
        });
        using var ps = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, new byte[64]);
        using var xml = Xml(new XElement("Group"), new XElement("Meta", new XElement("CustomData",
            new XElement("Item", new XElement("Key", "synthetic"), new XElement("Value", "value"),
                new XElement("LastModificationTime", "2026-12-23T10:11:12Z")))));
        var error = Assert.Throws<InvalidDataException>(() => new KdbxXmlReader(db, ps, true).ReadFrom(xml));
        Assert.Contains("4.1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReportsAttachmentDatesForCurrentAndHistoricalEntries()
    {
        string path = Path.Combine(Path.GetTempPath(), "sqlitepass-synthetic-" + Guid.NewGuid().ToString("N") + ".kdbx");
        using var lifetime = new IKdfLifetime(KdbxExportKeyDerivation.Aes);
        using var db = KdbxDatabase.CreateWithKey(SyntheticKey(0), new Settings { Kdf = lifetime.Kdf });
        var entry = new Entry { Title = "Synthetic" };
        entry.Binaries.Add(new EntryBinary { Name = "current", Data = [1] });
        var previous = new Entry { Uuid = entry.Uuid, Title = "Previous" };
        previous.Binaries.Add(new EntryBinary { Name = "previous", Data = [2] });
        entry.History.Add(previous);
        db.RootGroup.AddEntry(entry);
        try
        {
            using (var stream = File.Create(path)) new KdbxWriter(db).WriteTo(stream);
            using var plan = await KdbxImportService.ReadAsync(path, "synthetic-profile");
            Assert.Contains(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedAttachmentDates" && item.Count == 2);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static CompositeKey SyntheticKey(int mode)
    {
        var key = new CompositeKey();
        if (mode != 1) key.AddPassword("synthetic-profile");
        if (mode != 0) key.AddKeyFile(new byte[32]);
        return key;
    }

    private static XElement Field(string key, string value, bool protect = true) =>
        new("String", new XElement("Key", key), new XElement("Value", protect ? new XAttribute("Protected", "True") : null, value));

    private static MemoryStream Xml(XElement group, XElement? meta = null)
    {
        var document = new XDocument(new XElement("KeePassFile", meta ?? new XElement("Meta"), new XElement("Root", group)));
        return new MemoryStream(Encoding.UTF8.GetBytes(document.ToString()));
    }

    private static byte[] Mutate(byte[] source, int index, byte value)
    {
        byte[] copy = source.ToArray();
        copy[index] = value;
        return copy;
    }

    private sealed class IKdfLifetime : IDisposable
    {
        public IKdf Kdf { get; }
        public IKdfLifetime(KdbxExportKeyDerivation derivation) => Kdf = derivation switch
        {
            KdbxExportKeyDerivation.Aes => new AesKdf(new byte[32], 1),
            KdbxExportKeyDerivation.Argon2d => new Argon2Kdf(new byte[32], 1, 32, 1, Argon2Type.D),
            _ => new Argon2Kdf(new byte[32], 1, 32, 1, Argon2Type.Id)
        };
        public void Dispose() => (Kdf as IDisposable)?.Dispose();
    }
}
