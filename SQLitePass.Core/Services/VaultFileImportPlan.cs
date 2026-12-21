using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed class VaultFileImportPlan : IDisposable
{
    private List<PwEntry>? _entries;

    internal VaultFileImportPlan(List<PwEntry> entries, IReadOnlyList<string>? templatesGroupPath = null,
        bool templatesGroupReferenceUnsupported = false)
    {
        _entries = entries;
        TemplatesGroupPath = templatesGroupPath;
        TemplatesGroupReferenceUnsupported = templatesGroupReferenceUnsupported;
    }

    public IReadOnlyList<PwEntry> Entries => _entries ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));
    public IReadOnlyList<string>? TemplatesGroupPath { get; }
    public bool TemplatesGroupReferenceUnsupported { get; }

    public List<PwEntry> TakeEntries() =>
        Interlocked.Exchange(ref _entries, null) ?? throw new ObjectDisposedException(nameof(VaultFileImportPlan));

    public void Dispose()
    {
        var entries = Interlocked.Exchange(ref _entries, null);
        if (entries == null) return;
        foreach (var entry in entries) entry.ClearSecrets();
        entries.Clear();
    }
}
