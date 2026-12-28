using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider
{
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
                return groups.Any(group => group.Id == entry.GroupId && !group.IsRecycleBin);
            }
            finally
            {
                entry.ClearSecrets();
                if (groups != null) foreach (var group in groups) group.ClearNotes();
            }
        }, cancellationToken);
    }
}
