using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

internal static class OrderedOverrideFixture
{
    private const string First = "Synthetic first sibling";
    private const string Middle = "SQLitePass interop fixture";
    private const string Last = "Synthetic last sibling";
    private const string Template = "https://example.invalid/synthetic/{URL:HOST}";

    internal static async Task SaveAsync(VaultSession session, PwEntry middle)
    {
        var first = new PwEntry { GroupId = middle.GroupId, Title = First };
        var last = new PwEntry { GroupId = middle.GroupId, Title = Last };
        try
        {
            middle.OverrideUrl = Template;
            middle.KeePassSortOrder = 17;
            await session.Storage.SaveEntriesBatchAsync([first, middle, last], session.Crypto);
            if (first.KeePassSortOrder != 0 || middle.KeePassSortOrder != 17 || last.KeePassSortOrder != 18)
                throw new InvalidDataException("Unexpected order in the synthetic source group.");
        }
        finally
        {
            first.ClearSecrets();
            last.ClearSecrets();
        }
    }

    internal static void CheckEntries(IEnumerable<PwEntry> entries)
    {
        // KDBX preserves relative positions, not the gaps in the native sort indices.
        var rows = entries.Where(e => e.Title is First or Middle or Last).OrderBy(e => e.KeePassSortOrder).ToArray();
        if (rows.Length != 3 || rows[0].Title != First || rows[1].Title != Middle || rows[2].Title != Last ||
            rows[0].KeePassSortOrder != 0 || rows[1].KeePassSortOrder != 1 || rows[2].KeePassSortOrder != 2 ||
            rows.Any(row => row.GroupId != rows[0].GroupId ||
                !(row.SourceGroupSegments ?? []).SequenceEqual(rows[0].SourceGroupSegments ?? [])) ||
            rows[1].Url != "https://example.invalid/sqlitepass-interop" || rows[1].OverrideUrl != Template ||
            rows[0].OverrideUrl.Length != 0 || rows[2].OverrideUrl.Length != 0)
            throw new InvalidDataException("Unexpected synthetic sibling order or URL override.");
    }

    internal static async Task VerifyImportAsync(KdbxImportPlan plan, string destination, string password)
    {
        CheckEntries(plan.Entries);
        Guid sourceId = plan.Groups.Single(group => group.Path.Count == 1 && group.Path[0] == "General")
            .SourceKeePassUuid ?? throw new InvalidDataException("Missing synthetic group identity.");
        using var master = new MasterKey(password);
        var result = await KdbxImportService.CreateNewVaultAsync(plan, destination, master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = result.Session;
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var group = groups.Single(g => !g.IsRecycleBin && !g.IsRoot && g.KeePassUuid == sourceId);
        var entries = await session.Storage.LoadEntriesAsync(group.Id, session.Crypto);
        try { CheckEntries(entries); }
        finally { foreach (var entry in entries) entry.ClearSecrets(); }
    }
}
