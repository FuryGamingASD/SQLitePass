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
    public async Task Review311_MixedOrdersReachKdbx(bool batch, int explicitOrder)
    {
        using var v = await TestVault.Create();
        var group = new PwGroup { ParentId = v.Root.Id, Name = "Synthetic mixed order" };
        await v.Storage.SaveGroupAsync(group, v.Crypto);
        var a = new PwEntry { GroupId = group.Id, Title = "A" };
        var b = new PwEntry { GroupId = group.Id, Title = "B", Id = Guid.Parse("30000000-0000-0000-0000-000000000003"), KeePassSortOrder = explicitOrder };
        var c = new PwEntry { GroupId = group.Id, Title = "C", Id = Guid.Parse("20000000-0000-0000-0000-000000000002") };
        try
        {
            if (batch) await v.Storage.SaveEntriesBatchAsync([a,b,c], v.Crypto);
            else foreach (var item in new[]{a,b,c}) await v.Storage.SaveEntryAsync(item, v.Crypto);
            string file = Path.Combine(v.DirectoryPath, "mixed.kdbx");
            string synthetic = Guid.NewGuid().ToString("N");
            await v.Storage.ExportKdbxAsync(file, v.Crypto, synthetic);
            using var exported = new DgNet.Keepass.Database(file, synthetic);
            exported.Open();
            var titles = exported.FindGroup("Synthetic mixed order")!.Entries.Select(e=>e.Title).ToArray();
            Console.WriteLine($"Batch={batch}, explicit={explicitOrder}, KDBX={string.Join(",", titles)}");
            Assert.Equal(new[]{"A","B","C"}, titles);
        }
        finally { a.ClearSecrets(); b.ClearSecrets(); c.ClearSecrets(); }
    }
}
