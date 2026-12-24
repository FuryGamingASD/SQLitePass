namespace SQLitePass.Core.Models;

public sealed record VaultImportResult(int EntriesImported, int GroupsCreated,
    IReadOnlyDictionary<Guid, Guid>? SourceEntryIds = null);
public sealed record VaultImportProgress(int Completed, int Total);
