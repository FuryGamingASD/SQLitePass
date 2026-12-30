using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class EntryUrlServiceTests
{
    [Fact]
    public void ParsesSchemeRulesAndMatchesExplicitAndImplicitSchemes()
    {
        var rules = UrlSchemeOverrides.Parse("HTTPS = https://proxy.invalid/{BASE:HOST}\n# ftp = https://proxy.invalid/{BASE:RMVSCM}\ncustom+app = https://proxy.invalid/{BASE}");
        Assert.Equal(3, rules.Count);
        Assert.False(rules[1].Enabled);
        Assert.Equal("https://proxy.invalid/{BASE:HOST}", UrlSchemeOverrides.Match("example.invalid:8443/path", rules));
        Assert.Equal("https://proxy.invalid/{BASE:HOST}", UrlSchemeOverrides.Match("HTTPS://example.invalid", rules));
        Assert.Null(UrlSchemeOverrides.Match("ftp://example.invalid", rules));
        Assert.Equal("https://proxy.invalid/{BASE}", UrlSchemeOverrides.Match("custom+app://example.invalid", rules));
    }

    [Fact]
    public void RejectsMalformedAndDuplicateSchemeRules()
    {
        foreach (string text in new[] { "https", "= value", "1bad = value", "https = ",
            "https = first\n#HTTPS = second", "https = " + new string('x', 4097), new string('x', 65537) })
            Assert.Throws<ArgumentException>(() => UrlSchemeOverrides.Parse(text));
    }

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

    [Fact]
    public void RejectsPlainHttpCredentialsAndNonHttpSchemes()
    {
        var entry = new PwEntry { Url = "https://example.invalid" };
        try
        {
            foreach (string value in new[] { "http://user:password@example.invalid/", "ftp://example.invalid/" })
            {
                entry.OverrideUrl = value;
                Exception? error = Record.Exception(() => EntryUrlService.Resolve(entry));
                Assert.True(error is InvalidOperationException or AutoTypeReferenceException);
            }
        }
        finally { entry.ClearSecrets(); }
    }
}
