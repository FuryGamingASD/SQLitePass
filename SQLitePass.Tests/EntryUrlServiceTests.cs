using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class EntryUrlServiceTests
{
    [Fact]
    public void ResolvesEntryOverridesAndKeepsTheOriginalUrl()
    {
        var entry = new PwEntry
        {
            Url = "https://example.invalid/path",
            UserName = "synthetic",
            OverrideUrl = "https://alternate.invalid/{URL:HOST}?user={USERNAME}"
        };
        try
        {
            Assert.Equal("https://alternate.invalid/example.invalid?user=synthetic", EntryUrlService.Resolve(entry).AbsoluteUri);
            Assert.Equal("https://example.invalid/path", entry.Url);
            entry.OverrideUrl = "";
            Assert.Equal(entry.Url, EntryUrlService.Resolve(entry).AbsoluteUri);
            entry.Url = "example.invalid";
            Assert.Equal("https://example.invalid/", EntryUrlService.Resolve(entry).AbsoluteUri);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public void RejectsUnsupportedOrUnsafeOverridesWithoutFallingBack()
    {
        var entry = new PwEntry { Url = "https://example.invalid" };
        try
        {
            foreach (string value in new[] { "cmd://program", "file:///tmp/test", "javascript:alert(1)",
                "https://user@example.invalid", "https://example.invalid/{CMD:test}",
                "https://example.invalid/{GROUP}", "https://example.invalid/{REF:P@T:test}",
                "https://example.invalid/\nnext" })
            {
                entry.OverrideUrl = value;
                Exception? error = Record.Exception(() => EntryUrlService.Resolve(entry));
                Assert.True(error is InvalidOperationException or AutoTypeReferenceException);
            }
        }
        finally { entry.ClearSecrets(); }
    }
}
