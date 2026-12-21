using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider
{
    public const int MaximumTemplateChoices = 1000;

    // The marker is stored in the encrypted group payload. Replacing it is atomic.
    public Task SetEntryTemplatesGroupAsync(Guid? groupId, long? expectedRevision, Guid? expectedPreviousGroupId, CryptoEngine crypto)
    {
        CheckCrypto(crypto);
        return WriteAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var previous = groups.SingleOrDefault(g => g.IsEntryTemplatesGroup);
            if (previous?.Id != expectedPreviousGroupId)
                throw new VaultConflictException("The templates group changed. Refresh before retrying.");
            var next = groupId.HasValue ? groups.SingleOrDefault(g => g.Id == groupId) : null;
            if (groupId.HasValue && (next == null || next.Revision != expectedRevision ||
                next.Id == metadata.RootGroupId || next.Id == metadata.RecycleBinGroupId))
                throw new VaultConflictException("The selected templates group is unavailable or changed.");
            if (previous?.Id == next?.Id) return;
            if (previous != null) { previous.IsEntryTemplatesGroup = false; WriteGroup(c, tx, previous, key, metadata); }
            if (next != null) { next.IsEntryTemplatesGroup = true; WriteGroup(c, tx, next, key, metadata); }
        });
    }

    private static HashSet<Guid> TemplateGroups(List<PwGroup> groups)
    {
        var root = groups.SingleOrDefault(g => g.IsEntryTemplatesGroup);
        if (root == null) return [];
        var children = groups.Where(g => g.ParentId.HasValue).ToLookup(g => g.ParentId!.Value);
        var ids = new HashSet<Guid> { root.Id };
        var queue = new Queue<Guid>(); queue.Enqueue(root.Id);
        while (queue.TryDequeue(out var id))
            foreach (var child in children[id])
                if (ids.Add(child.Id)) queue.Enqueue(child.Id);
        return ids;
    }

    public Task<IReadOnlyList<AutoTypeCandidate>> ListEntryTemplatesAsync(CryptoEngine crypto, CancellationToken token = default)
    {
        CheckCrypto(crypto);
        return ReadAsync<IReadOnlyList<AutoTypeCandidate>>((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var ids = TemplateGroups(groups);
            List<AutoTypeCandidate> choices = [];
            if (ids.Count == 0) return choices;
            foreach (var entry in EnumerateEntries(c, tx, key, metadata, cancellationToken: token,
                projection: EntrySerialization.TemplateChoiceOptions))
            {
                try
                {
                    if (!ids.Contains(entry.GroupId)) continue;
                    if (choices.Count == MaximumTemplateChoices)
                        throw new VaultConflictException("Too many entry templates. Reduce the templates group to 1,000 entries.");
                    choices.Add(new(entry.Id, entry.Revision, entry.Title) { UserName = entry.UserName });
                }
                finally { entry.ClearSecrets(); }
            }
            return choices.OrderBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Id).ToArray();
        }, token);
    }

    public async Task<EntryEditDraft> OpenTemplateDraftAsync(Guid templateId, long expectedRevision, Guid destinationId,
        CryptoEngine crypto, CancellationToken token = default)
    {
        CheckCrypto(crypto);
        var copy = await ReadAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var ids = TemplateGroups(groups);
            if (!groups.Any(g => g.Id == destinationId) || destinationId == metadata.RecycleBinGroupId || ids.Contains(destinationId))
                throw new VaultConflictException("Choose a destination outside the templates group and recycle bin.");
            var template = ReadEntries(c, tx, key, metadata, entryId: templateId, cancellationToken: token).SingleOrDefault()
                ?? throw new VaultConflictException("The template no longer exists.");
            try
            {
                if (template.Revision != expectedRevision || !ids.Contains(template.GroupId))
                    throw new VaultConflictException("The template changed. Refresh before retrying.");
                var result = template.DeepClone(newIdentity: true);
                result.GroupId = destinationId;
                return result;
            }
            finally { template.ClearSecrets(); }
        }, token).ConfigureAwait(false);
        try { token.ThrowIfCancellationRequested(); return EntryEditDraft.Create(copy); }
        finally { copy.ClearSecrets(); }
    }
}
