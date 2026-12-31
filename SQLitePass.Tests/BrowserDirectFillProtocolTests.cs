using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class BrowserDirectFillProtocolTests
{
    [Fact]
    public async Task AuthorizationAndContextFramesRoundTripWithBoundedOrigins()
    {
        var extension = BrowserExtensionIdentity.Create("chromium", BrowserDirectFillProtocol.ExtensionId);
        byte[] authorization = BrowserDirectFillProtocol.CreateAuthorizationRequest("request-1", 42,
            "https://example.com/login?synthetic=1", extension);
        BrowserDirectFillRequest request = BrowserDirectFillProtocol.ParseAuthorizationRequest(authorization);
        Assert.Equal("request-1", request.RequestId);
        Assert.Equal(42, request.TabId);
        Assert.Equal("https://example.com", request.Origin.ToString());
        Assert.Equal(extension, request.Extension);

        await using var stream = new MemoryStream();
        await BrowserDirectFillProtocol.WriteFrameAsync(stream, authorization);
        stream.Position = 0;
        byte[] frame = await BrowserDirectFillProtocol.ReadFrameAsync(stream);
        try
        {
            Assert.Equal("authorize", BrowserDirectFillProtocol.ReadMessageType(frame));
            Assert.Equal("request-1", BrowserDirectFillProtocol.ReadRequestId(frame));
            Assert.Equal(authorization, frame);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(frame);
            CryptographicOperations.ZeroMemory(authorization);
        }

        byte[] context = BrowserDirectFillProtocol.CreateContextResult("request-1", 42, "https://example.com/account");
        BrowserDirectFillContext parsed = BrowserDirectFillProtocol.ParseContextResult(context);
        Assert.Equal("request-1", parsed.RequestId);
        Assert.Equal(42, parsed.TabId);
        Assert.Equal("https://example.com", parsed.Origin.ToString());
        CryptographicOperations.ZeroMemory(context);
    }

    [Theory]
    [InlineData("chromium", BrowserDirectFillProtocol.ExtensionId)]
    [InlineData("firefox", BrowserDirectFillProtocol.FirefoxExtensionId)]
    public void AuthorizationAcceptsOnlyTheBrowserSpecificPackagedExtension(string browser, string extensionId)
    {
        var extension = BrowserExtensionIdentity.Create(browser, extensionId);
        byte[] frame = BrowserDirectFillProtocol.CreateAuthorizationRequest("browser-contract", 43,
            "https://example.com/login", extension);
        try
        {
            BrowserDirectFillRequest request = BrowserDirectFillProtocol.ParseAuthorizationRequest(frame);
            Assert.Equal(extension, request.Extension);
            Assert.True(BrowserDirectFillProtocol.IsSupportedExtension(request.Extension));
        }
        finally { CryptographicOperations.ZeroMemory(frame); }
    }

    [Theory]
    [InlineData("chromium", BrowserDirectFillProtocol.FirefoxExtensionId)]
    [InlineData("firefox", BrowserDirectFillProtocol.ExtensionId)]
    [InlineData("firefox", "other@example.invalid")]
    public void AuthorizationRejectsMismatchedOrUnpackagedBrowserExtensions(string browser, string extensionId)
    {
        var extension = BrowserExtensionIdentity.Create(browser, extensionId);
        byte[] frame = BrowserDirectFillProtocol.CreateAuthorizationRequest("browser-contract", 43,
            "https://example.com/login", extension);
        try { Assert.Throws<InvalidDataException>(() => BrowserDirectFillProtocol.ParseAuthorizationRequest(frame)); }
        finally { CryptographicOperations.ZeroMemory(frame); }
    }

    [Fact]
    public void CredentialFrameUsesBase64FieldsAndIsBounded()
    {
        byte[] userNameBytes = Encoding.UTF8.GetBytes("synthetic-user");
        byte[] passwordBytes = Encoding.UTF8.GetBytes("synthetic-password");
        using var material = new BrowserCredentialMaterial(userNameBytes, passwordBytes);
        byte[] frame = BrowserDirectFillProtocol.CreateCredentials("request-1", material);
        try
        {
            Assert.True(frame.Length <= BrowserDirectFillProtocol.MaximumFrameBytes);
            Assert.DoesNotContain("synthetic-password", Encoding.UTF8.GetString(frame), StringComparison.Ordinal);
            Assert.Equal("credentials", BrowserDirectFillProtocol.ReadMessageType(frame));
            Assert.Equal("request-1", BrowserDirectFillProtocol.ReadRequestId(frame));
            using var document = JsonDocument.Parse(frame);
            JsonElement payload = document.RootElement.GetProperty("payload");
            Assert.Equal("synthetic-user", Encoding.UTF8.GetString(payload.GetProperty("userName").GetBytesFromBase64()));
            Assert.Equal("synthetic-password", Encoding.UTF8.GetString(payload.GetProperty("password").GetBytesFromBase64()));
        }
        finally { CryptographicOperations.ZeroMemory(frame); }
    }

    [Theory]
    [InlineData("{\"version\":1,\"type\":\"authorize\",\"requestId\":\"r\",\"payload\":{\"tabId\":0,\"pageUrl\":\"https://example.com\",\"browser\":\"chromium\",\"extensionId\":\"abcdefghijklmnopabcdefghijklmnop\"}}")]
    [InlineData("{\"version\":1,\"type\":\"authorize\",\"requestId\":\"r\",\"payload\":{\"tabId\":1,\"pageUrl\":\"javascript:alert(1)\",\"browser\":\"chromium\",\"extensionId\":\"abcdefghijklmnopabcdefghijklmnop\"}}")]
    [InlineData("{\"version\":1,\"type\":\"authorize\",\"requestId\":\"r\",\"payload\":{\"tabId\":1,\"pageUrl\":\"https://example.com\",\"browser\":\"chromium\",\"extensionId\":\"abcdefghijklmnopabcdefghijklmnop\",\"extra\":\"x\"}}")]
    public void InvalidAuthorizationFramesFailClosed(string json) =>
        Assert.Throws<InvalidDataException>(() => BrowserDirectFillProtocol.ParseAuthorizationRequest(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public async Task FrameReaderRejectsOversizedAndTruncatedInput()
    {
        await using var oversized = new MemoryStream();
        await oversized.WriteAsync(BitConverter.GetBytes((uint)(BrowserDirectFillProtocol.MaximumFrameBytes + 1)));
        oversized.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(async () => await BrowserDirectFillProtocol.ReadFrameAsync(oversized));

        await using var truncated = new MemoryStream([5, 0, 0, 0, (byte)'{']);
        await Assert.ThrowsAsync<InvalidDataException>(async () => await BrowserDirectFillProtocol.ReadFrameAsync(truncated));
    }
}
