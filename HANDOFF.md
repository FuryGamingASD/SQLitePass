# Handoff for SQLitePass KeePass parity work

## Objective & Scope

The continuing objective is to reach functional parity with built-in KeePass 2.x capabilities while retaining SQLitePass's SQLite-native architecture and existing vault compatibility. The authoritative scope and progress are tracked in `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md`.

The latest completed milestone implements KeePass field references in Auto-Type and was merged as PR #82. The overall parity objective remains active. The catalog currently tracks 48 capability units, with 15 complete, 21 partial, 11 missing and one third-party plugin ecosystem item outside scope. Completion means every in-scope built-in capability is implemented or explicitly justified as out of scope, with tests and interoperability evidence appropriate to that capability.

Constraints for future work:

- Preserve existing SQLitePass Format 2 vaults and avoid schema or payload changes unless a compatibility migration is required and tested.
- Retain authenticated storage transactions, expected-revision checks, explicit confirmation before Auto-Type and cleanup of temporary secret-bearing values.
- Keep the documented limits and platform differences visible. Do not claim overall KeePass parity from a single milestone or from UI presence alone.
- Update the README, changelog, relevant feature documentation and both parity audit documents for each user-facing milestone. Run the release gates, open a PR and merge after available checks pass.

## Current Git & Environment State

The repository state was inspected immediately before these two documents were written. At that checkpoint, the worktree was clean on `main`, with no staged or unstaged diff, and the root `AGENTS.md` did not exist. The latest commit was `b7219d3590c0c57c01fa10d71c42bf77b2ee302d`, the squash merge of PR #82. `HANDOFF.md` and `AGENTS.md` are being added together in a documentation-only follow-up PR. The checkpoint hash above anchors the code state described here. The PR's resulting commit can be read from `git log -n 10` after merge.

The preceding ten commits at the time of inspection were:

```text
b7219d3 feat: resolve KeePass Auto-Type field references (#82)
05afc9e feat: add KeePass Auto-Type text transformations (#81)
dcf1373 Expand Auto-Type placeholders in window filters (#80)
8befe20 feat: add KeePass date and time Auto-Type placeholders (#79)
0932cf5 feat: add KeePass URL and UUID Auto-Type placeholders (#78)
7f5ca73 feat: add KeePass group Auto-Type placeholders (#77)
ac6486c feat: search and type group notes (#76)
4b06cc3 feat: add KeePass-compatible group notes (#75)
0b797d2 Merge pull request #74 from FuryGamingASD/codex/database-name
0333e1b Verify named vault in native workspace probe
```

Environment and tools observed locally:

- Windows PowerShell 7.6.9.
- .NET SDK 10.0.404, pinned by `global.json`.
- Local .NET tool `vpk` 1.2.161, pinned by `.config/dotnet-tools.json`.
- GitHub CLI 2.103.2. GitHub authentication was available in the original environment. A new machine must authenticate independently before using `gh` or pushing branches.
- The listed local build, test and UI verification commands require no extra environment variables. CI release-candidate packaging reads the repository variable `UPDATE_SIGNING_PUBLIC_KEY`. `RELEASE_REHEARSAL` is an optional workflow input/environment setting. GitHub Actions also supplies its standard `GITHUB_*` variables. Values are intentionally omitted.

PR #82 is merged into `main` at `b7219d3590c0c57c01fa10d71c42bf77b2ee302d`. Its post-merge Verify run `50841301535` completed successfully. Linux x64, Windows and candidate assembly passed. Release artifact attestation was skipped by the non-release workflow as expected.

## Completed Work & Key Files

