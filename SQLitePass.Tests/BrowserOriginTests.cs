using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class BrowserOriginTests
{
    [Fact]
    public void CanonicalizesHttpOriginWithoutIncludingPagePath()
    {
        BrowserOrigin origin = BrowserOrigin.ParsePageUrl("HTTPS://Example.COM:443/login?return=%2F#fragment");

        Assert.Equal("https://example.com", origin.ToString());
        Assert.Equal("https", origin.Scheme);
        Assert.Equal("example.com", origin.Host);
        Assert.Equal(0, origin.Port);
    }

    [Fact]
    public void KeepsNonDefaultPortAndCanonicalizesIdnHost()
    {
        BrowserOrigin origin = BrowserOrigin.ParsePageUrl("https://bücher.example:8443/account");

        Assert.Equal("https://xn--bcher-kva.example:8443", origin.ToString());
    }

    [Fact]
    public void MatchesOnlyTheExactCanonicalOrigin()
    {
        BrowserOriginAllowList allowList = BrowserOriginAllowList.Create(
            ["https://example.com", "http://localhost:8080"]);

        Assert.True(allowList.ContainsPageUrl("https://EXAMPLE.com/login"));
        Assert.True(allowList.ContainsPageUrl("http://localhost:8080/test"));
        Assert.False(allowList.ContainsPageUrl("https://example.com.evil.invalid/"));
        Assert.False(allowList.ContainsPageUrl("https://example.com:8443/"));
        Assert.False(allowList.ContainsPageUrl("https://sub.example.com/"));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///tmp/passwords")]
    [InlineData("https://user:password@example.com/")]
    [InlineData("https://example.com./")]
    [InlineData(" https://example.com/")]
    [InlineData("https://example.com/\n")]
    public void RejectsUnsafeOrNonWebPageUrls(string value)
    {
        Assert.False(BrowserOrigin.TryParsePageUrl(value, out _));
        Assert.Throws<ArgumentException>(() => BrowserOrigin.ParseAllowedOrigin(value));
    }

    [Theory]
    [InlineData("https://example.com/login")]
    [InlineData("https://example.com/?next=account")]
    [InlineData("https://example.com/#fragment")]
    [InlineData("https://*.example.com")]
    public void AllowlistAcceptsOnlyAnOriginDescriptor(string value)
    {
        Assert.Throws<ArgumentException>(() => BrowserOrigin.ParseAllowedOrigin(value));
    }

    [Fact]
    public void RejectsOversizedPageUrl()
    {
        string value = "https://example.com/" + new string('a', BrowserOrigin.MaximumUrlLength);

        Assert.False(BrowserOrigin.TryParsePageUrl(value, out _));
    }
}
