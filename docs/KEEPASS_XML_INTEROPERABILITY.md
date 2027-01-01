# KeePass XML interoperability

Both desktop clients import and export plaintext KeePass XML. The confirmation explains the exposure of credentials. Keep the original file secure and delete temporary plaintext copies when no longer needed.

Direct entry order is imported and exported for KeePass XML 1.x and 2.x. Format 2 stores it as an optional encrypted entry field. Existing vaults without the field remain readable and use authenticated `CreatedAt` and entry ID as a deterministic fallback. No SQLite schema migration is required. The order regression covers both XML versions and persisted Format 2 data.

## XML 1.x

The UTF-8 reader accepts up to 32 MiB, 100,000 entries, 32 XML levels and 1 MiB per mapped field. DTDs and external entities are prohibited. The standard fields, UUID, group path, dates, expiry and standard icon are supported. Unknown elements and attributes are counted for the confirmation without retaining their values. Duplicate or structured standard fields and invalid expiry flags are rejected.

Export includes active entries. Empty groups, group settings, the Recycle Bin and KeePass 2.x-only fields, attachments, tags, Auto-Type and history are omitted. Root entries use General. Dates have second precision. The exporter validates XML characters and replaces the destination atomically using a private temporary file.

## XML 2.x

The bounded reader preserves group paths and empty groups, recycled subgroups and navigation, standard and custom fields, entry colors, icons, timestamps, usage counts, attachments, Auto-Type associations and group rules. Up to 50 history items per entry are imported, subject to the destination retention policy. The 32 MiB input/output cap and existing group, attachment and icon limits apply. DTDs, external entities, invalid references and encrypted inner-stream values are rejected.

Active and recycled data are committed in one authenticated storage transaction. Existing group changes use revision checks. Icon UUID conflicts, cancellation and commit errors roll back the import. Existing group defaults are merged conservatively. Source database metadata, including `MasterKeyChanged`, `MasterKeyChangeRec`, `MasterKeyChangeForce` and `MasterKeyChangeForceOnce`, is reviewed separately and does not overwrite the destination vault. Unsupported properties, attributes and excess history are counted for review. Keep the source for properties that cannot be represented, including disabled quality checks, previous-parent references and CustomData timestamps. The export writes KeePass boolean metadata using `True`/`False` text, including `MasterKeyChangeForceOnce`.

DeletedObjects is written under Root. The previous top-level and Meta locations remain readable. Export uses a private temporary file and atomic replacement. XML remains plaintext and is not a substitute for an encrypted vault backup.

## Verification

Run the standard Debug and Release checks in AGENTS.md. On Windows, run scripts/Verify-KeePassXmlInterop.ps1 with the KeePassExePath argument pointing to KeePass 2.61.1 using Windows PowerShell 5.1. The 29 December 2026 verification passed for both XML 1.x and XML 2.x with KeePass 2.61.1.0.

The script generates synthetic data in a unique temporary directory, imports both formats with KeePass 2.61.1 and reimports the KeePass XML 2.x export in SQLitePass. Tests cover malformed and truncated XML, DTD rejection, transaction rollback, cancellation, icon conflicts, navigation, colors, timestamps and existing destination protection. The independent checked-in KeePass XML fixture also exercises file import.
