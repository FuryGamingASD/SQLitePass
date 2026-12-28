using System;
using System.Text.Json.Serialization;
using System.Collections.Generic;
using System.Linq;

namespace SQLitePass.Core.Models
{
    public class VaultMetadata
    {
        public const int DefaultHistoryMaxItems = 10;
        public const long DefaultHistoryMaxSize = 6L * 1024 * 1024;
        public const int MaximumVaultNameLength = 1024;
        public const int MaximumDescriptionLength = 16_384;
        public const int MaximumKeePassDeletedObjects = 100_000;
        public const int MaximumKeePassPublicCustomDataBytes = 1 * 1024 * 1024;
        public const int MaximumKeePassHeaderCommentLength = 16_384;

        public Guid VaultId { get; set; } = Guid.NewGuid();
        public int FormatVersion { get; set; } = 2;
        public Guid KeyEpoch { get; set; } = Guid.NewGuid();
        public Guid? RootGroupId { get; set; }
        public Guid? RecycleBinGroupId { get; set; }
        public bool UsesKeyFile { get; set; }
        public string VaultName { get; set; } = "SQLitePass Vault";
        // The serialized value stays encrypted because the metadata header itself is readable.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DescriptionProtected { get; set; }
        [JsonIgnore]
        public string Description { get; set; } = string.Empty;
        // The serialized value stays encrypted because the metadata header itself is readable.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DefaultUserNameProtected { get; set; }
        [JsonIgnore]
        public string DefaultUserName { get; set; } = string.Empty;
        // The serialized value stays encrypted because the metadata header itself is readable.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CustomIconsProtected { get; set; }
        [JsonIgnore]
        public List<PwCustomIcon> CustomIcons { get; } = [];
        public string SaltBase64 { get; set; } = string.Empty;
        public int KdfIterations { get; set; } = 3;
        public int KdfMemoryKb { get; set; } = 64 * 1024; // 64 MB
        public int KdfParallelism { get; set; } = 2;
        public string VerificationCanary { get; set; } = string.Empty;
        public bool EncryptUsernameUrl { get; set; } = true;
        /// <summary>Optional KeePass global MemoryProtection defaults preserved at the KDBX boundary.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public PwStandardFieldProtection? KeePassMemoryProtection { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? KeePassGenerator { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? KeePassMaintenanceHistoryDays { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? KeePassDatabaseColor { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? KeePassDatabaseNameChanged { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? KeePassDatabaseDescriptionChanged { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? KeePassSettingsChanged { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? KeePassLastSelectedGroupId { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? KeePassLastTopVisibleGroupId { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? KeePassLastSelectedEntryId { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? KeePassLastTopVisibleEntryId { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? KeePassMasterKeyChanged { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? KeePassMasterKeyChangeRec { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? KeePassMasterKeyChangeForce { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool KeePassMasterKeyChangeForceOnce { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? KeePassDefaultUserNameChanged { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? KeePassRecycleBinChanged { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? KeePassEntryTemplatesGroupChanged { get; set; }
        /// <summary>Optional KeePass recycle-bin switch preserved at the KDBX boundary.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? KeePassRecycleBinEnabled { get; set; }
        /// <summary>Optional KeePass global Meta/CustomData preserved at the KDBX/XML boundary.</summary>
        public Dictionary<string, string> KeePassCustomData { get; set; } = new(StringComparer.Ordinal);
        /// <summary>Optional KeePass modification times for global Meta/CustomData items.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, DateTime>? KeePassCustomDataModificationTimes { get; set; }
        /// <summary>Optional KeePass deletion tombstones preserved at the KDBX/XML boundary.</summary>
        public List<KeePassDeletedObject> KeePassDeletedObjects { get; set; } = [];
        /// <summary>Opaque KDBX 4 PublicCustomData VariantMap bytes preserved by the boundary.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public byte[]? KeePassPublicCustomData { get; set; }
        /// <summary>Optional KDBX outer-header comment preserved at the interchange boundary.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? KeePassHeaderComment { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        // Null represents the KeePass-compatible defaults while keeping older authenticated
        // Format 2 metadata byte-for-byte canonical when it is deserialized and reserialized.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? HistoryMaxItems { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? HistoryMaxSize { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool UseKeePassHistorySize { get; set; }

