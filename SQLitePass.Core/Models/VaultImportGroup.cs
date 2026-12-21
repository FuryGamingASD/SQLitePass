namespace SQLitePass.Core.Models;

/// <summary>Describes a source group path that should exist after an import, including when it has no entries.</summary>
public sealed record VaultImportGroup
{
    public VaultImportGroup(IReadOnlyList<string> Path, string? DefaultAutoTypeSequence = null,
        bool? EnableAutoType = null, bool? EnableSearching = null, string? Notes = null)
    {
        this.Path = Path;
        this.DefaultAutoTypeSequence = DefaultAutoTypeSequence;
        this.EnableAutoType = EnableAutoType;
        this.EnableSearching = EnableSearching;
        this.Notes = Notes ?? string.Empty;
    }

    public IReadOnlyList<string> Path { get; init; }
    public string? DefaultAutoTypeSequence { get; init; }
    public bool? EnableAutoType { get; init; }
    public bool? EnableSearching { get; init; }
    public string Notes { get; private set; }

    public void Deconstruct(out IReadOnlyList<string> Path, out string? DefaultAutoTypeSequence,
        out bool? EnableAutoType, out bool? EnableSearching)
    {
        Path = this.Path;
        DefaultAutoTypeSequence = this.DefaultAutoTypeSequence;
        EnableAutoType = this.EnableAutoType;
        EnableSearching = this.EnableSearching;
    }

    public void ClearNotes() => Notes = string.Empty;
}
