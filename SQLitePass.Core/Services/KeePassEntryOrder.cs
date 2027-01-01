using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

internal static class KeePassEntryOrder
{
    public static PwEntry[] DirectEntries(IEnumerable<PwEntry> entries)
    {
        PwEntry[] materialized = entries.ToArray();
        if (materialized.All(entry => entry.KeePassSortOrder.HasValue))
            return materialized.OrderBy(entry => entry.KeePassSortOrder).ThenBy(entry => entry.Id).ToArray();

        // Legacy Format 2 entries have no authenticated order. Never infer it from SQLite rowid.
        return materialized.OrderBy(entry => entry.CreatedAt.ToUniversalTime()).ThenBy(entry => entry.Id).ToArray();
    }
}
