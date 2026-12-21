using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed class VaultFileImportPlan : IDisposable
{
    private List<PwEntry>? _entries;
    private string _rootGroupNotes;

    internal VaultFileImportPlan(List<PwEntry> entries, IReadOnlyList<string>? templatesGroupPath = null,
        bool templatesGroupReferenceUnsupported = false, bool? rootEnableAutoType = null, bool? rootEnableSearching = null,
        IReadOnlyList<VaultImportGroup>? groups = null, string rootGroupNotes = "")
    {
        _entries = entries;
        TemplatesGroupPath = templatesGroupPath;
        TemplatesGroupReferenceUnsupported = templatesGroupReferenceUnsupported;
        RootEnableAutoType = rootEnableAutoType;
        RootEnableSearching = rootEnableSearching;
        Groups = groups ?? [];
        _rootGroupNotes = rootGroupNotes;
    }

    public IReadOnlyList<PwEntry> Entries => _entries ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));
    public IReadOnlyList<string>? TemplatesGroupPath { get; }
    public bool TemplatesGroupReferenceUnsupported { get; }
    public bool? RootEnableAutoType { get; }
    public bool? RootEnableSearching { get; }
    public IReadOnlyList<VaultImportGroup> Groups { get; }
    public string RootGroupNotes => _rootGroupNotes;

    public List<PwEntry> TakeEntries() =>
        Interlocked.Exchange(ref _entries, null) ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));

    public void Dispose()
    {
        var entries = Interlocked.Exchange(ref _entries, null);
        if (entries != null)
        {
            foreach (var entry in entries) entry.ClearSecrets();
            entries.Clear();
        }
        foreach (VaultImportGroup group in Groups) group.ClearNotes();
        _rootGroupNotes = string.Empty;
    }
}
