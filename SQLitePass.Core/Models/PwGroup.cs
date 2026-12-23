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
        private string _name = string.Empty;
        private string _notes = string.Empty;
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
        public long Revision { get; set; }
        public bool IsRecycleBin { get; set; }
        public bool IsRoot { get; set; }
        public bool IsEntryTemplatesGroup { get; set; }
        public PwGroup DeepClone() => new()
        {
            Id = Id, ParentId = ParentId, CustomIconUuid = CustomIconUuid, Revision = Revision, IsRecycleBin = IsRecycleBin, IsRoot = IsRoot,
            IsEntryTemplatesGroup = IsEntryTemplatesGroup,
            Name = Name, Notes = Notes, IconIndex = IconIndex, IsExpanded = IsExpanded, IsSelected = IsSelected, SortOrder = SortOrder,
            DefaultAutoTypeSequence = DefaultAutoTypeSequence,
            EnableAutoType = EnableAutoType, EnableSearching = EnableSearching,
            CreatedAt = CreatedAt, UpdatedAt = UpdatedAt
        };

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

        // Tree navigation
        [System.Text.Json.Serialization.JsonIgnore]
        public ObservableCollection<PwGroup> Children { get; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public override string ToString() => Name;
    }
}
