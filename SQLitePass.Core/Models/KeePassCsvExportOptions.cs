namespace SQLitePass.Core.Models;

/// <summary>Optional columns for the KeePass-compatible CSV export.</summary>
public sealed record KeePassCsvExportOptions(
    bool IncludeGroupPath = true,
    bool IncludeUrl = true,
    bool IncludeNotes = true,
    bool IncludeCustomFields = false);