- `SQLitePass.Core/Services/AutoTypeService.cs` compiles `{REF:<WantedField>@<SearchIn>:<Text>}` in Auto-Type sequences and window filters. It supports standard wanted fields `T`, `U`, `P`, `A`, `N` and `I`, and search fields `T`, `U`, `P`, `A`, `N`, `I` and `O`. `O` locates entries through custom-field names or values but cannot return a custom field. Nested placeholder compilation, cycle tracking and a 12-level recursion limit are included.
- `SQLitePass.Core/Services/AutoTypeReferenceException.cs` distinguishes malformed, unresolved and cyclic user-authored references from storage-integrity failures. This matters because `SqliteStorageProvider.ReadAsync` marks the vault read-only for integrity exceptions.
- `SQLitePass.Core/Services/AutoTypeReferenceTarget.cs` owns a temporary referenced entry and group context. It also contains `AutoTypeExecutionPlan`, which clears the confirmed entry and compiled steps when disposed.
- `SQLitePass.Core/Database/VaultBrowsing.cs` adds `AutoTypeReferenceLookup.Resolve`, used by `FindAutoTypeCandidatesCoreAsync` and `LoadAutoTypeExecutionPlanAsync`. Search resolution, selected entry and sequence preparation use the authenticated SQLite read transaction. Cached lookup keys use an ephemeral HMAC, while cached targets retain only entry IDs.
- `SQLitePass.Core/Database/SqliteStorageProvider.cs` adds an opt-in `stableOrder` argument to `EnumerateEntries`. Only REF lookup requests stable `ORDER BY rowid`, leaving other entry scans unchanged.
- `SQLitePass.Core/Models/EntrySerialization.cs` adds the `AutoTypeReferenceOptions` projection, excluding attachments and history from REF lookups.
- `SQLitePass.Desktop/VaultWindow.AutoType.cs` loads and executes the disposable plan. `SQLitePass.Desktop/EntryEditor.axaml.cs` and `SQLitePass.UI/Dialogs/EntryEditDialog.State.cs` handle REF validation errors in the entry editors.
- `SQLitePass.Tests/AutoTypeTests.cs` covers cross-entry references, UUID formatting, custom-field `O` search, nested transformation use, syntax validation and cycles. `SQLitePass.Tests/AutoTypeAssociationStorageTests.cs` covers storage integration, one-snapshot plan preparation and the invariant that invalid references do not make a vault read-only.
- `docs/AUTOTYPE_ASSOCIATIONS.md`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md` document the feature, limits and SQLite ordering approximation. `scripts/Verify-ReleaseArtifacts.ps1` expects 467 tests.

PR #82 is [feat: resolve KeePass Auto-Type field references](https://github.com/FuryGamingASD/SQLitePass/pull/82). The branch head before squash was `1db992f9262b0ed2ec5bf77e73e938ea1375cf6a`.

## Architectural Decisions & Trade-offs

- A field reference lookup is performed within the same authenticated SQLite read transaction as candidate matching or execution-plan preparation. This prevents a target entry from changing between lookup and preparation and avoids a second storage snapshot.
- REF search uses the KeePass simple-search semantics supported by `EntrySearchMatcher`, including case-insensitive substring terms, quoted phrases and exclusions. Group `EnableSearching` is not applied to reference lookup, matching KeePass's reference search behavior.
- KeePass uses the first match. SQLitePass orders only REF lookup scans by `rowid` to make its first match stable. This is an explicit SQLite-specific approximation. KeePass traverses its in-memory group tree, so duplicate-match selection can differ.
- `O` searches custom-field names and values, including protected values, but is rejected as a wanted field. Returned fields are standard entry fields.
- Malformed, cyclic and unresolved references abort compilation before input is sent. Silently typing the literal reference could produce unsafe credentials. The UI catches these errors as user configuration failures.
- REF-specific input errors derive from `ArgumentException` so they do not trip the storage integrity handler. Integrity failures encountered while decrypting or reading entries still propagate through the normal integrity path.
- A first draft placed `ORDER BY rowid` in every `EnumerateEntries` query. That was narrowed before merge to the opt-in `stableOrder` argument so ordinary search and entry enumeration retain their prior ordering behavior.
- No SQLite schema or payload migration was needed. REF targets are loaded through projections that omit attachments and history, and temporary entries, HMAC key material and execution steps are cleared on disposal.

## Verification & Test Results

The following exact local commands passed on the merged code:

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/ui-autotype-field-references-final
git diff --check
```

