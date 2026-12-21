namespace SQLitePass.Core.Models;

/// <summary>Describes a source group path that should exist after an import, including when it has no entries.</summary>
public sealed record VaultImportGroup(
    IReadOnlyList<string> Path,
    string? DefaultAutoTypeSequence = null,
    bool? EnableAutoType = null,
    bool? EnableSearching = null);
