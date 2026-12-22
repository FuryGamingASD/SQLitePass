using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class BrowserFillAuthorizationTests
{
    private static readonly BrowserExtensionIdentity Extension =
        BrowserExtensionIdentity.Create("Chrome", "abcdefghijklmnopabcdefghijklmnop");
    private static readonly DateTimeOffset RequestedAt = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static BrowserFillAuthorizationPolicy CreatePolicy() =>
        BrowserFillAuthorizationPolicy.Create(
            [Extension],
            BrowserOriginAllowList.Create(["https://example.com"]));

    private static BrowserFillAuthorizationRequest CreateRequest(int version = 1, long tabId = 42,
        BrowserExtensionIdentity? extension = null, DateTimeOffset? requestedAt = null) =>
        BrowserFillAuthorizationRequest.Create(version, extension ?? Extension, tabId,
            "https://example.com/login", requestedAt ?? RequestedAt);

    [Fact]
    public void AuthorizesOnlyAfterExactExtensionTabOriginAndUserConfirmation()
    {
        BrowserFillAuthorizationDecision decision = CreatePolicy().Evaluate(
            CreateRequest(), 42, "https://EXAMPLE.com/account?return=1", true,
            RequestedAt.AddSeconds(5));

        Assert.True(decision.IsAuthorized);
        Assert.Equal(BrowserFillAuthorizationReason.Authorized, decision.Reason);
    }

    [Theory]
    [InlineData(false, BrowserFillAuthorizationReason.NotConfirmed)]
    [InlineData(true, BrowserFillAuthorizationReason.TabChanged)]
    public void RequiresConfirmationAndTheSameTab(bool confirmed, BrowserFillAuthorizationReason expected)
    {
        BrowserFillAuthorizationDecision decision = CreatePolicy().Evaluate(
            CreateRequest(), confirmed ? 43 : 42, "https://example.com/", confirmed,
            RequestedAt.AddSeconds(5));

        Assert.False(decision.IsAuthorized);
        Assert.Equal(expected, decision.Reason);
    }

    [Theory]
    [InlineData("https://example.com.evil.invalid/", BrowserFillAuthorizationReason.OriginChanged)]
    [InlineData("javascript:alert(1)", BrowserFillAuthorizationReason.CurrentPageInvalid)]
    public void RechecksTheCurrentPageOrigin(string currentPage, BrowserFillAuthorizationReason expected)
    {
        BrowserFillAuthorizationDecision decision = CreatePolicy().Evaluate(
            CreateRequest(), 42, currentPage, true, RequestedAt.AddSeconds(5));

        Assert.False(decision.IsAuthorized);
        Assert.Equal(expected, decision.Reason);
    }

    [Fact]
    public void RejectsUnknownExtensionAndOrigin()
    {
        var unknownExtension = CreateRequest(extension: BrowserExtensionIdentity.Create(
            "Chrome", "zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz"));
        BrowserFillAuthorizationDecision extensionDecision = CreatePolicy().Evaluate(
            unknownExtension, 42, "https://example.com/", true, RequestedAt.AddSeconds(5));
        var unknownOrigin = BrowserFillAuthorizationRequest.Create(1, Extension, 42,
            "https://other.invalid/", RequestedAt);
        BrowserFillAuthorizationDecision originDecision = CreatePolicy().Evaluate(
            unknownOrigin, 42, "https://other.invalid/", true, RequestedAt.AddSeconds(5));

        Assert.Equal(BrowserFillAuthorizationReason.ExtensionNotAllowed, extensionDecision.Reason);
        Assert.Equal(BrowserFillAuthorizationReason.RequestedOriginNotAllowed, originDecision.Reason);
    }

    [Theory]
    [InlineData(2, 5, BrowserFillAuthorizationReason.UnsupportedProtocol)]
    [InlineData(1, -1, BrowserFillAuthorizationReason.InvalidTab)]
    public void RejectsUnsupportedProtocolAndInvalidTab(int version, long tabId, BrowserFillAuthorizationReason expected)
    {
        BrowserFillAuthorizationDecision decision = CreatePolicy().Evaluate(
            CreateRequest(version: version), tabId, "https://example.com/", true,
            RequestedAt.AddSeconds(5));

        Assert.Equal(expected, decision.Reason);
    }

    [Fact]
    public void RejectsExpiredAndFutureRequests()
    {
        BrowserFillAuthorizationPolicy policy = CreatePolicy();
        BrowserFillAuthorizationDecision expired = policy.Evaluate(
            CreateRequest(), 42, "https://example.com/", true, RequestedAt.AddSeconds(31));
        BrowserFillAuthorizationDecision future = policy.Evaluate(
            CreateRequest(), 42, "https://example.com/", true, RequestedAt.AddSeconds(-1));

        Assert.Equal(BrowserFillAuthorizationReason.RequestExpired, expired.Reason);
        Assert.Equal(BrowserFillAuthorizationReason.RequestNotYetValid, future.Reason);
    }

    [Fact]
    public void RejectsInvalidRequestInputs()
    {
        Assert.Throws<ArgumentException>(() => BrowserFillAuthorizationRequest.Create(1, default, 42,
            "https://example.com/", RequestedAt));
        Assert.Throws<ArgumentOutOfRangeException>(() => BrowserFillAuthorizationRequest.Create(1, Extension, 0,
            "https://example.com/", RequestedAt));
        Assert.Throws<ArgumentException>(() => BrowserFillAuthorizationRequest.Create(1, Extension, 42,
            "https://example.com/", RequestedAt.ToOffset(TimeSpan.FromHours(1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => BrowserFillAuthorizationPolicy.Create(
            [Extension], BrowserOriginAllowList.Create(["https://example.com"]), TimeSpan.FromMilliseconds(500)));
        Assert.Throws<ArgumentException>(() => BrowserFillAuthorizationPolicy.Create(
            [default], BrowserOriginAllowList.Create(["https://example.com"])));
    }
}
