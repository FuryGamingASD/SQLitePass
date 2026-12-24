using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed class VaultFileImportPlan : IDisposable
{
    private List<PwEntry>? _entries;
    private List<PwCustomIcon>? _customIcons;
    private KeePassXmlImportMetadata? _sourceMetadata;
    private string _rootGroupNotes;
    private string _rootGroupTags;

    internal VaultFileImportPlan(List<PwEntry> entries, IReadOnlyList<string>? templatesGroupPath = null,
        bool templatesGroupReferenceUnsupported = false, bool? rootEnableAutoType = null, bool? rootEnableSearching = null,
        IReadOnlyList<VaultImportGroup>? groups = null, string rootGroupNotes = "",
        IReadOnlyList<PwCustomIcon>? customIcons = null, string rootGroupTags = "",
        KeePassXmlImportMetadata? sourceMetadata = null)
    {
        _entries = entries;
        _customIcons = customIcons?.ToList() ?? [];
        TemplatesGroupPath = templatesGroupPath;
        TemplatesGroupReferenceUnsupported = templatesGroupReferenceUnsupported;
        RootEnableAutoType = rootEnableAutoType;
        RootEnableSearching = rootEnableSearching;
        Groups = groups ?? [];
        _rootGroupNotes = rootGroupNotes;
        _rootGroupTags = rootGroupTags ?? string.Empty;
        _sourceMetadata = sourceMetadata;
    }

    public IReadOnlyList<PwEntry> Entries => _entries ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));
    public IReadOnlyList<PwCustomIcon> CustomIcons => _customIcons ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));
    public IReadOnlyList<string>? TemplatesGroupPath { get; }
    public bool TemplatesGroupReferenceUnsupported { get; }
    public bool? RootEnableAutoType { get; }
    public bool? RootEnableSearching { get; }
    public IReadOnlyList<VaultImportGroup> Groups { get; }
    public string RootGroupNotes => _rootGroupNotes;
    public string RootGroupTags => _rootGroupTags;
    public KeePassXmlImportMetadata? SourceMetadata => _sourceMetadata;

    public List<PwEntry> TakeEntries() =>
        Interlocked.Exchange(ref _entries, null) ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));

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
        var icons = Interlocked.Exchange(ref _customIcons, null);
        if (icons != null)
        {
            foreach (PwCustomIcon icon in icons) icon.Clear();
            icons.Clear();
        }
        foreach (VaultImportGroup group in Groups) { group.ClearNotes(); group.ClearTags(); }
        _rootGroupNotes = string.Empty;
        _rootGroupTags = string.Empty;
        var sourceMetadata = Interlocked.Exchange(ref _sourceMetadata, null);
        sourceMetadata?.Dispose();
    }
}