        [JsonIgnore]
        public int EffectiveHistoryMaxItems => HistoryMaxItems ?? DefaultHistoryMaxItems;
        [JsonIgnore]
        public long EffectiveHistoryMaxSize => HistoryMaxSize ?? DefaultHistoryMaxSize;

        public static void ValidateHistoryRetention(int maxItems, long maxSize)
        {
            if (maxItems < -1)
                throw new ArgumentOutOfRangeException(nameof(maxItems), "Il numero massimo di revisioni deve essere almeno -1.");
            if (maxSize < -1)
                throw new ArgumentOutOfRangeException(nameof(maxSize), "La dimensione massima della cronologia deve essere almeno -1.");
        }

        public static int? NormalizeHistoryMaxItems(int maxItems) =>
            maxItems == DefaultHistoryMaxItems ? null : maxItems;

        public static long? NormalizeHistoryMaxSize(long maxSize) =>
            maxSize == DefaultHistoryMaxSize ? null : maxSize;

        public static void ValidateKeePassMemoryProtection(PwStandardFieldProtection? protection)
        {
            if (protection is { } value && (value & ~PwStandardFieldProtection.All) != 0)
                throw new ArgumentOutOfRangeException(nameof(protection), "I flag MemoryProtection KeePass non sono validi.");
        }

        public static void ValidateKeePassDatabaseProvenance(string? generator, DateTime? masterKeyChanged, int? masterKeyChangeRec,
            int? masterKeyChangeForce = null, int? maintenanceHistoryDays = null, string? databaseColor = null)
        {
            if (generator?.Length > 1024)
                throw new ArgumentOutOfRangeException(nameof(generator), "Il Generator KeePass supera 1.024 unità UTF-16.");
            if (maintenanceHistoryDays is < 0)
                throw new ArgumentOutOfRangeException(nameof(maintenanceHistoryDays), "MaintenanceHistoryDays KeePass non può essere negativo.");
            PwEntry.ValidateColor(databaseColor, nameof(databaseColor));
            if (masterKeyChangeRec is < -1)
                throw new ArgumentOutOfRangeException(nameof(masterKeyChangeRec), "MasterKeyChangeRec non può essere inferiore a -1.");
            if (masterKeyChangeForce is < -1)
                throw new ArgumentOutOfRangeException(nameof(masterKeyChangeForce), "MasterKeyChangeForce non può essere inferiore a -1.");
        }

        public static void ValidateKeePassDeletedObjects(IReadOnlyCollection<KeePassDeletedObject>? deletedObjects)
        {
            if (deletedObjects is null) return;
            if (deletedObjects.Count > MaximumKeePassDeletedObjects)
                throw new ArgumentOutOfRangeException(nameof(deletedObjects), $"KeePass DeletedObjects supera {MaximumKeePassDeletedObjects} elementi.");

            var uuids = new HashSet<Guid>();
            foreach (KeePassDeletedObject? deleted in deletedObjects)
            {
                if (deleted is null || deleted.Uuid == Guid.Empty || deleted.DeletedAt == default ||
                    !uuids.Add(deleted.Uuid))
                    throw new ArgumentException("KeePass DeletedObjects contiene un tombstone nullo, invalido o duplicato.", nameof(deletedObjects));
            }
        }

        public static void ValidateKeePassPublicCustomData(byte[]? publicCustomData)
        {
            if (publicCustomData is { Length: > MaximumKeePassPublicCustomDataBytes })
                throw new ArgumentOutOfRangeException(nameof(publicCustomData), $"KeePass PublicCustomData supera {MaximumKeePassPublicCustomDataBytes} byte.");
        }

        public static void ValidateKeePassHeaderComment(string? comment)
        {
            if (comment is null) return;
            if (comment.Length > MaximumKeePassHeaderCommentLength ||
                comment.Any(character => char.IsControl(character) && character is not '\r' and not '\n' and not '\t'))
                throw new ArgumentOutOfRangeException(nameof(comment), $"Il commento header KeePass supera {MaximumKeePassHeaderCommentLength} caratteri o contiene caratteri di controllo non ammessi.");
        }
    }
}
