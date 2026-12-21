# Group notes

SQLitePass stores notes on each group, including the root group and recycle bin. WPF and Avalonia expose the field in the group editor. Notes are limited to 1,048,576 UTF-16 code units.

Group payloads are serialized inside the existing authenticated encrypted SQLite storage. The optional JSON property reads as an empty string in older vaults, so this feature does not require a database schema or vault migration. Oversized values are rejected when saving or loading a group.

## KeePass exchange

- KDBX import into a new vault keeps root notes, active-group notes and the recycle-bin group's notes. Notes on nested groups inside the KeePass recycle bin are reported as unsupported because those groups are not imported.
- KDBX export writes notes for the root, active groups and recycle-bin groups.
- KeePass XML export writes notes for the root and active groups. As with other XML content, these notes are plaintext in the export file.
- KeePass XML import keeps notes on new groups. When a source path matches an existing destination group, the destination group's notes remain unchanged. The source root notes are surfaced in the import review but are not applied to an existing vault's root.

## Search and Auto-Type

Advanced search has a **Direct parent group notes** field. A match is evaluated against the notes of the entry's direct parent group, matching KeePass's documented `//Group[contains(Notes, ...)]/Entry` behavior. Ancestor notes are not inherited for this search. The field is opt-in and is excluded from the default search fields.

Auto-Type supports KeePass's `{GROUP_NOTES}` placeholder. It expands to the notes of the entry's direct parent group. The entry and group notes are read from the same authenticated SQLite snapshot, then held in an Auto-Type execution context that clears both when disposed. The existing limit of 4,096 UTF-16 code units for expanded Auto-Type text still applies, so longer group notes cannot be typed in one sequence.

See the [advanced search guide](ADVANCED_SEARCH.md), [Auto-Type limits](AUTOTYPE_ASSOCIATIONS.md) and [parity roadmap](audit/KEEPASS_PARITY.md) for remaining group metadata work.

## Verification

The shared and legacy WPF Release builds passed with warnings treated as errors. The test suite passed 454 of 454 tests, and the WPF layout verifier rendered 1,380 cases. CI completed and found 110 coverage reports. Coverlet emitted its known Cobertura diagnostic for the U+0001 test value, without affecting the test result.
