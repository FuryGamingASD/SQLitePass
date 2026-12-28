namespace SQLitePass.Core.Models;

/// <summary>Describes a source group path that should exist after an import, including when it has no entries.</summary>
public sealed record VaultImportGroup
{
    public VaultImportGroup(IReadOnlyList<string> Path, string? DefaultAutoTypeSequence = null,
        bool? EnableAutoType = null, bool? EnableSearching = null, string? Notes = null,
        Guid CustomIconUuid = default, DateTime? CreatedAt = null, DateTime? UpdatedAt = null,
        int IconIndex = 0, bool IsExpanded = true, string Tags = "", DateTime? LastAccessAt = null,
        DateTime? ExpiryDate = null, int UsageCount = 0, DateTime? LocationChangedAt = null,
        int? SortOrder = null, IReadOnlyDictionary<string, string>? CustomData = null,
        Guid? SourceKeePassUuid = null, Guid? LastTopVisibleEntrySourceKeePassUuid = null,
        Guid? PreviousParentGroupSourceKeePassUuid = null)
    {
        this.Path = Path;
        this.DefaultAutoTypeSequence = DefaultAutoTypeSequence;
        this.EnableAutoType = EnableAutoType;
        this.EnableSearching = EnableSearching;
        this.Notes = Notes ?? string.Empty;
        this.CustomIconUuid = CustomIconUuid;
        this.CreatedAt = CreatedAt;
        this.UpdatedAt = UpdatedAt;
        this.IconIndex = IconIndex;
        this.IsExpanded = IsExpanded;
        this.Tags = Tags ?? string.Empty;
        this.LastAccessAt = LastAccessAt;
        this.ExpiryDate = ExpiryDate;
        this.UsageCount = UsageCount;
        this.LocationChangedAt = LocationChangedAt;
        this.SortOrder = SortOrder;
        this.CustomData = CustomData is null ? new Dictionary<string, string>(StringComparer.Ordinal) :
            new Dictionary<string, string>(CustomData, StringComparer.Ordinal);
        this.SourceKeePassUuid = SourceKeePassUuid;
        this.LastTopVisibleEntrySourceKeePassUuid = LastTopVisibleEntrySourceKeePassUuid;
        this.PreviousParentGroupSourceKeePassUuid = PreviousParentGroupSourceKeePassUuid;
    }

    public IReadOnlyList<string> Path { get; init; }
    private string? _defaultAutoTypeSequence;
    public string? DefaultAutoTypeSequence { get => _defaultAutoTypeSequence; init => _defaultAutoTypeSequence = value; }
    public bool? EnableAutoType { get; init; }
    public bool? EnableSearching { get; init; }
    public string Notes { get; private set; }
    public Guid CustomIconUuid { get; init; }
    public DateTime? CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public int IconIndex { get; init; }
    public bool IsExpanded { get; init; }
    public string Tags { get; private set; }
    public DateTime? LastAccessAt { get; init; }
    public DateTime? ExpiryDate { get; init; }
    public int UsageCount { get; init; }
    public DateTime? LocationChangedAt { get; init; }
    public int? SortOrder { get; init; }
    public Dictionary<string, string> CustomData { get; init; }
    public Guid? SourceKeePassUuid { get; init; }
    public Guid? LastTopVisibleEntrySourceKeePassUuid { get; init; }
    public Guid? PreviousParentGroupSourceKeePassUuid { get; init; }

    public void Deconstruct(out IReadOnlyList<string> Path, out string? DefaultAutoTypeSequence,
        out bool? EnableAutoType, out bool? EnableSearching)
    {
        Path = this.Path;
        DefaultAutoTypeSequence = this.DefaultAutoTypeSequence;
        EnableAutoType = this.EnableAutoType;
        EnableSearching = this.EnableSearching;
    }

    public void ClearNotes() => Notes = string.Empty;
    public VaultImportGroup DeepClone() => this with
    {
        Path = Path.ToArray(),
        CustomData = new Dictionary<string, string>(CustomData, StringComparer.Ordinal)
    };
    public void ClearTags() => Tags = string.Empty;
    public void ClearCustomData() => CustomData.Clear();
    internal void ClearAutoTypeSequence() => _defaultAutoTypeSequence = null;
}