Results were zero build warnings and errors, 467 tests passed, and 1,380 in-memory WPF layout cases rendered without showing windows or sending desktop input. `git diff --check` passed.

The post-merge Verify workflow is [run 50841301535](https://github.com/FuryGamingASD/SQLitePass/actions/runs/50841301535) and completed successfully. The PR workflow also passed Linux x64, Windows, Analyze C#, Semgrep OSS and Semgrep SAST. Attestation jobs were skipped because the change was not a release workflow. The previous PR #80 Linux check had an apt repository 403 on its first attempt and passed on retry. Its successful main-branch Verify run is `50827428225`.

There are no currently failing tests or checks. The superseded PR #82 CI run was cancelled after the branch received a scope-limiting ordering refinement. The final head was rechecked with full local Release builds, the complete test suite and new CI runs before merge.

## Known Issues, Risks & Open Questions

- Overall KeePass parity is incomplete. Auto-Type still lacks two-channel data-transfer obfuscation and some KeePass placeholders. The audit also lists browser integration, the OTP clock-drift warning, multiple open vaults, conflict-aware SQLite synchronization, additional KDBX coverage and remaining import/export formats.
- SQLite `rowid` order approximates KeePass's first-match behavior but does not reproduce its group-tree traversal order. Add a KeePass-generated duplicate-match fixture or an interoperability probe before claiming exact ordering parity.
- REF behavior has unit and storage integration tests, but this milestone did not verify an Auto-Type `{REF:...}` sequence against a live KeePass installation or fixture. Compare unresolved/cyclic reference behavior with KeePass 2.x before broadening the compatibility claim.
- A malformed or unresolved REF in a candidate's window filter aborts global candidate search with an Auto-Type error instead of silently turning into a non-match. This is documented behavior and prevents unsafe typing, but it may merit a UX-specific error presentation.
- References are limited to entries in the current vault. There is no cross-vault reference mechanism.
- The documentation-only handoff and conventions change should be merged before switching machines so both files are present on `main`.

## Immediate Next Steps (Ordered)

1. Start with `SQLitePass.Core/Services/AutoTypeService.cs`. Design and test an explicit execution-plan representation for KeePass Auto-Type data-transfer obfuscation, using the existing `AutoTypeStep` and `IAutoTypeInput.Prepare` contract. First confirm KeePass's exact two-channel ordering semantics from the official documentation/source. Keep the un-obfuscated path byte-for-byte behaviorally compatible.
2. Add focused Core tests in `SQLitePass.Tests/AutoTypeTests.cs` for ordering, delays, OTP-generated text and cleanup across both channels. Then adapt `SQLitePass.Core/Services/WindowsAutoTypeInput.cs` and `SQLitePass.Desktop/Services/X11AutoTypeInput.cs` to the verified plan without introducing clipboard exposure or weakening target-window checks.
3. Check KDBX import/export handling of `DataTransferObfuscation` in `SQLitePass.Core/Services/KdbxImportService.cs` and `SQLitePass.Core/Services/KdbxExportService.cs`. Add round-trip or explicit unsupported-data reporting as appropriate.
4. Update the Auto-Type guide, README, changelog, parity catalog, parity roadmap and `ExpectedTests` in `scripts/Verify-ReleaseArtifacts.ps1` when the test count changes.
5. Run both Release solution builds, the full test suite, the UI layout verifier and `git diff --check`. Open a `codex/` feature branch PR, wait for Windows/Linux and analysis checks, merge only when green, then verify the post-merge `main` workflow.
6. After the obfuscation milestone, re-audit the catalog and prioritize the remaining built-in KeePass gaps. Keep the overall parity goal active until each in-scope capability has evidence.
