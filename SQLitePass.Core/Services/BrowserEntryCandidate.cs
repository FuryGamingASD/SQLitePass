namespace SQLitePass.Core.Services;

/// <summary>Minimal entry display fields shown in the local browser-fill picker.</summary>
public sealed record BrowserEntryCandidate(Guid EntryId, long Revision, string Title, string UserName, string GroupName);
