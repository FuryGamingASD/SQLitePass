using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class WebDavVaultProviderTests
{
    private sealed class SyntheticDavHandler : HttpMessageHandler
    {
        private sealed record Resource(byte[] Bytes, string ETag);
        private readonly Dictionary<string, Resource> _resources = new(StringComparer.Ordinal);
        private int _revision;
        private bool _locked;

        public bool DelayOptions { get; set; }
        public bool RejectHead { get; set; }
        public bool SupportsClassTwo { get; set; } = true;
        public bool RejectGet { get; set; }
        public bool PartialPut { get; set; }
        public bool TamperStageGet { get; set; }
        public bool MutateTargetWhenLocked { get; set; }
        public bool MutateTargetBeforeMove { get; set; }
        public bool MutateTargetAfterFinalGet { get; set; }
        public int RevokeLockRequest { get; set; }
        public bool WeakEtags { get; set; }
        public int LockRequests { get; private set; }
        public IReadOnlyDictionary<string, byte[]> Resources => _resources.ToDictionary(pair => pair.Key,
            pair => pair.Value.Bytes.ToArray(), StringComparer.Ordinal);

        public void Seed(Uri uri, byte[] bytes) => _resources[uri.AbsoluteUri] = new Resource(bytes.ToArray(), NextTag());

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string key = request.RequestUri!.AbsoluteUri;
            string method = request.Method.Method;
            if (method == "OPTIONS")
            {
                if (DelayOptions) await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                var options = new HttpResponseMessage(HttpStatusCode.OK);
                options.Headers.TryAddWithoutValidation("DAV", SupportsClassTwo ? "1, 2" : "1");
                return options;
            }
            if (method == "HEAD")
            {
                if (RejectHead) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                if (!_resources.TryGetValue(key, out Resource? resource)) return new HttpResponseMessage(HttpStatusCode.NotFound);
                var head = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent([])
                };
                head.Content.Headers.ContentLength = resource.Bytes.LongLength;
                head.Headers.ETag = MakeEtag(resource.ETag);
                return head;
            }
            if (method == "GET")
            {
                if (RejectGet) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                if (!_resources.TryGetValue(key, out Resource? resource)) return new HttpResponseMessage(HttpStatusCode.NotFound);
                if (request.Headers.TryGetValues("If-Match", out IEnumerable<string>? matches) && !matches.Contains(resource.ETag, StringComparer.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                byte[] bytes = resource.Bytes.ToArray();
                if (TamperStageGet && key.Contains(".sqlitepass-stage-", StringComparison.Ordinal)) bytes[^1] ^= 0x7f;
                var get = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
                get.Headers.ETag = MakeEtag(resource.ETag);
                if (MutateTargetAfterFinalGet && !key.Contains(".sqlitepass-stage-", StringComparison.Ordinal) &&
                    !key.Contains(".sqlitepass-recovery-", StringComparison.Ordinal))
                {
                    MutateTargetAfterFinalGet = false;
                    _resources[key] = new Resource([0x42, 0x19, 0x03], NextTag());
                }
                return get;
            }
            if (method == "PUT")
            {
                byte[] bytes = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
                if (PartialPut)
                {
                    _resources[key] = new Resource(bytes.Take(Math.Max(1, bytes.Length / 2)).ToArray(), NextTag());
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }
                if (_resources.ContainsKey(key)) return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                _resources[key] = new Resource(bytes, NextTag());
                return new HttpResponseMessage(HttpStatusCode.Created);
            }
            if (method == "LOCK")
            {
                LockRequests++;
                bool refresh = request.Headers.Contains("If");
                if (!refresh && LockRequests == RevokeLockRequest) return new HttpResponseMessage(HttpStatusCode.Locked);
                if (refresh) return new HttpResponseMessage(HttpStatusCode.OK);
                if (_locked) return new HttpResponseMessage(HttpStatusCode.Locked);
                _locked = true;
                if (MutateTargetWhenLocked)
                {
                    string targetKey = key[..^".sqlitepass-lock".Length];
                    if (_resources.ContainsKey(targetKey)) _resources[targetKey] = new Resource([0x42, 0x19, 0x01], NextTag());
                }
                var locked = new HttpResponseMessage(HttpStatusCode.OK);
                locked.Headers.TryAddWithoutValidation("Lock-Token", "<urn:uuid:" + Guid.NewGuid().ToString("D") + ">");
                return locked;
            }
            if (method == "UNLOCK")
            {
                _locked = false;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            if (method == "COPY" || method == "MOVE")
            {
                if (!_locked) return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                if (!_resources.TryGetValue(key, out Resource? source)) return new HttpResponseMessage(HttpStatusCode.NotFound);
                if (!request.Headers.TryGetValues("If", out IEnumerable<string>? conditions))
                    return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                string condition = string.Join(" ", conditions);
                if (!condition.Contains("urn:uuid:", StringComparison.Ordinal) ||
                    !condition.Contains("[" + source.ETag + "]", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                string destination = request.Headers.GetValues("Destination").Single();
                if (!Uri.TryCreate(destination, UriKind.Absolute, out Uri? destinationUri))
                    return new HttpResponseMessage(HttpStatusCode.BadRequest);
                string targetKey = destinationUri.AbsoluteUri;
                if (request.Method.Method == "COPY")
                {
                    if (_resources.ContainsKey(targetKey)) return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                    _resources[targetKey] = new Resource(source.Bytes.ToArray(), NextTag());
                    return new HttpResponseMessage(HttpStatusCode.Created);
                }
                if (MutateTargetBeforeMove && _resources.ContainsKey(targetKey))
                    _resources[targetKey] = new Resource([0x42, 0x19, 0x02], NextTag());
                if (_resources.TryGetValue(targetKey, out Resource? currentTarget) &&
                    !condition.Contains("[" + currentTarget.ETag + "]", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                if (request.Headers.TryGetValues("Overwrite", out IEnumerable<string>? overwrite) &&
                    StringComparer.Ordinal.Equals(overwrite.Single(), "F") && _resources.ContainsKey(targetKey))
                    return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                _resources[targetKey] = new Resource(source.Bytes.ToArray(), NextTag());
                _resources.Remove(key);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            if (method == "DELETE")
            {
                _resources.Remove(key);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
        }

        private string NextTag() => "\"synthetic-" + Interlocked.Increment(ref _revision) + "\"";
        private EntityTagHeaderValue MakeEtag(string etag) => WeakEtags
            ? EntityTagHeaderValue.Parse("W/" + etag)
            : EntityTagHeaderValue.Parse(etag);
    }

    private sealed class TestVault : IAsyncDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "SQLitePass-webdav-tests-" + Guid.NewGuid().ToString("N"));
        private readonly MasterKey _master = new("synthetic-webdav-test-key");

        public VaultSession Session { get; private set; } = null!;
        public MasterKey Master => _master;
        public Uri Resource { get; } = new("https://dav.invalid/vaults/current.kpd");

        public async Task InitializeAsync()
        {
            Directory.CreateDirectory(_directory);
            Session = await VaultSession.CreateAsync(Path.Combine(_directory, "local.kpd"), _master,
                new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin",
                kdfParameters: new KdfParameters(1, 8192, 1));
            var group = (await Session.Storage.LoadAllGroupsAsync(Session.Crypto)).Single(item => item.Name == "General");
            await Session.Storage.SaveEntryAsync(new PwEntry { GroupId = group.Id, Title = "Synthetic remote title", Password = "synthetic-webdav-secret" }, Session.Crypto);
        }

        public async ValueTask DisposeAsync()
        {
            if (Session is not null) await Session.DisposeAsync();
            _master.Dispose();
            string path = Path.GetFullPath(_directory);
            if (!path.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(path).StartsWith("SQLitePass-webdav-tests-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid synthetic WebDAV test cleanup path.");
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public async Task UploadStagesVerifiesLocksAndPreservesPreviousRemoteVersion()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler();
        using var provider = CreateProvider(handler);
        RemoteVaultVersion missing = await provider.InspectAsync(vault.Resource);
        Assert.True(missing.IsMissing);
        WebDavVaultUploadResult first = await provider.UploadVaultAsync(vault.Session, vault.Resource, missing);
        Assert.False(first.Version.IsMissing);
        Assert.Null(first.RecoveryCopyUri);

        byte[] previous = handler.Resources[vault.Resource.AbsoluteUri];
        PwGroup general = (await vault.Session.Storage.LoadAllGroupsAsync(vault.Session.Crypto)).Single(item => item.Name == "General");
        await vault.Session.Storage.SaveEntryAsync(new PwEntry { GroupId = general.Id, Title = "Second version", Password = "another-synthetic-secret" }, vault.Session.Crypto);
        WebDavVaultUploadResult second = await provider.UploadVaultAsync(vault.Session, vault.Resource, first.Version);
        Assert.NotNull(second.RecoveryCopyUri);
        Assert.Equal(previous, handler.Resources[second.RecoveryCopyUri!.AbsoluteUri]);
        Assert.Equal(3, handler.LockRequests);
        Assert.False(vault.Session.Crypto.IsDisposed);
        List<PwEntry> afterUploadEntries = await vault.Session.Storage.LoadEntriesAsync(null, vault.Session.Crypto);
        Assert.Equal(2, afterUploadEntries.Count);
        foreach (PwEntry entry in afterUploadEntries) entry.ClearSecrets();
        Assert.DoesNotContain(handler.Resources.Keys, key => key.Contains(".sqlitepass-stage-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConcurrentChangeAfterFinalGetCannotBeReturnedAsVerifiedUploadVersion()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler { MutateTargetAfterFinalGet = true };
        using var provider = CreateProvider(handler);
        RemoteVaultVersion missing = await provider.InspectAsync(vault.Resource);

        await Assert.ThrowsAsync<WebDavRemoteConflictException>(() =>
            provider.UploadVaultAsync(vault.Session, vault.Resource, missing));

        Assert.Equal(new byte[] { 0x42, 0x19, 0x03 }, handler.Resources[vault.Resource.AbsoluteUri]);
    }

    [Fact]
    public async Task DownloadPublishesOnlyAuthenticatedFormatTwoCopyToUnusedPath()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler();
        using var provider = CreateProvider(handler);
        RemoteVaultVersion version = (await provider.UploadVaultAsync(vault.Session, vault.Resource,
            await provider.InspectAsync(vault.Resource))).Version;
        string destination = Path.Combine(Path.GetDirectoryName(vault.Session.Storage.FilePath)!, "downloaded.kpd");

        RemoteVaultVersion downloaded = await provider.DownloadVaultCopyAsync(vault.Resource, destination,
            vault.Session.Crypto, vault.Session.Metadata.VaultId, version);

        Assert.Equal(version.ETag, downloaded.ETag);
        await using VaultSession copy = await VaultSession.OpenAsync(destination, vault.Master,
            new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(true))
            ?? throw new InvalidOperationException("Downloaded vault did not open.");
        Assert.Equal(vault.Session.Metadata.VaultId, copy.Metadata.VaultId);
        Assert.Equal(2, copy.Metadata.FormatVersion);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = destination, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            Assert.Equal(2L, Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture));
        }
        List<PwEntry> entries = await copy.Storage.LoadEntriesAsync(null, copy.Crypto);
        Assert.Single(entries);
        foreach (PwEntry entry in entries) entry.ClearSecrets();
    }

    [Fact]
    public async Task LoginDownloadAuthenticatesRemoteFormatTwoVaultBeforePublishingAndOpening()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler();
        using var provider = CreateProvider(handler);
        RemoteVaultVersion version = (await provider.UploadVaultAsync(vault.Session, vault.Resource,
            await provider.InspectAsync(vault.Resource))).Version;
        string directory = Path.GetDirectoryName(vault.Session.Storage.FilePath)!;
        string destination = Path.Combine(directory, "login-download.kpd");
        using var wrongMaster = new MasterKey("synthetic-wrong-login-key");

        await Assert.ThrowsAsync<CryptographicException>(() => provider.DownloadVaultCopyAsync(vault.Resource,
            Path.Combine(directory, "rejected-login-download.kpd"), wrongMaster, version));
        Assert.False(File.Exists(Path.Combine(directory, "rejected-login-download.kpd")));

        await provider.DownloadVaultCopyAsync(vault.Resource, destination, vault.Master, version);
        await using VaultSession opened = await VaultSession.OpenAsync(destination, vault.Master,
            new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(true))
            ?? throw new InvalidOperationException("Downloaded remote vault did not open.");
        Assert.Equal(vault.Session.Metadata.VaultId, opened.Metadata.VaultId);
        Assert.Equal(2, opened.Metadata.FormatVersion);
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = destination, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        Assert.Equal(2L, Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task PartialUploadLeavesExistingDestinationUntouchedAndCleansStage()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler();
        using var provider = CreateProvider(handler);
        RemoteVaultVersion version = (await provider.UploadVaultAsync(vault.Session, vault.Resource,
            await provider.InspectAsync(vault.Resource))).Version;
        byte[] before = handler.Resources[vault.Resource.AbsoluteUri];
        handler.PartialPut = true;

        await Assert.ThrowsAsync<WebDavRemoteException>(() => provider.UploadVaultAsync(vault.Session, vault.Resource, version));

        Assert.Equal(before, handler.Resources[vault.Resource.AbsoluteUri]);
        Assert.DoesNotContain(handler.Resources.Keys, key => key.Contains(".sqlitepass-stage-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RevokedLockDoesNotReplaceRemoteVault()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler();
        using var provider = CreateProvider(handler);
        RemoteVaultVersion version = (await provider.UploadVaultAsync(vault.Session, vault.Resource,
            await provider.InspectAsync(vault.Resource))).Version;
        byte[] before = handler.Resources[vault.Resource.AbsoluteUri];
        handler.RevokeLockRequest = 3;

        await Assert.ThrowsAsync<WebDavRemoteConflictException>(() => provider.UploadVaultAsync(vault.Session, vault.Resource, version));

        Assert.Equal(before, handler.Resources[vault.Resource.AbsoluteUri]);
    }

    [Fact]
    public async Task DestinationChangedDuringStagingStopsBeforeReplacement()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler();
        using var provider = CreateProvider(handler);
        RemoteVaultVersion version = (await provider.UploadVaultAsync(vault.Session, vault.Resource,
            await provider.InspectAsync(vault.Resource))).Version;
        handler.MutateTargetWhenLocked = true;

        await Assert.ThrowsAsync<WebDavRemoteConflictException>(() => provider.UploadVaultAsync(vault.Session, vault.Resource, version));

        Assert.Equal(new byte[] { 0x42, 0x19, 0x01 }, handler.Resources[vault.Resource.AbsoluteUri]);
    }

    [Fact]
    public async Task RemoteVaultWithDifferentIdentityCannotBeReplaced()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        string directory = Path.GetDirectoryName(vault.Session.Storage.FilePath)!;
        await using VaultSession other = await VaultSession.CreateAsync(Path.Combine(directory, "other.kpd"), vault.Master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin",
            kdfParameters: new KdfParameters(1, 8192, 1));
        string otherSnapshot = await other.Storage.CreateVerifiedRemoteTransferSnapshotAsync(CancellationToken.None);
        var handler = new SyntheticDavHandler();
        try { handler.Seed(vault.Resource, await File.ReadAllBytesAsync(otherSnapshot)); }
        finally { SqliteStorageProvider.DeleteTemporary(otherSnapshot); }
        byte[] before = handler.Resources[vault.Resource.AbsoluteUri];
        using var provider = CreateProvider(handler);
        RemoteVaultVersion version = await provider.InspectAsync(vault.Resource);

        await Assert.ThrowsAsync<InvalidDataException>(() => provider.UploadVaultAsync(vault.Session, vault.Resource, version));

        Assert.Equal(before, handler.Resources[vault.Resource.AbsoluteUri]);
    }

    [Fact]
    public async Task EtagRaceAtMoveIsRejectedByWebDavIfHeader()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler();
        using var provider = CreateProvider(handler);
        RemoteVaultVersion version = (await provider.UploadVaultAsync(vault.Session, vault.Resource,
            await provider.InspectAsync(vault.Resource))).Version;
        handler.MutateTargetBeforeMove = true;

        await Assert.ThrowsAsync<WebDavRemoteConflictException>(() => provider.UploadVaultAsync(vault.Session, vault.Resource, version));

        Assert.Equal(new byte[] { 0x42, 0x19, 0x02 }, handler.Resources[vault.Resource.AbsoluteUri]);
    }

    [Fact]
    public async Task TimeoutRevokedCredentialsAndWeakEtagFailClosed()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var slow = new SyntheticDavHandler { DelayOptions = true };
        using (var provider = CreateProvider(slow, requestTimeout: TimeSpan.FromMilliseconds(30)))
            await Assert.ThrowsAsync<TimeoutException>(() => provider.InspectAsync(vault.Resource));

        var revoked = new SyntheticDavHandler { RejectHead = true };
        revoked.Seed(vault.Resource, [0x01, 0x02]);
        using (var provider = CreateProvider(revoked))
            await Assert.ThrowsAsync<WebDavRemoteException>(() => provider.InspectAsync(vault.Resource));

        var weak = new SyntheticDavHandler { WeakEtags = true };
        weak.Seed(vault.Resource, [0x01, 0x02]);
        using (var provider = CreateProvider(weak))
            await Assert.ThrowsAsync<NotSupportedException>(() => provider.InspectAsync(vault.Resource));

        var noLocks = new SyntheticDavHandler { SupportsClassTwo = false };
        using (var provider = CreateProvider(noLocks))
            await Assert.ThrowsAsync<NotSupportedException>(() => provider.InspectAsync(vault.Resource));
    }

    [Fact]
    public async Task RevokedCredentialsDuringDownloadDoNotPublishLocalCopy()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler();
        using var provider = CreateProvider(handler);
        RemoteVaultVersion version = (await provider.UploadVaultAsync(vault.Session, vault.Resource,
            await provider.InspectAsync(vault.Resource))).Version;
        handler.RejectGet = true;
        string destination = Path.Combine(Path.GetDirectoryName(vault.Session.Storage.FilePath)!, "revoked-download.kpd");

        await Assert.ThrowsAsync<WebDavRemoteException>(() => provider.DownloadVaultCopyAsync(vault.Resource, destination,
            vault.Session.Crypto, vault.Session.Metadata.VaultId, version));

        Assert.False(File.Exists(destination));
    }

    [Fact]
    public async Task StagingHashMismatchNeverReachesCommit()
    {
        await using var vault = new TestVault();
        await vault.InitializeAsync();
        var handler = new SyntheticDavHandler { TamperStageGet = true };
        using var provider = CreateProvider(handler);

        RemoteVaultVersion version = await provider.InspectAsync(vault.Resource);
        await Assert.ThrowsAsync<InvalidDataException>(() => provider.UploadVaultAsync(vault.Session, vault.Resource, version));

        Assert.True((await provider.InspectAsync(vault.Resource)).IsMissing);
        Assert.DoesNotContain(handler.Resources.Keys, key => key.Contains(".sqlitepass-stage-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ResourceUrisRejectCredentialsAndNonHttpsSchemes()
    {
        var handler = new SyntheticDavHandler();
        using var provider = CreateProvider(handler);
        await Assert.ThrowsAsync<ArgumentException>(() => provider.InspectAsync(new Uri("https://user:pass@dav.invalid/vault.kpd")));
        await Assert.ThrowsAsync<ArgumentException>(() => provider.InspectAsync(new Uri("http://dav.invalid/vault.kpd")));
        await Assert.ThrowsAsync<ArgumentException>(() => provider.InspectAsync(new Uri("https://dav.invalid/vault.kpd?token=synthetic")));
    }

    private static WebDavVaultProvider CreateProvider(SyntheticDavHandler handler, TimeSpan? requestTimeout = null)
    {
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        return new WebDavVaultProvider(client, requestTimeout, transferTimeout: TimeSpan.FromSeconds(5), ownsClient: true);
    }
}
