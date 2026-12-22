namespace SQLitePass.Core.Models;

/// <summary>One custom icon and the references found in the authenticated vault snapshot.</summary>
public sealed record CustomIconMaintenanceItem(
    Guid Uuid,
    string Name,
    DateTime? LastModificationTime,
    int ReferenceCount)
{
    public bool IsReferenced => ReferenceCount > 0;
}

/// <summary>Non-destructive inventory used before custom-icon maintenance.</summary>
public sealed record CustomIconMaintenanceReport(IReadOnlyList<CustomIconMaintenanceItem> Items)
{
    public IReadOnlyList<CustomIconMaintenanceItem> Unreferenced =>
        Items.Where(item => !item.IsReferenced).ToArray();
}

/// <summary>Result of an atomic, reference-safe custom-icon cleanup.</summary>
public sealed record CustomIconMaintenanceResult(
    IReadOnlyList<Guid> Removed,
    IReadOnlyList<Guid> SkippedReferenced,
    IReadOnlyList<Guid> SkippedAgeGuard,
    IReadOnlyList<Guid> NotFound);
