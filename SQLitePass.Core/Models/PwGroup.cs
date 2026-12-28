using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SQLitePass.Core.Models
{
    public class PwGroup : INotifyPropertyChanged
    {
        public const int MaximumNameLength = 256;
        public const int MaximumNotesLength = 1_048_576;
        public const int MaximumTagsLength = 4096;
        private string _name = string.Empty;
        private string _notes = string.Empty;
        private string _tags = string.Empty;
        private int _iconIndex = 48; // Default folder icon
        private bool _isExpanded = true;
        private bool _isSelected;
        private int _sortOrder = 0;
        private string? _defaultAutoTypeSequence;
        private bool? _enableAutoType;
        private bool? _enableSearching;

        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid? ParentId { get; set; }
        public Guid CustomIconUuid { get; set; }
        /// <summary>Optional source KeePass UUID retained for KDBX boundary round-trips.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Guid? KeePassUuid { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Guid? KeePassPreviousParentGroupUuid { get; set; }
        /// <summary>Optional KeePass UUID of the last visible direct child entry in this group.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Guid? KeePassLastTopVisibleEntryId { get; set; }
        public long Revision { get; set; }
        public bool IsRecycleBin { get; set; }
        public bool IsRoot { get; set; }
        public bool IsEntryTemplatesGroup { get; set; }
        public PwGroup DeepClone()
        {
            var copy = new PwGroup
            {
                Id = Id, ParentId = ParentId, CustomIconUuid = CustomIconUuid, Revision = Revision, IsRecycleBin = IsRecycleBin, IsRoot = IsRoot,
                KeePassUuid = KeePassUuid,
                KeePassPreviousParentGroupUuid = KeePassPreviousParentGroupUuid,
                KeePassLastTopVisibleEntryId = KeePassLastTopVisibleEntryId,
                IsEntryTemplatesGroup = IsEntryTemplatesGroup,
                Name = Name, Notes = Notes, Tags = Tags, IconIndex = IconIndex, IsExpanded = IsExpanded, IsSelected = IsSelected, SortOrder = SortOrder,
                DefaultAutoTypeSequence = DefaultAutoTypeSequence,
                EnableAutoType = EnableAutoType, EnableSearching = EnableSearching,
                CreatedAt = CreatedAt, UpdatedAt = UpdatedAt, LastAccessAt = LastAccessAt,
                ExpiryDate = ExpiryDate, UsageCount = UsageCount, LocationChangedAt = LocationChangedAt
            };
            foreach (var (key, value) in CustomData) copy.CustomData.Add(key, value);
            return copy;
        }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? DefaultAutoTypeSequence
        {
            get => _defaultAutoTypeSequence;
            set => _defaultAutoTypeSequence = string.IsNullOrWhiteSpace(value) ? null : value;
        }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? EnableAutoType
        {
            get => _enableAutoType;
            set => _enableAutoType = value;
        }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? EnableSearching
        {
            get => _enableSearching;
            set => _enableSearching = value;
        }

        public string Name
        {
            get => _name;
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public string Notes
        {
            get => _notes;
            set
            {
                value ??= string.Empty;
                if (_notes != value) { _notes = value; OnPropertyChanged(); }
            }
        }

        public void ClearNotes()
        {
            _notes = string.Empty;
            OnPropertyChanged(nameof(Notes));
            foreach (PwGroup child in Children) child.ClearNotes();
        }

        /// <summary>KeePass 4.1 group tags, stored as the same delimited text used by entry tags.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public string Tags
        {
            get => _tags;
            set
            {
                value ??= string.Empty;
                if (_tags != value) { _tags = value; OnPropertyChanged(); }
            }
        }

        public int SortOrder
        {
            get => _sortOrder;
            set { if (_sortOrder != value) { _sortOrder = value; OnPropertyChanged(); } }
        }

        public int IconIndex
        {
            get => _iconIndex;
            set { if (_iconIndex != value) { _iconIndex = value; OnPropertyChanged(); } }
        }

        public bool IsExpanded
        {
            get => _isExpanded;
            set { if (_isExpanded != value) { _isExpanded = value; OnPropertyChanged(); } }
        }

        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsSelected
        {
            get => _isSelected;
            set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
        }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>KeePass group access timestamp, when supplied by an interchange format.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? LastAccessAt { get; set; }

        /// <summary>KeePass group expiry timestamp; null means the group does not expire.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? ExpiryDate { get; set; }

        /// <summary>KeePass group usage count retained for interchange; SQLitePass does not increment it implicitly.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int UsageCount { get; set; }

        /// <summary>KeePass group move/location timestamp, when supplied by the source format.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? LocationChangedAt { get; set; }

        // Tree navigation
        [System.Text.Json.Serialization.JsonIgnore]
        public ObservableCollection<PwGroup> Children { get; } = new();
        /// <summary>KeePass group CustomData, bounded and exchanged without treating it as a note.</summary>
        public Dictionary<string, string> CustomData { get; } = new(StringComparer.Ordinal);

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public override string ToString() => Name;
    }
}
