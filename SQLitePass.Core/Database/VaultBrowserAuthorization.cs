using System.Security.Cryptography;
using System.Text;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider
{
    private const int MaximumBrowserEntryCandidates = 512;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public Task<IReadOnlyList<BrowserEntryCandidate>> FindBrowserEntryCandidatesAsync(BrowserOrigin origin,
        CryptoEngine crypto, CancellationToken cancellationToken)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata, EntrySerialization.BrowserGroupOptions);
            var candidates = new List<BrowserEntryCandidate>();
            try
            {
                ValidateTree(groups, []);
                ValidateSystemGroups(groups, metadata);
                var groupsById = groups.ToDictionary(group => group.Id);
                foreach (PwEntry entry in EnumerateEntries(connection, transaction, key, metadata,
                             includeDetails: false, cancellationToken: cancellationToken,
                             projection: EntrySerialization.BrowserCandidateOptions))
                {
                    try
                    {
                        if (!IsEligibleBrowserGroup(entry.GroupId, groupsById, metadata) ||
                            !BrowserOrigin.TryParsePageUrl(entry.Url, out BrowserOrigin entryOrigin) || entryOrigin != origin)
                            continue;
                        if (candidates.Count >= MaximumBrowserEntryCandidates)
                            throw new InvalidOperationException("Too many entries match this browser origin.");
                        candidates.Add(new BrowserEntryCandidate(entry.Id, entry.Revision, entry.Title,
                            entry.UserName, groupsById[entry.GroupId].Name));
                    }
                    finally { entry.ClearSecrets(); }
                }
                return (IReadOnlyList<BrowserEntryCandidate>)candidates
                    .OrderBy(item => item.Title, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(item => item.UserName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(item => item.EntryId)
                    .ToArray();
            }
            finally { foreach (PwGroup group in groups) ClearGroupCustomData(group); }
        }, cancellationToken);
    }

    internal Task<BrowserCredentialMaterial?> LoadBrowserCredentialMaterialAsync(Guid entryId, long revision,
        BrowserOrigin origin, CryptoEngine crypto, CancellationToken cancellationToken)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            PwEntry? entry = ReadEntries(connection, transaction, key, metadata, entryId: entryId,
                includeDetails: false, cancellationToken: cancellationToken,
                projection: EntrySerialization.BrowserCredentialOptions).SingleOrDefault();
            if (entry == null) return null;
            List<PwGroup>? groups = null;
            try
            {
                if (entry.Revision != revision || !BrowserOrigin.TryParsePageUrl(entry.Url, out BrowserOrigin storedOrigin) ||
                    storedOrigin != origin) return null;
                groups = ReadGroups(connection, transaction, key, metadata, EntrySerialization.BrowserGroupOptions);
                ValidateTree(groups, []);
                ValidateSystemGroups(groups, metadata);
                if (!IsEligibleBrowserGroup(entry.GroupId, groups.ToDictionary(group => group.Id), metadata)) return null;
                byte[] userName = StrictUtf8.GetBytes(entry.UserName);
                byte[] password;
                try { password = StrictUtf8.GetBytes(entry.Password); }
                catch { CryptographicOperations.ZeroMemory(userName); throw; }
                return new BrowserCredentialMaterial(userName, password);
            }
            finally
            {
                entry.ClearSecrets();
                if (groups != null) foreach (PwGroup group in groups) ClearGroupCustomData(group);
            }
        }, cancellationToken);
    }

    // This read returns only a match result. Credential fields are excluded from deserialization.
    internal Task<bool> MatchesBrowserEntryAsync(Guid entryId, long revision, BrowserOrigin origin,
        CryptoEngine crypto, CancellationToken cancellationToken)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            var entry = ReadEntries(connection, transaction, key, metadata, entryId: entryId,
                cancellationToken: cancellationToken, projection: EntrySerialization.BrowserBindingOptions).SingleOrDefault();
            if (entry == null) return false;
            List<PwGroup>? groups = null;
            try
            {
                if (entry.Revision != revision || !BrowserOrigin.TryParsePageUrl(entry.Url, out var storedOrigin) ||
                    storedOrigin != origin) return false;
                groups = ReadGroups(connection, transaction, key, metadata);
                ValidateTree(groups, []);
                ValidateSystemGroups(groups, metadata);
                return IsEligibleBrowserGroup(entry.GroupId, groups.ToDictionary(group => group.Id), metadata);
            }
            finally
            {
                entry.ClearSecrets();
                if (groups != null) foreach (var group in groups) group.ClearNotes();
            }
        }, cancellationToken);
    }

    private static bool IsEligibleBrowserGroup(Guid groupId, IReadOnlyDictionary<Guid, PwGroup> groups, VaultMetadata metadata)
    {
        var visited = new HashSet<Guid>();
        Guid currentId = groupId;
        while (visited.Add(currentId) && groups.TryGetValue(currentId, out PwGroup? group))
        {
            if (group.IsRecycleBin || group.IsEntryTemplatesGroup) return false;
            if (currentId == metadata.RootGroupId) return true;
            if (group.ParentId is not Guid parentId) return false;
            currentId = parentId;
        }
        return false;
    }
}
