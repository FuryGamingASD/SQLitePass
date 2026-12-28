using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed class VaultFileImportPlan : IDisposable
{
    private List<PwEntry>? _entries;
    private List<PwEntry>? _recycleBinEntries;
    private readonly IReadOnlyList<VaultImportGroup> _recycleBinGroups;
    private List<PwCustomIcon>? _customIcons;
    private KeePassXmlImportMetadata? _sourceMetadata;
    private string _rootGroupNotes;
    private string _rootGroupTags;
    private Dictionary<string, string> _rootGroupCustomData;

    internal VaultFileImportPlan(List<PwEntry> entries, IReadOnlyList<string>? templatesGroupPath = null,
        bool templatesGroupReferenceUnsupported = false, bool? rootEnableAutoType = null, bool? rootEnableSearching = null,
        IReadOnlyList<VaultImportGroup>? groups = null, string rootGroupNotes = "",
        IReadOnlyList<PwCustomIcon>? customIcons = null, string rootGroupTags = "",
        KeePassXmlImportMetadata? sourceMetadata = null,
        IReadOnlyDictionary<string, string>? rootGroupCustomData = null,
        IReadOnlyList<PwEntry>? recycleBinEntries = null, IReadOnlyList<VaultImportGroup>? recycleBinGroups = null,
        int unsupportedXml1Fields = 0, int unsupportedXml2Fields = 0, bool sourceDatabaseSettingsNotApplied = false)
    {
        SourceDatabaseSettingsNotApplied = sourceDatabaseSettingsNotApplied;
        UnsupportedXml1Fields = unsupportedXml1Fields;
        UnsupportedXml2Fields = unsupportedXml2Fields;
        _entries = entries;
        _recycleBinEntries = recycleBinEntries?.ToList() ?? [];
        _recycleBinGroups = recycleBinGroups ?? [];
        _customIcons = customIcons?.ToList() ?? [];
        TemplatesGroupPath = templatesGroupPath;
        TemplatesGroupReferenceUnsupported = templatesGroupReferenceUnsupported;
        RootEnableAutoType = rootEnableAutoType;
        RootEnableSearching = rootEnableSearching;
        Groups = groups ?? [];
        _rootGroupNotes = rootGroupNotes;
        _rootGroupTags = rootGroupTags ?? string.Empty;
        _rootGroupCustomData = rootGroupCustomData is null ? new(StringComparer.Ordinal) :
            new Dictionary<string, string>(rootGroupCustomData, StringComparer.Ordinal);
        _sourceMetadata = sourceMetadata;
    }

    public bool SourceDatabaseSettingsNotApplied { get; }
    public int UnsupportedXml1Fields { get; }
    public int UnsupportedXml2Fields { get; }
    public IReadOnlyList<PwEntry> Entries => _entries ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));
    public IReadOnlyList<PwEntry> RecycleBinEntries => _recycleBinEntries ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));
    public IReadOnlyList<VaultImportGroup> RecycleBinGroups => _recycleBinGroups;
    public IReadOnlyList<PwCustomIcon> CustomIcons => _customIcons ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));
    public IReadOnlyList<string>? TemplatesGroupPath { get; }
    public bool TemplatesGroupReferenceUnsupported { get; }
    public bool? RootEnableAutoType { get; }
    public bool? RootEnableSearching { get; }
    public IReadOnlyList<VaultImportGroup> Groups { get; }
    public string RootGroupNotes => _rootGroupNotes;
    public string RootGroupTags => _rootGroupTags;
    public IReadOnlyDictionary<string, string> RootGroupCustomData => _rootGroupCustomData;
    public KeePassXmlImportMetadata? SourceMetadata => _sourceMetadata;

    public List<PwEntry> TakeEntries() =>
        Interlocked.Exchange(ref _entries, null) ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));

    public List<PwEntry> TakeRecycleBinEntries() =>
        Interlocked.Exchange(ref _recycleBinEntries, null) ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));

    public List<PwCustomIcon> TakeCustomIcons() =>
        Interlocked.Exchange(ref _customIcons, null) ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));

    public KeePassXmlImportMetadata? TakeSourceMetadata() => Interlocked.Exchange(ref _sourceMetadata, null);

    public void Dispose()
    {
        var entries = Interlocked.Exchange(ref _entries, null);
        if (entries != null)
        {
            foreach (var entry in entries) entry.ClearSecrets();
            entries.Clear();
        }
        var recycleBinEntries = Interlocked.Exchange(ref _recycleBinEntries, null);
        if (recycleBinEntries != null)
        {
            foreach (var entry in recycleBinEntries) entry.ClearSecrets();
            recycleBinEntries.Clear();
        }
        var icons = Interlocked.Exchange(ref _customIcons, null);
        if (icons != null)
        {
            foreach (PwCustomIcon icon in icons) icon.Clear();
            icons.Clear();
        }
        foreach (VaultImportGroup group in Groups) { group.ClearNotes(); group.ClearTags(); group.ClearCustomData(); }
        foreach (VaultImportGroup group in _recycleBinGroups) { group.ClearNotes(); group.ClearTags(); group.ClearCustomData(); }
        _rootGroupNotes = string.Empty;
        _rootGroupTags = string.Empty;
        _rootGroupCustomData.Clear();
        var sourceMetadata = Interlocked.Exchange(ref _sourceMetadata, null);
        sourceMetadata?.Dispose();
    }
}
