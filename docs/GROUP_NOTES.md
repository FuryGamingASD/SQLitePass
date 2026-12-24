# Group notes and tags

SQLitePass stores notes on each group, including the root group and recycle bin. WPF and Avalonia expose the field in the group editor. Notes are limited to 1,048,576 UTF-16 code units.

Group payloads are serialized inside the existing authenticated encrypted SQLite storage. The optional JSON property reads as an empty string in older vaults, so this feature does not require a database schema or vault migration. Oversized values are rejected when saving or loading a group.

## Group tags

WPF and Avalonia expose bounded group tags in both the single-group editor and the batch editor. A batch tag change is explicit: unchecked groups or an unchecked Tags property remain unchanged. The Core accepts at most 4,096 UTF-16 code units and rejects control characters before the existing revision-checked atomic save. Tags are stored as delimited text, matching KeePass group tags; the exact tag filter also considers tags inherited from parent groups.

The encrypted Format 2 field is additive and reads as empty for older vaults. KDBX 4.1 and KeePass XML preserve root and active-group tags. KDBX 3.x export fails closed when tags are present, rather than silently discarding them.

## KeePass exchange

- KDBX import into a new vault keeps root notes, active-group notes and the recycle-bin group's notes. Notes on nested groups inside the KeePass recycle bin are reported as unsupported because those groups are not imported.
- KDBX export writes notes for the root, active groups and recycle-bin groups.
- KeePass XML export writes notes for the root and active groups. As with other XML content, these notes are plaintext in the export file.
- KeePass XML import keeps notes on new groups. When a source path matches an existing destination group, the destination group's notes remain unchanged. The source root notes are surfaced in the import review but are not applied to an existing vault's root.

## Search and Auto-Type

Advanced search has a **Direct parent group notes** field. A match is evaluated against the notes of the entry's direct parent group, matching KeePass's documented `//Group[contains(Notes, ...)]/Entry` behavior. Ancestor notes are not inherited for this search. The field is opt-in and is excluded from the default search fields.

Auto-Type supports KeePass's `{GROUP_NOTES}` placeholder. It expands to the notes of the entry's direct parent group. `{GROUP}` and `{GROUP_PATH}` provide the parent group's name and path. Paths use periods between groups and omit the database root when the entry is in a child group. For an entry stored directly in the root group, the root name is used for both placeholders. Entry data and group context are read from the same authenticated SQLite snapshot and held in an Auto-Type execution context that clears its references when disposed. The existing limit of 4,096 UTF-16 code units for expanded Auto-Type text still applies.

See the [advanced search guide](ADVANCED_SEARCH.md), [Auto-Type limits](AUTOTYPE_ASSOCIATIONS.md) and [parity roadmap](audit/KEEPASS_PARITY.md) for remaining group metadata work.

## Verification

The shared and legacy WPF Release builds passed with warnings treated as errors. The test suite passed 458 of 458 tests, and the WPF layout verifier rendered 1,380 cases.
