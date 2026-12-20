using System.Text.Json;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task AutoTypeChoicesAreBoundedSortedAndContainNoPasswords()
    {
        using var vault = await TestVault.Create();
        var entries = Enumerable.Range(0, 101).Select(i => new PwEntry
        {
            GroupId = vault.Root.Id, Title = "match", UserName = i.ToString("D3"), Password = "synthetic-secret"
        }).ToArray();
        await vault.Storage.SaveEntriesBatchAsync(entries, vault.Crypto);
        var overflow = await vault.Storage.FindAutoTypeChoicesAsync(vault.Crypto, "match");
        Assert.True(overflow.TooMany); Assert.Empty(overflow.Candidates);
        var selected = await vault.Storage.FindAutoTypeChoicesAsync(vault.Crypto, "match", entries[5].Id, entries[5].Revision);
        Assert.False(selected.TooMany);
        Assert.Equal("005", Assert.Single(selected.Candidates).UserName);
        Assert.DoesNotContain("synthetic-secret", JsonSerializer.Serialize(selected));
        entries[0].AutoTypeEnabled = false;
        await vault.Storage.SaveEntryAsync(entries[0], vault.Crypto);
        var choices = await vault.Storage.FindAutoTypeChoicesAsync(vault.Crypto, "match");
        Assert.False(choices.TooMany); Assert.Equal(100, choices.Candidates.Count);
        Assert.Equal("001", choices.Candidates[0].UserName);
        Assert.Equal("100", choices.Candidates[^1].UserName);
    }

    [Fact]
    public void CandidateLabelsRemoveControlAndBidirectionalFormattingCharacters()
    {
        var candidate = new AutoTypeCandidate(Guid.NewGuid(), 1, "Title\n\u202Eevil") { UserName = "user\tname" };
        string label = AutoTypeCandidatePresentation.Label(candidate);
        Assert.DoesNotContain('\n', label);
        Assert.DoesNotContain('\u202E', label);
        Assert.DoesNotContain('\t', label);
        Assert.Contains(candidate.Id.ToString("N"), label);
    }
}
