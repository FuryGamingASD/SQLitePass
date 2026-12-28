# Recycle bin hierarchy

The Phase 1 group and history contract is reconciled with #235, #236 and #237. RecycleHierarchyTests and KeePassXmlExportTests cover the hierarchy, while the real KeePass verifier checks system navigation. History size policy and downgrade limits are described in the linked retention and storage contracts.

## Behavior

Deleting a folder moves its entire subtree into the system recycle bin. Empty folders, group metadata and entry membership remain intact. Restore a folder to an active destination to restore its subtree. Emptying the bin permanently removes its entries and folders after checking the complete set of revisions and creating a recovery backup. Individual entries may also be restored to an active folder.

The bin and all descendants are excluded from normal search, Auto-Type, reference resolution and OTP. An explicit recycle-bin view can search deleted entries. Group search and Auto-Type settings cannot override this exclusion. The root and bin remain protected system groups. Restoring a subtree makes its original group settings effective again.

## Storage and compatibility

The native Format 2 schema is unchanged. Recycled status is derived from authenticated parent links when groups are read. Folder moves and restores use revision checks and authenticated writes. A move that would exceed the 64-group depth limit is rejected without changing the vault. Deleting or moving an entry clears stale per-group navigation references. Permanent deletion also clears global references to removed objects.

Older vaults with a flat bin continue to open. Older SQLitePass versions may reject a vault containing bin subgroups. Keep a verified backup before downgrading and restore that backup with the older version. No automatic flattening or downgrade migration is performed.

## Exchange

KDBX 3/4 preserves the bin hierarchy, group metadata and navigation references when creating a new vault. The source group UUIDs remain distinct from SQLitePass internal IDs. When recycling is disabled and the bin contains data, export keeps the bin UUID and disables search and Auto-Type on the exported subtree. Files exported by older versions without a bin UUID cannot be identified safely by name.

KeePass XML 2.x carries the deleted hierarchy and group navigation. Import into an existing vault merges matching paths without replacing existing group navigation. XML is plaintext and must be protected during transfer. XML 1.x does not represent the recycle bin. XML import stages active and recycled content in separate transactions, so a failure in the second transaction can leave the first committed. Review the destination before retrying.

## Verification

`SQLitePass.Tests/RecycleHierarchyTests.cs`, `KdbxImportTests.cs`, `KeePassXmlExportTests.cs` and `AvaloniaVaultTests.cs` cover subtree moves, restoration, revision conflicts, depth limits, search and Auto-Type exclusion, and interchange. The real KeePass verifier accepts `-RequireSystemNavigation` for the synthetic export produced by `SQLitePass.InteropVerifier create-export`. Use Windows PowerShell 5.1 and KeePass 2.61.1 or a compatible installed KeePassLib. The [KeePass help center](https://keepass.info/help/base/) and [database settings](https://keepass.info/help/v2/dbsettings.html) describe the source application’s behavior.
