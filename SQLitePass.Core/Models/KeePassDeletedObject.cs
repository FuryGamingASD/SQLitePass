using System;

namespace SQLitePass.Core.Models;

/// <summary>Non-secret KeePass deletion tombstone preserved at an interchange boundary.</summary>
public sealed class KeePassDeletedObject
{
    public Guid Uuid { get; set; }
    public DateTime DeletedAt { get; set; }
}
