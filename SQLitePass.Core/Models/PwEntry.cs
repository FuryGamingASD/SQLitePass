using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SQLitePass.Core.Models
{
    public class PwEntry : INotifyPropertyChanged
    {
        public const int MaximumColorLength = 7;
        private string _title = string.Empty;
        private string _userName = string.Empty;
        private string _password = string.Empty;
        private string _url = string.Empty;
        private string _overrideUrl = string.Empty;
        private string _notes = string.Empty;
        private string _tags = string.Empty;
        private string _foregroundColor = string.Empty;
        private string _backgroundColor = string.Empty;
        private int _iconIndex = 0;
        private DateTime? _expiryDate;
        private DateTime? _locationChangedAt;
        private int _usageCount;
        private bool _autoTypeEnabled = true;
        private string _autoTypeSequence = string.Empty;
        private int _autoTypeDataTransferObfuscation;
        private bool _autoTypeUseKeePassModifiers;
        private bool _autoTypeUseKeePassEnterAlias;
        private DateTime _createdAt = DateTime.UtcNow;
        private DateTime _updatedAt = DateTime.UtcNow;
        private DateTime _lastAccessAt = DateTime.UtcNow;

        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid GroupId { get; set; }
        public Guid CustomIconUuid { get; set; }
        public long Revision { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public int? SourceItemType { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public bool HasLoadedDetails { get; private set; } = true;
        internal void MarkAsOverview() => HasLoadedDetails = false;
        internal void MarkDetailsLoaded() => HasLoadedDetails = true;
        internal int? GridPasswordLength { get; set; }
        internal int? GridAutoTypeSequenceLength { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public bool HasPassword => (GridPasswordLength ?? Password?.Length ?? 0) > 0;
        [System.Text.Json.Serialization.JsonIgnore]
        public string? SourceGroupPath { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string? SourceDatabasePath { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public Guid? SourceKeePassUuid { get; set; }
        /// <summary>Optional source KeePass UUID retained for KDBX boundary round-trips.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Guid? KeePassUuid { get; set; }
        /// <summary>Optional authenticated KeePass direct-entry order. Missing legacy values use the documented deterministic fallback.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public int? KeePassSortOrder { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Guid? KeePassPreviousParentGroupUuid { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? KeePassQualityCheck { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public IReadOnlyList<string>? SourceGroupSegments { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public IReadOnlyList<string?>? SourceGroupDefaultAutoTypeSequences { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public IReadOnlyList<bool?>? SourceGroupAutoTypeRules { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public IReadOnlyList<bool?>? SourceGroupSearchRules { get; set; }

        public string Title
        {
            get => _title;
            set { if (_title != value) { _title = value; OnPropertyChanged(); } }
        }

        public string UserName
        {
            get => _userName;
            set { if (_userName != value) { _userName = value; OnPropertyChanged(); } }
        }

        public string Password
        {
            get => _password;
            set { if (_password != value) { _password = value; OnPropertyChanged(); } }
        }

        public string Url
        {
            get => _url;
            set { if (_url != value) { _url = value; OnPropertyChanged(); } }
        }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public string OverrideUrl
        {
            get => _overrideUrl;
            set { value ??= string.Empty; if (_overrideUrl != value) { _overrideUrl = value; OnPropertyChanged(); } }
        }

        public string Notes
        {
            get => _notes;
            set { if (_notes != value) { _notes = value; OnPropertyChanged(); } }
        }

        public string Tags
        {
            get => _tags;
            set { if (_tags != value) { _tags = value; OnPropertyChanged(); } }
        }

        /// <summary>KeePass entry foreground color in #RRGGBB form, when configured.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public string ForegroundColor
        {
            get => _foregroundColor;
            set => _foregroundColor = value ?? string.Empty;
        }

        /// <summary>KeePass entry background color in #RRGGBB form, when configured.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public string BackgroundColor
        {
            get => _backgroundColor;
            set => _backgroundColor = value ?? string.Empty;
        }

        public static void ValidateColor(string? value, string fieldName)
        {
            value ??= string.Empty;
            if (value.Length == 0) return;
            if (value.Length != MaximumColorLength || value[0] != '#' || value[1..].Any(character => !Uri.IsHexDigit(character)))
                throw new InvalidDataException($"{fieldName} deve essere vuoto oppure un colore #RRGGBB.");
        }

        public int IconIndex
        {
            get => _iconIndex;
            set { if (_iconIndex != value) { _iconIndex = value; OnPropertyChanged(); } }
        }

        public DateTime? ExpiryDate
        {
            get => _expiryDate;
            set { if (_expiryDate != value) { _expiryDate = value; OnPropertyChanged(); } }
        }

        /// <summary>KeePass usage count retained for KDBX interchange; SQLitePass does not increment it implicitly.</summary>
        public int UsageCount
        {
            get => _usageCount;
            set { if (_usageCount != value) { _usageCount = value; OnPropertyChanged(); } }
        }

        /// <summary>KeePass entry move/location timestamp, when supplied by the source format.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public DateTime? LocationChangedAt
        {
            get => _locationChangedAt;
            set { if (_locationChangedAt != value) { _locationChangedAt = value; OnPropertyChanged(); } }
        }

        /// <summary>Optional KeePass protection markers for the five standard string fields.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public PwStandardFieldProtection? StandardFieldProtection { get; set; }

        public bool AutoTypeEnabled
        {
            get => _autoTypeEnabled;
            set { if (_autoTypeEnabled != value) { _autoTypeEnabled = value; OnPropertyChanged(); } }
        }

        public string AutoTypeSequence
        {
            get => _autoTypeSequence;
            set { if (_autoTypeSequence != value) { _autoTypeSequence = value; OnPropertyChanged(); } }
        }

        /// <summary>KeePass Auto-Type DataTransferObfuscation flag. Non-zero enables two-channel transfer.</summary>
        public int AutoTypeDataTransferObfuscation
        {
            get => _autoTypeDataTransferObfuscation;
            set { if (_autoTypeDataTransferObfuscation != value) { _autoTypeDataTransferObfuscation = value; OnPropertyChanged(); } }
        }

        /// <summary>Enables KeePass modifier syntax for this entry's Auto-Type sequences.</summary>
        public bool AutoTypeUseKeePassModifiers
        {
            get => _autoTypeUseKeePassModifiers;
            set { if (_autoTypeUseKeePassModifiers != value) { _autoTypeUseKeePassModifiers = value; OnPropertyChanged(); } }
        }

        /// <summary>Interprets an unescaped tilde as Enter in Auto-Type sequences.</summary>
        public bool AutoTypeUseKeePassEnterAlias
        {
            get => _autoTypeUseKeePassEnterAlias;
            set { if (_autoTypeUseKeePassEnterAlias != value) { _autoTypeUseKeePassEnterAlias = value; OnPropertyChanged(); } }
        }

        public DateTime CreatedAt
        {
            get => _createdAt;
            set { if (_createdAt != value) { _createdAt = value; OnPropertyChanged(); } }
        }

        public DateTime UpdatedAt
        {
            get => _updatedAt;
            set { if (_updatedAt != value) { _updatedAt = value; OnPropertyChanged(); } }
        }

        /// <summary>Legacy/imported timestamp retained for compatibility; not an activity log or a UI usage counter.</summary>
        public DateTime LastAccessAt
        {
            get => _lastAccessAt;
            set { if (_lastAccessAt != value) { _lastAccessAt = value; OnPropertyChanged(); } }
        }

        public ObservableCollection<PwCustomField> CustomFields { get; } = new();
        /// <summary>KeePass entry CustomData, bounded and exchanged without treating it as a custom field.</summary>
        public Dictionary<string, string> CustomData { get; } = new(StringComparer.Ordinal);
        public List<AutoTypeWindowAssociation> AutoTypeAssociations { get; set; } = [];
        public ObservableCollection<PwAttachment> Attachments { get; } = new();
        public ObservableCollection<PwEntryHistory> History { get; } = new();

        /// <summary>
        /// Creates a deep copy of this entry to keep in history before modification.
        /// </summary>
        public PwEntryHistory CreateHistorySnapshot()
        {
            return new PwEntryHistory
            {
                Id = Guid.NewGuid(),
                EntryId = this.Id,
                Title = this.Title,
                UserName = this.UserName,
                Password = this.Password,
                Url = this.Url,
                Notes = this.Notes,
                SnapshotJson = EntrySerialization.Serialize(this, includeHistory: false),
                SavedAt = DateTime.UtcNow
            };
        }

        public PwEntry DeepClone(bool newIdentity = false)
        {
            var copy = EntrySerialization.Deserialize(EntrySerialization.Serialize(this, includeHistory: !newIdentity));
            if (newIdentity)
            {
                copy.Id = Guid.NewGuid(); copy.Revision = 0; copy.History.Clear();
                copy.KeePassUuid = null;
                copy.KeePassSortOrder = null;
                copy.CreatedAt = copy.UpdatedAt = copy.LastAccessAt = DateTime.UtcNow;
                copy.UsageCount = 0; copy.LocationChangedAt = null;
                foreach (var field in copy.CustomFields) { field.Id = Guid.NewGuid(); field.EntryId = copy.Id; }
                foreach (var file in copy.Attachments) { file.Id = Guid.NewGuid(); file.EntryId = copy.Id; file.CreatedAt = copy.CreatedAt; }
            }
            return copy;
        }

        public PwEntry CreateOverview()
        {
            var copy = new PwEntry
            {
                Id = Id, GroupId = GroupId, CustomIconUuid = CustomIconUuid, Revision = Revision, Title = Title, UserName = UserName, Password = Password,
                KeePassUuid = KeePassUuid,
                KeePassSortOrder = KeePassSortOrder,
                KeePassPreviousParentGroupUuid = KeePassPreviousParentGroupUuid,
                KeePassQualityCheck = KeePassQualityCheck,
                Url = Url, OverrideUrl = OverrideUrl, Notes = Notes, Tags = Tags, ForegroundColor = ForegroundColor,
                BackgroundColor = BackgroundColor, IconIndex = IconIndex, ExpiryDate = ExpiryDate,
                UsageCount = UsageCount, LocationChangedAt = LocationChangedAt,
                StandardFieldProtection = StandardFieldProtection,
                AutoTypeEnabled = AutoTypeEnabled, AutoTypeSequence = AutoTypeSequence,
                AutoTypeDataTransferObfuscation = AutoTypeDataTransferObfuscation,
                AutoTypeUseKeePassModifiers = AutoTypeUseKeePassModifiers,
                AutoTypeUseKeePassEnterAlias = AutoTypeUseKeePassEnterAlias,
                CreatedAt = CreatedAt, UpdatedAt = UpdatedAt, LastAccessAt = LastAccessAt
            };
            copy.MarkAsOverview(); return copy;
        }

        // Storage serializes a separate header without cloning attachment buffers or history strings.
        // The child objects are borrowed for this operation and must never be cleared through this copy.
        internal PwEntry CreateStorageCopy()
        {
            if (!HasLoadedDetails) throw new InvalidOperationException("Caricare i dettagli completi prima del salvataggio.");
            var copy = CreateOverview(); copy.HasLoadedDetails = true;
            foreach (var field in CustomFields) copy.CustomFields.Add(field);
            foreach (var pair in CustomData) copy.CustomData.Add(pair.Key, pair.Value);
            copy.AutoTypeAssociations = AutoTypeAssociations;
            foreach (var file in Attachments) copy.Attachments.Add(file);
            foreach (var history in History)
                copy.History.Add(new PwEntryHistory
                {
                    Id = history.Id,
                    EntryId = history.EntryId,
                    Title = history.Title,
                    UserName = history.UserName,
                    Password = history.Password,
                    Url = history.Url,
                    Notes = history.Notes,
                    SnapshotJson = history.SnapshotJson,
                    KeePassSourceSize = history.KeePassSourceSize,
                    SavedAt = history.SavedAt
                });
            return copy;
        }

        public void ClearSecrets()
        {
            GridPasswordLength = GridAutoTypeSequenceLength = null;
            UserName = Password = Url = OverrideUrl = Notes = Tags = ForegroundColor = BackgroundColor = Title = AutoTypeSequence = string.Empty;
            foreach (var association in AutoTypeAssociations) association.Window = association.Sequence = string.Empty;
            AutoTypeAssociations.Clear();
            foreach (var field in CustomFields) field.Value = string.Empty;
            CustomData.Clear();
            foreach (var file in Attachments) System.Security.Cryptography.CryptographicOperations.ZeroMemory(file.Data);
            foreach (var history in History) history.ClearSensitiveValues();
            CustomFields.Clear(); Attachments.Clear(); History.Clear(); SourceDatabasePath = null;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
