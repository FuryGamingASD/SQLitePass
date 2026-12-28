using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class BrowserNativeMessageProtocolTests
{
    [Fact]
    public async Task WritesAndReadsBoundedVersionedEnvelope()
    {
        using JsonDocument payload = JsonDocument.Parse("{\"tabId\":42,\"pageUrl\":\"https://example.com/login\"}");
        BrowserNativeMessage message = BrowserNativeMessage.Create(
            BrowserNativeMessageTypes.AuthorizationRequest,
            "request-1",
            payload.RootElement);
        await using MemoryStream stream = new();

        await BrowserNativeMessageProtocol.WriteAsync(stream, message);
        stream.Position = 0;
        BrowserNativeMessage decoded = await BrowserNativeMessageProtocol.ReadAsync(stream);

        Assert.Equal(1, decoded.ProtocolVersion);
        Assert.Equal("authorize", decoded.Type);
        Assert.Equal("request-1", decoded.RequestId);
        Assert.Equal(42, decoded.Payload.GetProperty("tabId").GetInt32());
        Assert.Equal("https://example.com/login", decoded.Payload.GetProperty("pageUrl").GetString());
        Assert.Equal((uint)(stream.Length - sizeof(uint)), BinaryPrimitives.ReadUInt32LittleEndian(stream.GetBuffer()));
    }

    [Theory]
    [InlineData("fill")]
    [InlineData("credentials")]
    [InlineData(" ")]
    public void RejectsUnsupportedOrMalformedMessageTypes(string type)
    {
        using JsonDocument payload = JsonDocument.Parse("{}");
        BrowserNativeMessage message = BrowserNativeMessage.Create(type, "request-1", payload.RootElement);

        Assert.Throws<InvalidDataException>(() => BrowserNativeMessageProtocol.Validate(message));
    }

    [Fact]
    public void RejectsUnsupportedVersionAndNonObjectPayload()
    {
        Assert.Throws<InvalidDataException>(() => BrowserNativeMessageProtocol.Parse(
            "{\"protocolVersion\":2,\"type\":\"hello\",\"requestId\":\"r\",\"payload\":{}}"));
        Assert.Throws<InvalidDataException>(() => BrowserNativeMessageProtocol.Parse(
            "{\"protocolVersion\":1,\"type\":\"hello\",\"requestId\":\"r\",\"payload\":[]}"));
    }

    [Fact]
    public async Task RejectsZeroOversizedAndTruncatedFrames()
    {
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await BrowserNativeMessageProtocol.ReadAsync(new MemoryStream([0, 0, 0, 0])));

        byte[] oversized = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(oversized, BrowserNativeMessageProtocol.MaximumFrameBytes + 1U);
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await BrowserNativeMessageProtocol.ReadAsync(new MemoryStream(oversized)));

        byte[] truncated = new byte[sizeof(uint) + 2];
        BinaryPrimitives.WriteUInt32LittleEndian(truncated, 4);
        await Assert.ThrowsAsync<InvalidDataException>(async ()
            => await BrowserNativeMessageProtocol.ReadAsync(new MemoryStream(truncated)));
    }

    [Fact]
    public async Task RejectsInvalidUtf8AndInvalidJson()
    {
        byte[] invalidUtf8 = Frame([0xC3, 0x28]);
        await Assert.ThrowsAsync<InvalidDataException>(async ()
            => await BrowserNativeMessageProtocol.ReadAsync(new MemoryStream(invalidUtf8)));

        byte[] invalidJson = Frame(Encoding.UTF8.GetBytes("not-json"));
        await Assert.ThrowsAsync<InvalidDataException>(async ()
            => await BrowserNativeMessageProtocol.ReadAsync(new MemoryStream(invalidJson)));
    }

    [Fact]
    public async Task RejectsOversizedEnvelopeBeforeWriting()
    {
        using JsonDocument payload = JsonDocument.Parse("{\"value\":\"x\"}");
        BrowserNativeMessage message = BrowserNativeMessage.Create("hello", new string('r', 129), payload.RootElement);
        await using MemoryStream stream = new();

        await Assert.ThrowsAsync<InvalidDataException>(async ()
            => await BrowserNativeMessageProtocol.WriteAsync(stream, message));
        Assert.Empty(stream.ToArray());
    }

    [Theory]
    [InlineData("""{"protocolVersion":1,"type":"authorize","requestId":"r","payload":{"tabId":42,"pageUrl":"https://example.com","confirmed":true}}""")]
    [InlineData("""{"protocolVersion":1,"type":"authorize","requestId":"r","payload":{"tabId":42,"pageUrl":"https://example.com","requestedAtUtc":"2026-01-01"}}""")]
    [InlineData("""{"protocolVersion":1,"type":"authorize","requestId":"r","payload":{"tabId":"42","pageUrl":"https://example.com"}}""")]
    [InlineData("""{"protocolVersion":1,"type":"authorize","requestId":"r","payload":{"tabId":0,"pageUrl":"https://example.com"}}""")]
    [InlineData("""{"protocolVersion":1,"type":"authorize","requestId":"r","payload":{"tabId":42,"tabId":43,"pageUrl":"https://example.com"}}""")]
    [InlineData("""{"protocolVersion":1,"type":"authorize","type":"authorize","requestId":"r","payload":{"tabId":42,"pageUrl":"https://example.com"}}""")]
    [InlineData("""{"protocolVersion":1,"type":"authorize","requestId":"r","payload":{"tabId":42}}""")]
    [InlineData("""{"protocolVersion":1,"type":"decision","requestId":"r","payload":{"authorized":"true","reason":"Authorized"}}""")]
    [InlineData("""{"protocolVersion":1,"type":"decision","requestId":"r","payload":{"authorized":true,"reason":"NotConfirmed"}}""")]
    [InlineData("""{"protocolVersion":1,"type":"decision","requestId":"r","payload":{"authorized":false,"reason":"Unknown"}}""")]
    public void RejectsUnexpectedDuplicateMissingAndMistypedProperties(string json)
    {
        Assert.Throws<InvalidDataException>(() => BrowserNativeMessageProtocol.Parse(json));
    }

    [Theory]
    [InlineData(true, BrowserFillAuthorizationReason.Authorized)]
    [InlineData(false, BrowserFillAuthorizationReason.NotConfirmed)]
    public async Task DecisionsRoundTripWithoutCredentialData(bool authorized, BrowserFillAuthorizationReason reason)
    {
        var message = BrowserNativeMessageProtocol.CreateDecision("request-1", new(authorized, reason));
        using var stream = new MemoryStream();
        await BrowserNativeMessageProtocol.WriteAsync(stream, message);
        stream.Position = 0;
        var decoded = await BrowserNativeMessageProtocol.ReadAsync(stream);
        Assert.Equal(BrowserNativeMessageTypes.AuthorizationDecision, decoded.Type);
        Assert.Equal(authorized, decoded.Payload.GetProperty("authorized").GetBoolean());
        Assert.Equal(reason.ToString(), decoded.Payload.GetProperty("reason").GetString());
        Assert.Equal(2, decoded.Payload.EnumerateObject().Count());
    }

    [Fact]
    public void RefusesInconsistentLocalDecisions()
    {
        Assert.Throws<ArgumentException>(() => BrowserNativeMessageProtocol.CreateDecision(
            "request-1", new(false, BrowserFillAuthorizationReason.Authorized)));
    }

    private static byte[] Frame(byte[] body)
    {
        byte[] frame = new byte[sizeof(uint) + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)body.Length);
        body.CopyTo(frame, sizeof(uint));
        return frame;
    }
}
