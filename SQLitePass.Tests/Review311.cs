using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(true, 17)]
    [InlineData(false, 17)]
    public async Task Review311_MixedOrdersRespectEarlierExplicitInserts(bool batch, int explicitOrder)
    {
        using var v = await TestVault.Create();
        var a = new PwEntry { GroupId = v.Root.Id, Title = "A" };
        var b = new PwEntry { GroupId = v.Root.Id, Title = "B", Id = Guid.Parse("30000000-0000-0000-0000-000000000003"), KeePassSortOrder = explicitOrder };
        var c = new PwEntry { GroupId = v.Root.Id, Title = "C", Id = Guid.Parse("20000000-0000-0000-0000-000000000002") };
        try
        {
            if (batch) await v.Storage.SaveEntriesBatchAsync([a,b,c], v.Crypto);
            else foreach (var item in new[]{a,b,c}) await v.Storage.SaveEntryAsync(item, v.Crypto);
            var persisted = await v.Storage.LoadEntriesAsync(v.Root.Id, v.Crypto);
            try
            {
                var orders = persisted.OrderBy(e=>e.Title).Select(e=>e.KeePassSortOrder).ToArray();
                var page = await v.Storage.LoadEntryGridPageAsync(v.Crypto, new EntryPageQuery(
                    SearchText: "//Entry[position() = 2]", AdvancedSearch: new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath)));
                try
                {
                    var second = Assert.Single(page.Entries);
                    Console.WriteLine($"Batch={batch}, explicit={explicitOrder}, persisted A/B/C={string.Join(",", orders)}, second={second.Title}");
                    Assert.Equal(new int?[] {0, explicitOrder, explicitOrder + 1}, orders);
                    Assert.Equal(b.Id, second.Id);
                    Assert.Equal(explicitOrder+1, c.KeePassSortOrder);
                }
                finally { foreach (var entry in page.Entries) entry.ClearSecrets(); }
            }
            finally { foreach (var entry in persisted) entry.ClearSecrets(); }
        }
        finally { a.ClearSecrets(); b.ClearSecrets(); c.ClearSecrets(); }
    }
}
