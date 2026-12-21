# Group notes

SQLitePass stores notes on each group, including the root group and recycle bin. WPF and Avalonia expose the field in the group editor. Notes are limited to 1,048,576 UTF-16 code units.

Group payloads are serialized inside the existing authenticated encrypted SQLite storage. The optional JSON property reads as an empty string in older vaults, so this feature does not require a database schema or vault migration. Oversized values are rejected when saving or loading a group.

## KeePass exchange

- KDBX import into a new vault keeps root notes, active-group notes and the recycle-bin group's notes. Notes on nested groups inside the KeePass recycle bin are reported as unsupported because those groups are not imported.
- KDBX export writes notes for the root, active groups and recycle-bin groups.
- KeePass XML export writes notes for the root and active groups. As with other XML content, these notes are plaintext in the export file.
- KeePass XML import keeps notes on new groups. When a source path matches an existing destination group, the destination group's notes remain unchanged. The source root notes are surfaced in the import review but are not applied to an existing vault's root.

Group notes can be edited and exchanged, but they are not yet included in group-note search or the KeePass `{GROUP_NOTES}` placeholder. See the [parity roadmap](audit/KEEPASS_PARITY.md) for the remaining group metadata work.

## Verification

The shared and legacy WPF Release builds passed with warnings treated as errors. The test suite passed 450 of 450 tests, and the WPF layout verifier rendered 1,380 cases. CI completed and found 110 coverage reports. Coverlet emitted its known Cobertura diagnostic for the U+0001 test value, without affecting the test result.
