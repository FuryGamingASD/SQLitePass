using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed record RemoteVaultVersion(string ResourceKey, string? ETag, long? ContentLength)
{
    public bool IsMissing => ETag is null;
}

public sealed record WebDavVaultUploadResult(RemoteVaultVersion Version, Uri? RecoveryCopyUri,
    bool LockReleased, long UploadedBytes);

public sealed class WebDavRemoteConflictException(string message) : IOException(message);

public sealed class WebDavRemoteException(string message, HttpStatusCode? statusCode = null, Exception? inner = null)
    : IOException(message, inner)
{
    public HttpStatusCode? StatusCode { get; } = statusCode;
}

/// <summary>
/// Transfers encrypted SQLitePass Format 2 vault copies through a strict WebDAV class-2 profile.
/// The remote resource is never opened as a live SQLite database.
/// </summary>
public sealed class WebDavVaultProvider : IDisposable
{
    public const long MaximumRemoteVaultBytes = 4L * 1024 * 1024 * 1024;
    private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DefaultTransferTimeout = TimeSpan.FromMinutes(30);
    private readonly HttpClient _client;
    private readonly TimeSpan _requestTimeout;
    private readonly TimeSpan _transferTimeout;
    private readonly bool _ownsClient;
    private bool _disposed;

    public WebDavVaultProvider(HttpClient client, TimeSpan? requestTimeout = null,
        TimeSpan? transferTimeout = null, bool ownsClient = false)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _requestTimeout = requestTimeout ?? DefaultRequestTimeout;
        _transferTimeout = transferTimeout ?? DefaultTransferTimeout;
        if (_requestTimeout <= TimeSpan.Zero || _transferTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(requestTimeout), "Timeout WebDAV non valido.");
        _ownsClient = ownsClient;
    }

    public static HttpClient CreateSecureClient(NetworkCredential? credential = null)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseDefaultCredentials = false
        };
        if (credential is not null)
        {
            handler.Credentials = credential;
            handler.PreAuthenticate = true;
        }
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public async Task<RemoteVaultVersion> InspectAsync(Uri resourceUri,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        Uri resource = ValidateResourceUri(resourceUri);
        await RequireClassTwoAsync(resource, cancellationToken).ConfigureAwait(false);
        return await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WebDavVaultUploadResult> UploadVaultAsync(VaultSession session, Uri resourceUri,
        RemoteVaultVersion expectedVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        return await UploadVaultAsync(session.Storage, session.Crypto, session.Metadata, resourceUri,
            expectedVersion, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WebDavVaultUploadResult> UploadVaultAsync(SqliteStorageProvider storage, CryptoEngine crypto,
        VaultMetadata metadata, Uri resourceUri, RemoteVaultVersion expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(crypto);
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(expectedVersion);
        Uri resource = ValidateResourceUri(resourceUri);
        ValidateVersionBinding(resource, expectedVersion);
        await RequireClassTwoAsync(resource, cancellationToken).ConfigureAwait(false);

        string snapshot = await storage.CreateVerifiedRemoteTransferSnapshotAsync(cancellationToken).ConfigureAwait(false);
        string? existingLocalCopy = null;
        Uri stageUri = CreateSiblingUri(resource, ".sqlitepass-stage-" + Guid.NewGuid().ToString("N"));
        Uri? recoveryUri = null;
        string? lockToken = null;
        bool lockReleased = true;
        bool replacementVerified = false;
        Exception? operationFailure = null;
        Exception? lockReleaseFailure = null;
        try
        {
            RemoteVaultVersion beforeUpload = await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
            EnsureSameVersion(expectedVersion, beforeUpload, "Il vault remoto è cambiato prima del trasferimento.");

            (long snapshotLength, byte[] snapshotHash) = await HashFileAsync(snapshot, cancellationToken).ConfigureAwait(false);
            try
            {
                if (snapshotLength > MaximumRemoteVaultBytes)
                    throw new WebDavRemoteException("Il vault supera il limite remoto configurato di 4 GiB.");
                await PutStageAsync(stageUri, snapshot, cancellationToken).ConfigureAwait(false);
                RemoteVaultVersion stagedVersion = await ReadVersionAsync(stageUri, cancellationToken).ConfigureAwait(false);
                if (stagedVersion.IsMissing)
                    throw new InvalidDataException("Il server WebDAV non ha conservato il file temporaneo caricato.");
                (long stagedLength, byte[] stagedHash) = await HashRemoteFileAsync(stageUri, stagedVersion,
                    cancellationToken).ConfigureAwait(false);
                try
                {
                    if (snapshotLength != stagedLength || !CryptographicOperations.FixedTimeEquals(snapshotHash, stagedHash))
                        throw new InvalidDataException("La copia remota in staging non corrisponde allo snapshot verificato.");
                }
                finally { CryptographicOperations.ZeroMemory(stagedHash); }

                Uri lockUri = CreateSiblingUri(resource, ".sqlitepass-lock");
                if (!expectedVersion.IsMissing)
                {
                    existingLocalCopy = CreatePrivateTransferPath("previous");
                    await DownloadResourceAsync(resource, expectedVersion, existingLocalCopy, cancellationToken).ConfigureAwait(false);
                    EnsureSameVersion(expectedVersion, await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false),
                        "Il vault remoto è cambiato durante il controllo autenticato.");
                    await ValidateAuthenticatedCandidateAsync(existingLocalCopy, crypto,
                        metadata.VaultId, cancellationToken).ConfigureAwait(false);
                }

                lockToken = await AcquireLockAsync(lockUri, cancellationToken).ConfigureAwait(false);
                RemoteVaultVersion atCommitStart = await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
                EnsureSameVersion(expectedVersion, atCommitStart, "Il vault remoto è cambiato durante il trasferimento. Scaricare la copia aggiornata e risolvere il conflitto.");

                if (!atCommitStart.IsMissing)
                {
                    recoveryUri = CreateSiblingUri(resource, ".sqlitepass-recovery-" + Guid.NewGuid().ToString("N") + ".kpd");
                    await CopyRecoveryAsync(resource, recoveryUri, lockUri, lockToken, atCommitStart,
                        cancellationToken).ConfigureAwait(false);
                    await ReleaseLockAsync(lockUri, lockToken, CancellationToken.None).ConfigureAwait(false);
                    lockToken = null;

                    (long recoveryLength, byte[] recoveryHash) = await HashRemoteFileAsync(recoveryUri,
                        await ReadVersionAsync(recoveryUri, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
                    try
                    {
                        string previousCopy = existingLocalCopy ?? throw new InvalidOperationException("La copia remota autenticata non è disponibile.");
                        (long previousLength, byte[] previousHash) = await HashFileAsync(previousCopy, cancellationToken).ConfigureAwait(false);
                        try
                        {
                            if (recoveryLength != previousLength || !CryptographicOperations.FixedTimeEquals(recoveryHash, previousHash))
                                throw new InvalidDataException("La copia remota di recupero non corrisponde alla versione precedente.");
                        }
                        finally { CryptographicOperations.ZeroMemory(previousHash); }
                    }
                    finally { CryptographicOperations.ZeroMemory(recoveryHash); }

                    lockToken = await AcquireLockAsync(lockUri, cancellationToken).ConfigureAwait(false);
                    RemoteVaultVersion beforeMove = await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
                    EnsureSameVersion(expectedVersion, beforeMove, "Il vault remoto è cambiato durante la verifica della copia di recupero.");
                }

                await MoveStageIntoPlaceAsync(stageUri, resource, lockUri, lockToken, stagedVersion,
                    expectedVersion, cancellationToken).ConfigureAwait(false);
                await ReleaseLockAsync(lockUri, lockToken, CancellationToken.None).ConfigureAwait(false);
                lockToken = null;
                RemoteVaultVersion verifiedVersion = await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
                if (verifiedVersion.IsMissing)
                    throw new InvalidDataException("Il vault remoto non è presente dopo la pubblicazione.");
                (long finalLength, byte[] finalHash) = await HashRemoteFileAsync(resource, verifiedVersion,
                    cancellationToken).ConfigureAwait(false);
                try
                {
                    if (finalLength != snapshotLength || !CryptographicOperations.FixedTimeEquals(finalHash, snapshotHash))
                        throw new WebDavRemoteConflictException("Il server ha risposto in modo incerto alla sostituzione. Il vault remoto non coincide con lo snapshot caricato.");
                }
                finally { CryptographicOperations.ZeroMemory(finalHash); }
                RemoteVaultVersion committed = await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
                if (committed.IsMissing) throw new InvalidDataException("Il vault remoto non è presente dopo la pubblicazione.");
                EnsureSameVersion(verifiedVersion, committed,
                    "Il vault remoto è cambiato dopo la verifica dei byte pubblicati. Scaricare la versione corrente e ripetere il confronto.");
                replacementVerified = true;
                return new WebDavVaultUploadResult(committed, recoveryUri, LockReleased: true, snapshotLength);
            }
            finally { CryptographicOperations.ZeroMemory(snapshotHash); }
        }
        catch (Exception ex)
        {
            operationFailure = ex;
            throw;
        }
        finally
        {
            if (lockToken is not null)
            {
                try
                {
                    await ReleaseLockAsync(CreateSiblingUri(resource, ".sqlitepass-lock"), lockToken, CancellationToken.None).ConfigureAwait(false);
                    lockReleased = true;
                }
                catch (Exception ex) when (ex is HttpRequestException or WebDavRemoteException or OperationCanceledException or TimeoutException)
                { lockReleased = false; lockReleaseFailure = ex; }
            }
            try { await DeleteRemoteBestEffortAsync(stageUri, CancellationToken.None).ConfigureAwait(false); }
            catch (Exception ex) when (ex is HttpRequestException or WebDavRemoteException or OperationCanceledException or TimeoutException) { }
            try { if (existingLocalCopy is not null) SqliteStorageProvider.DeleteTemporary(existingLocalCopy); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            try { SqliteStorageProvider.DeleteTemporary(snapshot); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (!lockReleased)
            {
                string message = replacementVerified
                    ? "Il vault remoto è stato verificato, ma il lock WebDAV non è stato rilasciato. Scadrà secondo la policy del server."
                    : "L’operazione è terminata senza una sostituzione verificata e il lock WebDAV non è stato rilasciato. Scadrà secondo la policy del server.";
                if (operationFailure is not null)
                    throw new AggregateException(message, operationFailure, lockReleaseFailure!);
                throw new WebDavRemoteException(message, inner: lockReleaseFailure);
            }
        }
    }

    public async Task<RemoteVaultVersion> DownloadVaultCopyAsync(Uri resourceUri, string destinationPath,
        CryptoEngine crypto, Guid expectedVaultId, RemoteVaultVersion expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(crypto);
        ArgumentNullException.ThrowIfNull(expectedVersion);
        Uri resource = ValidateResourceUri(resourceUri);
        ValidateVersionBinding(resource, expectedVersion);
        await RequireClassTwoAsync(resource, cancellationToken).ConfigureAwait(false);
        RemoteVaultVersion current = await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
        EnsureSameVersion(expectedVersion, current, "Il vault remoto è cambiato. Aggiornare la versione prima di scaricarlo.");
        if (current.IsMissing) throw new FileNotFoundException("Il vault WebDAV non esiste.");

        string downloadPath = CreatePrivateTransferPath("download");
        try
        {
            await DownloadResourceAsync(resource, current, downloadPath, cancellationToken).ConfigureAwait(false);
            RemoteVaultVersion afterDownload = await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
            EnsureSameVersion(current, afterDownload, "Il vault remoto è cambiato durante il download. La copia locale non è stata pubblicata.");
            await SqliteStorageProvider.RecoverAuthenticatedRemoteCopyAsync(downloadPath, destinationPath, crypto,
                expectedVaultId,
                cancellationToken).ConfigureAwait(false);
            return afterDownload;
        }
        finally { SqliteStorageProvider.DeleteTemporary(downloadPath); }
    }

    public async Task<RemoteVaultVersion> DownloadVaultCopyAsync(Uri resourceUri, string destinationPath,
        MasterKey masterKey, RemoteVaultVersion expectedVersion, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(masterKey);
        ArgumentNullException.ThrowIfNull(expectedVersion);
        Uri resource = ValidateResourceUri(resourceUri);
        ValidateVersionBinding(resource, expectedVersion);
        await RequireClassTwoAsync(resource, cancellationToken).ConfigureAwait(false);
        RemoteVaultVersion current = await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
        EnsureSameVersion(expectedVersion, current, "Il vault remoto è cambiato. Aggiornare la versione prima di scaricarlo.");
        if (current.IsMissing) throw new FileNotFoundException("Il vault WebDAV non esiste.");

        string downloadPath = CreatePrivateTransferPath("download");
        try
        {
            await DownloadResourceAsync(resource, current, downloadPath, cancellationToken).ConfigureAwait(false);
            RemoteVaultVersion afterDownload = await ReadVersionAsync(resource, cancellationToken).ConfigureAwait(false);
            EnsureSameVersion(current, afterDownload, "Il vault remoto è cambiato durante il download. La copia locale non è stata pubblicata.");
            await SqliteStorageProvider.RecoverFormatTwoRemoteCopyAsync(downloadPath, destinationPath, masterKey,
                cancellationToken).ConfigureAwait(false);
            return afterDownload;
        }
        finally { SqliteStorageProvider.DeleteTemporary(downloadPath); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_ownsClient) _client.Dispose();
    }

    private async Task RequireClassTwoAsync(Uri resource, CancellationToken cancellationToken)
    {
        string path = resource.AbsolutePath;
        int separator = path.LastIndexOf('/');
        Uri collection = new UriBuilder(resource)
        {
            Path = separator < 0 ? "/" : path[..(separator + 1)],
            Query = string.Empty,
            Fragment = string.Empty
        }.Uri;
        using var request = new HttpRequestMessage(HttpMethod.Options, collection);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        EnsureNoRedirect(response);
        if (!response.IsSuccessStatusCode)
            throw CreateRemoteException("Il server non ha accettato OPTIONS WebDAV.", response.StatusCode);
        if (!response.Headers.TryGetValues("DAV", out IEnumerable<string>? values) ||
            !values.SelectMany(value => value.Split(',')).Any(value => StringComparer.Ordinal.Equals(value.Trim(), "2")))
            throw new NotSupportedException("È supportato solo WebDAV class 2 con lock esclusivo. Nessuna scrittura remota è stata eseguita.");
    }

    private async Task<RemoteVaultVersion> ReadVersionAsync(Uri resource, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, resource);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        EnsureNoRedirect(response);
        if (response.StatusCode == HttpStatusCode.NotFound) return MissingVersion(resource);
        if (!response.IsSuccessStatusCode)
            throw CreateRemoteException("Non è stato possibile leggere la versione WebDAV.", response.StatusCode);
        string etag = RequireStrongEtag(response);
        long? length = response.Content.Headers.ContentLength;
        if (length is > MaximumRemoteVaultBytes)
            throw new WebDavRemoteException("Il vault remoto supera il limite configurato di 4 GiB.");
        return new RemoteVaultVersion(ResourceKey(resource), etag, length);
    }

    private async Task PutStageAsync(Uri stage, string localPath, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, stage);
        await using var stream = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        request.Content = new StreamContent(stream, 128 * 1024);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.sqlitepass.vault");
        request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using HttpResponseMessage response = await SendAsync(request, cancellationToken, transfer: true).ConfigureAwait(false);
        EnsureNoRedirect(response);
        if (response.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict)
            throw new WebDavRemoteConflictException("Il nome temporaneo remoto è già occupato. Ripetere l’operazione.");
        if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.NoContent))
            throw CreateRemoteException("Il caricamento dello staging WebDAV non è riuscito.", response.StatusCode);
    }

    private async Task<string> AcquireLockAsync(Uri lockUri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(new HttpMethod("LOCK"), lockUri)
        {
            Content = new StringContent("<?xml version=\"1.0\" encoding=\"utf-8\"?><d:lockinfo xmlns:d=\"DAV:\"><d:lockscope><d:exclusive/></d:lockscope><d:locktype><d:write/></d:locktype><d:owner>SQLitePass</d:owner></d:lockinfo>",
                Encoding.UTF8, "application/xml")
        };
        request.Headers.TryAddWithoutValidation("Depth", "0");
        request.Headers.TryAddWithoutValidation("Timeout", "Second-1800");
        using HttpResponseMessage response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        EnsureNoRedirect(response);
        if (response.StatusCode == HttpStatusCode.Locked)
            throw new WebDavRemoteConflictException("Un altro client mantiene il lock del vault remoto.");
        if (!response.IsSuccessStatusCode)
            throw CreateRemoteException("Il server non ha concesso il lock remoto.", response.StatusCode);
        if (!response.Headers.TryGetValues("Lock-Token", out IEnumerable<string>? values))
            throw new InvalidDataException("La risposta WebDAV non contiene il Lock-Token obbligatorio.");
        string token = values.SingleOrDefault()?.Trim() ?? string.Empty;
        if (!token.StartsWith('<') || !token.EndsWith('>') || token.Any(char.IsControl))
            throw new InvalidDataException("Il Lock-Token WebDAV non è valido.");
        return token;
    }

    private async Task CopyRecoveryAsync(Uri source, Uri destination, Uri lockUri, string token,
        RemoteVaultVersion expected, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(new HttpMethod("COPY"), source);
        request.Headers.TryAddWithoutValidation("Destination", destination.AbsoluteUri);
        request.Headers.TryAddWithoutValidation("Overwrite", "F");
        request.Headers.TryAddWithoutValidation("If", BuildIfHeader(lockUri, token, source, expected));
        using HttpResponseMessage response = await SendAsync(request, cancellationToken, transfer: true).ConfigureAwait(false);
        EnsureNoRedirect(response);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed)
            throw new WebDavRemoteConflictException("La versione remota è cambiata prima della creazione della recovery copy.");
        if (response.StatusCode != HttpStatusCode.Created)
            throw CreateRemoteException("La recovery copy remota non è stata creata.", response.StatusCode);
    }

    private async Task MoveStageIntoPlaceAsync(Uri stage, Uri target, Uri lockUri, string token,
        RemoteVaultVersion staged, RemoteVaultVersion expected, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(new HttpMethod("MOVE"), stage);
        request.Headers.TryAddWithoutValidation("Destination", target.AbsoluteUri);
        request.Headers.TryAddWithoutValidation("Overwrite", expected.IsMissing ? "F" : "T");
        request.Headers.TryAddWithoutValidation("If", BuildMoveIfHeader(lockUri, token, stage, staged, target, expected));
        try
        {
            using HttpResponseMessage response = await SendAsync(request, cancellationToken, transfer: true).ConfigureAwait(false);
            EnsureNoRedirect(response);
            if (response.StatusCode == HttpStatusCode.PreconditionFailed)
                throw new WebDavRemoteConflictException("La versione remota è cambiata prima della sostituzione. Scaricare la copia aggiornata e risolvere il conflitto.");
            if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.NoContent))
                throw CreateRemoteException("La sostituzione WebDAV non è riuscita.", response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or TimeoutException)
        {
            // A lost response can follow a completed MOVE. The caller verifies the exact target bytes.
            RemoteVaultVersion current = await ReadVersionAsync(target, cancellationToken).ConfigureAwait(false);
            if (current.IsMissing) throw;
        }
    }

    private async Task DownloadResourceAsync(Uri resource, RemoteVaultVersion version, string destination,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, resource);
        if (!version.IsMissing) request.Headers.TryAddWithoutValidation("If-Match", version.ETag);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken, transfer: true).ConfigureAwait(false);
        EnsureNoRedirect(response);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed)
            throw new WebDavRemoteConflictException("Il file remoto è cambiato durante il download.");
        if (!response.IsSuccessStatusCode)
            throw CreateRemoteException("Il download WebDAV non è riuscito.", response.StatusCode);
        string responseEtag = RequireStrongEtag(response);
        if (!StringComparer.Ordinal.Equals(responseEtag, version.ETag))
            throw new WebDavRemoteConflictException("La risposta GET non corrisponde alla versione remota letta.");
        long? declaredLength = response.Content.Headers.ContentLength;
        if (declaredLength is > MaximumRemoteVaultBytes)
            throw new WebDavRemoteException("Il vault remoto supera il limite configurato di 4 GiB.");

        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        byte[] buffer = new byte[128 * 1024];
        long total = 0;
        try
        {
            while (true)
            {
                int read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0) break;
                total += read;
                if (total > MaximumRemoteVaultBytes)
                    throw new WebDavRemoteException("Il download ha superato il limite configurato di 4 GiB.");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
            if (declaredLength.HasValue && total != declaredLength.Value)
                throw new InvalidDataException("La lunghezza ricevuta dal server non coincide con Content-Length.");
            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            output.Flush(flushToDisk: true);
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }

    private async Task<(long Length, byte[] Hash)> HashRemoteFileAsync(Uri resource,
        RemoteVaultVersion expected, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, resource);
        if (!expected.IsMissing) request.Headers.TryAddWithoutValidation("If-Match", expected.ETag);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken, transfer: true).ConfigureAwait(false);
        EnsureNoRedirect(response);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed)
            throw new WebDavRemoteConflictException("La risorsa è cambiata durante la verifica.");
        if (!response.IsSuccessStatusCode) throw CreateRemoteException("Non è stato possibile verificare la risorsa WebDAV.", response.StatusCode);
        string etag = RequireStrongEtag(response);
        if (!StringComparer.Ordinal.Equals(etag, expected.ETag))
            throw new WebDavRemoteConflictException("La risorsa è cambiata durante la verifica.");
        await using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[128 * 1024];
        long total = 0;
        try
        {
            while (true)
            {
                int read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0) break;
                total += read;
                if (total > MaximumRemoteVaultBytes) throw new WebDavRemoteException("La risorsa supera il limite configurato di 4 GiB.");
                hash.AppendData(buffer, 0, read);
            }
            if (response.Content.Headers.ContentLength is long length && total != length)
                throw new InvalidDataException("La lunghezza ricevuta dal server non coincide con Content-Length.");
            return (total, hash.GetHashAndReset());
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }

    private async Task DeleteRemoteBestEffortAsync(Uri resource, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, resource);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent or HttpStatusCode.OK) return;
        throw CreateRemoteException("Pulizia dello staging remoto non riuscita.", response.StatusCode);
    }

    private async Task ReleaseLockAsync(Uri lockUri, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(new HttpMethod("UNLOCK"), lockUri);
        request.Headers.TryAddWithoutValidation("Lock-Token", token);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        EnsureNoRedirect(response);
        if (!response.IsSuccessStatusCode)
            throw CreateRemoteException("Il lock WebDAV non è stato rilasciato.", response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken,
        bool transfer = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(transfer ? _transferTimeout : _requestTimeout);
        try { return await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        { throw new TimeoutException("La richiesta WebDAV ha superato il timeout configurato.", ex); }
    }

    private static string BuildIfHeader(Uri lockUri, string token, Uri resource, RemoteVaultVersion version)
    {
        string header = $"<{lockUri.AbsoluteUri}> ({token})";
        if (!version.IsMissing) header += $" <{resource.AbsoluteUri}> ([{version.ETag}])";
        return header;
    }

    private static string BuildMoveIfHeader(Uri lockUri, string token, Uri stage, RemoteVaultVersion stageVersion,
        Uri target, RemoteVaultVersion targetVersion)
    {
        string header = $"<{lockUri.AbsoluteUri}> ({token}) <{stage.AbsoluteUri}> ([{stageVersion.ETag}])";
        if (!targetVersion.IsMissing) header += $" <{target.AbsoluteUri}> ([{targetVersion.ETag}])";
        return header;
    }

    private static Uri ValidateResourceUri(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri || !StringComparer.OrdinalIgnoreCase.Equals(uri.Scheme, Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException("Il vault remoto richiede un URL HTTPS assoluto senza credenziali, query o frammento.", nameof(uri));
        if (string.IsNullOrWhiteSpace(uri.Host) || uri.AbsolutePath.EndsWith('/'))
            throw new ArgumentException("Indicare l’URL HTTPS completo di una risorsa WebDAV file.", nameof(uri));
        return uri;
    }

    private static Uri CreateSiblingUri(Uri resource, string suffix) =>
        new UriBuilder(resource) { Path = resource.AbsolutePath + suffix, Query = string.Empty, Fragment = string.Empty }.Uri;

    private static string RequireStrongEtag(HttpResponseMessage response)
    {
        EntityTagHeaderValue? etag = response.Headers.ETag;
        if (etag is null || etag.IsWeak || string.IsNullOrWhiteSpace(etag.Tag))
            throw new NotSupportedException("Il server WebDAV deve fornire un ETag forte per il controllo delle revisioni.");
        return etag.Tag;
    }

    private static RemoteVaultVersion MissingVersion(Uri resource) => new(ResourceKey(resource), null, null);
    private static string ResourceKey(Uri resource) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(resource.AbsoluteUri)));

    private static void ValidateVersionBinding(Uri resource, RemoteVaultVersion version)
    {
        if (!StringComparer.Ordinal.Equals(ResourceKey(resource), version.ResourceKey))
            throw new ArgumentException("La versione remota appartiene a un altro URL.", nameof(version));
    }

    private static void EnsureSameVersion(RemoteVaultVersion expected, RemoteVaultVersion current, string message)
    {
        if (expected.IsMissing != current.IsMissing || !StringComparer.Ordinal.Equals(expected.ETag, current.ETag))
            throw new WebDavRemoteConflictException(message);
    }

    private static string CreatePrivateTransferPath(string label)
    {
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SQLitePass", "remote-transfer");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, label + "-" + Guid.NewGuid().ToString("N") + ".kpd");
    }

    private static async Task<(long Length, byte[] Hash)> HashFileAsync(string path, CancellationToken cancellationToken)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[128 * 1024];
        long total = 0;
        try
        {
            while (true)
            {
                int read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0) break;
                total += read;
                if (total > MaximumRemoteVaultBytes) throw new WebDavRemoteException("Il vault supera il limite configurato di 4 GiB.");
                hash.AppendData(buffer, 0, read);
            }
            return (total, hash.GetHashAndReset());
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }

    private static async Task ValidateAuthenticatedCandidateAsync(string path, CryptoEngine crypto, Guid expectedVaultId,
        CancellationToken cancellationToken)
    {
        using var storage = new SqliteStorageProvider(path, enableBackup: false);
        if (!await storage.CheckDatabaseIntegrityAsync().ConfigureAwait(false))
            throw new InvalidDataException("La versione remota precedente non supera PRAGMA integrity_check.");
        VaultMetadata metadata = await storage.LoadVaultMetadataAsync().ConfigureAwait(false)
            ?? throw new InvalidDataException("La versione remota non contiene metadata vault.");
        if (metadata.FormatVersion != 2 || metadata.VaultId != expectedVaultId)
            throw new InvalidDataException("La versione remota non è una copia Format 2 dello stesso vault.");
        CryptoEngine validationCrypto = crypto.Clone();
        try { await storage.AuthenticateAsync(validationCrypto).ConfigureAwait(false); }
        catch { validationCrypto.Dispose(); throw; }
        VaultSnapshot? snapshot = null;
        try
        {
            snapshot = await storage.LoadSnapshotAsync(validationCrypto, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (snapshot is not null)
            {
                foreach (PwEntry entry in snapshot.Entries) entry.ClearSecrets();
                foreach (PwGroup group in snapshot.Groups)
                {
                    group.ClearNotes();
                    foreach (string key in group.CustomData.Keys.ToArray()) group.CustomData[key] = string.Empty;
                    group.CustomData.Clear();
                }
                foreach (PwCustomIcon icon in snapshot.Metadata.CustomIcons) icon.Clear();
                snapshot.Metadata.CustomIcons.Clear();
                snapshot.Metadata.DefaultUserName = string.Empty;
                snapshot.Metadata.Description = string.Empty;
            }
        }
    }

    private static WebDavRemoteException CreateRemoteException(string message, HttpStatusCode statusCode) =>
        new($"{message} HTTP {(int)statusCode}.", statusCode);

    private static void EnsureNoRedirect(HttpResponseMessage response)
    {
        if ((int)response.StatusCode is >= 300 and <= 399)
            throw new WebDavRemoteException("Il server ha risposto con un redirect. I redirect WebDAV non sono seguiti.", response.StatusCode);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
