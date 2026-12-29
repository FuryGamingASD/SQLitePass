using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Text;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    private sealed class ExtensionApiTestClock : TimeProvider
    {
        private long _timestamp;
        public override long GetTimestamp() => _timestamp;
        internal void Advance(TimeSpan elapsed) => _timestamp += checked((long)(elapsed.TotalSeconds * TimestampFrequency));
    }

    private sealed class CopiedExtensionVaults : IAsyncDisposable
    {
        private readonly string _directory;
        private readonly MasterKey _master;
        private CopiedExtensionVaults(string directory, MasterKey master) => (_directory, _master) = (directory, master);

        internal VaultSession First { get; private set; } = null!;
        internal VaultSession Second { get; private set; } = null!;
        internal Guid SharedEntryId { get; private set; }
        internal long SharedEntryRevision { get; private set; }

        internal static async Task<CopiedExtensionVaults> CreateAsync()
        {
            string directory = Path.Combine(Path.GetTempPath(), "SQLitePass-extension-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var master = new MasterKey("synthetic-extension-copy-key");
            var settings = new AppSettings { EnableDualFileBackup = false };
            string originalPath = Path.Combine(directory, "original.kpd");
            string copyPath = Path.Combine(directory, "copy.kpd");
            var pair = new CopiedExtensionVaults(directory, master);
            VaultSession? original = null;
            try
            {
                original = await VaultSession.CreateAsync(originalPath, master, settings, "General", "Recycle Bin",
                    kdfParameters: new KdfParameters(1, 8192, 1));
                var entry = new PwEntry
                {
                    GroupId = original.Metadata.RootGroupId ?? throw new InvalidDataException("The synthetic root group is missing."),
                    Title = "Synthetic shared identity",
                    Password = "synthetic-private-value"
                };
                await original.Storage.SaveEntryAsync(entry, original.Crypto);
                pair.SharedEntryId = entry.Id;
                pair.SharedEntryRevision = entry.Revision;
                entry.ClearSecrets();
                await original.DisposeAsync();
                original.Crypto.Dispose();
                original = null;
                File.Copy(originalPath, copyPath);
                pair.First = await VaultSession.OpenAsync(originalPath, master, settings, () => Task.FromResult(false))
                    ?? throw new InvalidOperationException("The synthetic source vault did not open.");
                pair.Second = await VaultSession.OpenAsync(copyPath, master, settings, () => Task.FromResult(false))
                    ?? throw new InvalidOperationException("The synthetic destination vault did not open.");
                return pair;
            }
            catch
            {
                if (original != null)
                {
                    await original.DisposeAsync();
                    original.Crypto.Dispose();
                }
                await pair.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (First != null)
            {
                await First.DisposeAsync();
                First.Crypto.Dispose();
            }
            if (Second != null)
            {
                await Second.DisposeAsync();
                Second.Crypto.Dispose();
            }
            _master.Dispose();
            for (int attempt = 0; attempt < 40; attempt++)
            {
                try
                {
                    string original = Path.Combine(_directory, "original.kpd");
                    string copy = Path.Combine(_directory, "copy.kpd");
                    if (File.Exists(original)) using (new FileStream(original, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    if (File.Exists(copy)) using (new FileStream(copy, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    Directory.Delete(_directory, recursive: true);
                    return;
                }
                catch (IOException) when (attempt < 39) { await Task.Delay(50); }
            }
            throw new IOException("The copied extension-test vaults remained open after the cleanup timeout.");
        }
    }

    [Fact]
    public async Task ExtensionApiDeniesClientWithoutExplicitInstallationAndConsent()
    {
        using var vault = await TestVault.Create();
        byte[] sampleImage = "synthetic-extension-image"u8.ToArray();
        byte[] digest = SHA256.HashData(sampleImage);
        var client = ExtensionClientIdentity.FromSha256("synthetic-extension", digest);
        CryptographicOperations.ZeroMemory(digest);
        CryptographicOperations.ZeroMemory(sampleImage);
        using var broker = new ExtensionApiBroker(vault.Storage, vault.Crypto);
        var request = ExtensionApiRequest.Create("denied-request", ExtensionApiOperations.CountActiveEntries);

        ExtensionApiStartResult result = broker.Begin(request, client, vault.Storage, vault.Crypto);

        Assert.Equal(ExtensionApiResultCode.ClientNotInstalled, result.Code);
        Assert.Null(result.Ticket);
        Assert.False(vault.Storage.IsReadOnly);
    }

    [Fact]
    public async Task ExtensionApiRequiresPerRequestConsentAndRevokesInstalledClient()
    {
        using var vault = await TestVault.Create();
        byte[] digest = SHA256.HashData("approved-synthetic-extension"u8);
        var client = ExtensionClientIdentity.FromSha256("approved-extension", digest);
        CryptographicOperations.ZeroMemory(digest);
        using var broker = new ExtensionApiBroker(vault.Storage, vault.Crypto, [client]);

        ExtensionApiStartResult started = broker.Begin(
            ExtensionApiRequest.Create("no-consent", ExtensionApiOperations.CountActiveEntries), client,
            vault.Storage, vault.Crypto);
        Assert.True(started.RequiresLocalConsent);
        ExtensionApiResult denied = await broker.CompleteAsync(started.Ticket!, locallyConsented: false,
            vault.Storage, vault.Crypto);
        Assert.Equal(ExtensionApiResultCode.NotConsented, denied.Code);
        Assert.Null(denied.ActiveEntryCount);

        ExtensionApiStartResult replay = broker.Begin(
            ExtensionApiRequest.Create("no-consent", ExtensionApiOperations.CountActiveEntries), client,
            vault.Storage, vault.Crypto);
        Assert.Equal(ExtensionApiResultCode.RequestReplayed, replay.Code);

        broker.RevokeClient(client);
        ExtensionApiStartResult revoked = broker.Begin(
            ExtensionApiRequest.Create("after-revoke", ExtensionApiOperations.CountActiveEntries), client,
            vault.Storage, vault.Crypto);
        Assert.Equal(ExtensionApiResultCode.ClientNotInstalled, revoked.Code);
    }

    [Fact]
    public async Task ExtensionApiRejectsUnknownVersionsOperationsAndVaultIdentities()
    {
        using var vault = await TestVault.Create();
        byte[] digest = SHA256.HashData("protocol-validation-client"u8);
        var client = ExtensionClientIdentity.FromSha256("protocol-client", digest);
        var otherClient = ExtensionClientIdentity.FromSha256("other-client", digest);
        CryptographicOperations.ZeroMemory(digest);
        using var otherVault = await TestVault.Create();
        using var broker = new ExtensionApiBroker(vault.Storage, vault.Crypto, [client]);

        Assert.Equal(ExtensionApiResultCode.UnsupportedProtocol,
            broker.Begin(new ExtensionApiRequest(2, "unknown-version", ExtensionApiOperations.CountActiveEntries),
                client, vault.Storage, vault.Crypto).Code);
        Assert.Equal(ExtensionApiResultCode.ClientNotInstalled,
            broker.Begin(ExtensionApiRequest.Create("wrong-client", ExtensionApiOperations.CountActiveEntries),
                otherClient, vault.Storage, vault.Crypto).Code);
        Assert.Equal(ExtensionApiResultCode.OperationNotAllowed,
            broker.Begin(ExtensionApiRequest.Create("unknown-operation", "vault.export"),
                client, vault.Storage, vault.Crypto).Code);
        Assert.Equal(ExtensionApiResultCode.VaultChanged,
            broker.Begin(ExtensionApiRequest.Create("wrong-vault", ExtensionApiOperations.CountActiveEntries),
                client, otherVault.Storage, otherVault.Crypto).Code);
        Assert.False(vault.Storage.IsReadOnly);
        Assert.False(otherVault.Storage.IsReadOnly);
    }

    [Fact]
    public async Task ExtensionApiInvalidatesPendingRequestWhenSessionIsRevokedAndExpiresAfterItsDeadline()
    {
        using var vault = await TestVault.Create();
        byte[] digest = SHA256.HashData("revocation-client"u8);
        var client = ExtensionClientIdentity.FromSha256("revocation-client", digest);
        CryptographicOperations.ZeroMemory(digest);
        var clock = new ExtensionApiTestClock();
        using var broker = new ExtensionApiBroker(vault.Storage, vault.Crypto, [client], clock);

        ExtensionApiStartResult pending = broker.Begin(
            ExtensionApiRequest.Create("revoked-pending", ExtensionApiOperations.CountActiveEntries), client,
            vault.Storage, vault.Crypto);
        broker.RevokePending();
        ExtensionApiResult revoked = await broker.CompleteAsync(pending.Ticket!, locallyConsented: true,
            vault.Storage, vault.Crypto);
        Assert.Equal(ExtensionApiResultCode.Revoked, revoked.Code);

        ExtensionApiStartResult expiring = broker.Begin(
            ExtensionApiRequest.Create("expires-before-consent", ExtensionApiOperations.CountActiveEntries), client,
            vault.Storage, vault.Crypto);
        clock.Advance(ExtensionApiRequest.MaximumAge + TimeSpan.FromMilliseconds(1));
        ExtensionApiResult expired = await broker.CompleteAsync(expiring.Ticket!, locallyConsented: true,
            vault.Storage, vault.Crypto);
        Assert.Equal(ExtensionApiResultCode.RequestExpired, expired.Code);
        Assert.Null(expired.ActiveEntryCount);
        Assert.False(vault.Storage.IsReadOnly);
    }

    [Fact]
    public async Task ExtensionApiProtocolRejectsMalformedDuplicateTruncatedAndOversizedMessages()
    {
        byte[] duplicateProperty = Encoding.UTF8.GetBytes("{\"version\":1,\"type\":\"request\",\"requestId\":\"one\",\"requestId\":\"two\",\"operation\":\"protocol.info\"}");
        Assert.Throws<InvalidDataException>(() => ExtensionApiProtocol.ParseRequest(duplicateProperty));
        Assert.Throws<InvalidDataException>(() => ExtensionApiProtocol.ParseRequest(Encoding.UTF8.GetBytes("{broken")));
        Assert.Throws<InvalidDataException>(() => ExtensionApiProtocol.ParseRequest(new byte[ExtensionApiProtocol.MaximumFrameBytes + 1]));

        byte[] oversizedHeader = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(oversizedHeader, ExtensionApiProtocol.MaximumFrameBytes + 1u);
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await ExtensionApiProtocol.ReadFrameAsync(new MemoryStream(oversizedHeader)));

        byte[] truncated = new byte[sizeof(uint) + 2];
        BinaryPrimitives.WriteUInt32LittleEndian(truncated, 5);
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await ExtensionApiProtocol.ReadFrameAsync(new MemoryStream(truncated)));

        Assert.Throws<ArgumentException>(() => ExtensionApiProtocol.CreateAcknowledgement(
            new ExtensionApiAcknowledgement(1, "denied-with-data", ExtensionApiResultCode.NotConsented, 2)));
    }

    [Fact]
    public async Task ExtensionApiProtocolRoundTripsOnlyTheAuthorizedResultAndAcknowledgement()
    {
        byte[] requestBody = ExtensionApiProtocol.CreateRequest(ExtensionApiOperations.CountActiveEntries, "request-42");
        ExtensionApiRequest request = ExtensionApiProtocol.ParseRequest(requestBody);
        Assert.Equal(1, request.ProtocolVersion);
        Assert.Equal("request-42", request.RequestId);
        Assert.Equal(ExtensionApiOperations.CountActiveEntries, request.Operation);

        byte[] responseBody = ExtensionApiProtocol.CreateResult(request.RequestId,
            new ExtensionApiResult(ExtensionApiResultCode.Authorized, ActiveEntryCount: 7));
        ExtensionApiResult result = ExtensionApiProtocol.ParseResult(responseBody, out string responseId);
        Assert.Equal(request.RequestId, responseId);
        Assert.Equal(ExtensionApiResultCode.Authorized, result.Code);
        Assert.Equal(7, result.ActiveEntryCount);

        byte[] acknowledgementBody = ExtensionApiProtocol.CreateAcknowledgement(new ExtensionApiAcknowledgement(1,
            request.RequestId, result.Code, result.ActiveEntryCount));
        ExtensionApiAcknowledgement acknowledgement = ExtensionApiProtocol.ParseAcknowledgement(acknowledgementBody);
        Assert.Equal(request.RequestId, acknowledgement.RequestId);
        Assert.Equal(result.ActiveEntryCount, acknowledgement.ActiveEntryCount);

        CryptographicOperations.ZeroMemory(requestBody);
        CryptographicOperations.ZeroMemory(responseBody);
        CryptographicOperations.ZeroMemory(acknowledgementBody);
    }

    [Fact]
    public async Task ExtensionApiCountsOnlyActiveEntriesFromMinimalAuthenticatedProjection()
    {
        using var vault = await TestVault.Create();
        var active = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic active title", Password = "synthetic-secret" };
        await vault.Storage.SaveEntryAsync(active, vault.Crypto);
        var recycledGroup = new PwGroup { Name = "Synthetic nested trash", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(recycledGroup, vault.Crypto);
        var recycled = new PwEntry { GroupId = recycledGroup.Id, Title = "Synthetic recycled title", Password = "synthetic-trash-secret" };
        await vault.Storage.SaveEntryAsync(recycled, vault.Crypto);
        await vault.Storage.TrashGroupAsync(recycledGroup.Id, vault.Crypto);
        var templateGroup = new PwGroup { Name = "Synthetic templates", ParentId = vault.Root.Id, IsEntryTemplatesGroup = true };
        await vault.Storage.SaveGroupAsync(templateGroup, vault.Crypto);
        var template = new PwEntry { GroupId = templateGroup.Id, Title = "Synthetic template title", Password = "synthetic-template-secret" };
        await vault.Storage.SaveEntryAsync(template, vault.Crypto);
        byte[] digest = SHA256.HashData("count-client"u8);
        var client = ExtensionClientIdentity.FromSha256("count-client", digest);
        CryptographicOperations.ZeroMemory(digest);
        using var broker = new ExtensionApiBroker(vault.Storage, vault.Crypto, [client]);

        ExtensionApiStartResult start = broker.Begin(
            ExtensionApiRequest.Create("count-active", ExtensionApiOperations.CountActiveEntries), client,
            vault.Storage, vault.Crypto);
        ExtensionApiResult result = await broker.CompleteAsync(start.Ticket!, locallyConsented: true,
            vault.Storage, vault.Crypto);

        Assert.Equal(ExtensionApiResultCode.Authorized, result.Code);
        Assert.Equal(1, result.ActiveEntryCount);
        Assert.False(vault.Storage.IsReadOnly);
        active.ClearSecrets();
        recycled.ClearSecrets();
        template.ClearSecrets();
    }

    [Fact]
    public async Task ExtensionApiKeepsAuthorizationBoundToEachCopiedVaultSessionWithMatchingRecordIdentity()
    {
        await using var pair = await CopiedExtensionVaults.CreateAsync();
        PwEntry firstCopy = await pair.First.Storage.LoadEntryAsync(pair.SharedEntryId, pair.First.Crypto, pair.SharedEntryRevision);
        PwEntry secondCopy = await pair.Second.Storage.LoadEntryAsync(pair.SharedEntryId, pair.Second.Crypto, pair.SharedEntryRevision);
        try
        {
            Assert.Equal(firstCopy.Id, secondCopy.Id);
            Assert.Equal(firstCopy.Revision, secondCopy.Revision);
        }
        finally
        {
            firstCopy.ClearSecrets();
            secondCopy.ClearSecrets();
        }

        var extra = new PwEntry
        {
            GroupId = pair.Second.Metadata.RootGroupId ?? throw new InvalidDataException("The copied root group is missing."),
            Title = "Synthetic copy-only entry"
        };
        await pair.Second.Storage.SaveEntryAsync(extra, pair.Second.Crypto);
        extra.ClearSecrets();
        byte[] digest = SHA256.HashData("copy-bound-client"u8);
        var client = ExtensionClientIdentity.FromSha256("copy-bound-client", digest);
        CryptographicOperations.ZeroMemory(digest);
        using var firstBroker = new ExtensionApiBroker(pair.First.Storage, pair.First.Crypto, [client]);
        using var secondBroker = new ExtensionApiBroker(pair.Second.Storage, pair.Second.Crypto, [client]);
        ExtensionApiRequest sameRequest = ExtensionApiRequest.Create("same-request-id", ExtensionApiOperations.CountActiveEntries);
        ExtensionApiStartResult firstStart = firstBroker.Begin(sameRequest, client, pair.First.Storage, pair.First.Crypto);
        ExtensionApiStartResult secondStart = secondBroker.Begin(sameRequest, client, pair.Second.Storage, pair.Second.Crypto);
        ExtensionApiResult first = await firstBroker.CompleteAsync(firstStart.Ticket!, locallyConsented: true,
            pair.First.Storage, pair.First.Crypto);
        ExtensionApiResult second = await secondBroker.CompleteAsync(secondStart.Ticket!, locallyConsented: true,
            pair.Second.Storage, pair.Second.Crypto);

        Assert.Equal(ExtensionApiResultCode.Authorized, first.Code);
        Assert.Equal(1, first.ActiveEntryCount);
        Assert.Equal(ExtensionApiResultCode.Authorized, second.Code);
        Assert.Equal(2, second.ActiveEntryCount);
        Assert.False(pair.First.Storage.IsReadOnly);
        Assert.False(pair.Second.Storage.IsReadOnly);
    }
}
