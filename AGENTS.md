# Repository guidance

## Architecture and compatibility
- Derive recycled status from authenticated group ancestry. Preserve deleted subtrees and exclude every descendant from normal search, Auto-Type, reference lookup and OTP. Check depth before moving a tree, and clear stale navigation references on deletion or entry moves. Older clients may reject nested recycle bins, so document backup-based downgrade recovery.
- Keep `SQLitePass.Core` as the domain and storage core, SQLite as the native vault format, and KDBX/XML handling at import/export boundaries.
- Preserve existing Format 2 vaults. Prefer additive, backward-compatible payload changes. If a format or schema change is necessary, include a tested migration and rollback strategy.
- Apply vault username and local automatic generator defaults only to new standard entries. Template drafts preserve template values, including blanks. New identities must clear the source KeePass UUID.
- Keep authenticated reads and writes inside the storage transaction APIs. Use revision checks for edits and batch operations.
- Preserve legacy Auto-Type literal behavior with additive, default-false per-entry KeePass syntax options. Enable the options on KeePass import and escape legacy literals on export. Test inherited group sequences when changing interchange behavior.
- Resolve URL override references and group context in the same authenticated read transaction as the entry. Treat invalid template expansion as input validation and preserve the integrity-failure path for storage reads. Confirm the destination before opening an override.
- Keep global URL scheme rules in local settings, with entry overrides taking precedence. Never store credentials in rules. Reject non-HTTP/HTTPS destinations and require confirmation for overrides.
- Treat user-entered Auto-Type/search syntax errors as input validation failures. Do not let them enter the `InvalidDataException` path in `SqliteStorageProvider.ReadAsync`, which intentionally marks a vault read-only after integrity failures.
- Project only the fields needed for searches and Auto-Type. Clear temporary entries, compiled steps and secret buffers in `finally`/`Dispose` paths. Never place real credentials in tests, fixtures, logs or documentation.
- Windows two-channel Auto-Type uses a temporary clipboard lease tied to the application window handle. Pass that owner handle from each desktop UI to `WindowsAutoTypeInput`. Preserve and restore supported plain-text clipboard formats, refuse unsupported formats, and retain the standard keyboard fallback when the lease cannot be used.
- Linux X11 two-channel Auto-Type may start only when the `CLIPBOARD` selection is empty and no clipboard manager is detected. The isolated synthetic verification may use the existing `SQLitePass.AllowLinuxClipboardManagerProbe` override. Keep the KDE sensitive-data hint, verify both X11 selection ownership and the in-process transfer identity, and clear the temporary selection only while both still match. X11 cannot atomically compare-and-set selection ownership, so document the narrow race between the initial empty check and assigning the selection. The session interface is synchronous, so do not block Avalonia's UI dispatcher on the asynchronous D-Bus manager probe. Retain the standard keyboard fallback when the clipboard session cannot be used. Native XWayland verification must confirm that a session was acquired, the target text arrived and the final selection is empty.

## Parity Completion & Batching Strategy
- **Complete all agreed catalog and parity items:** Work systematically through all remaining open items explicitly listed in `docs/audit/KEEPASS_FEATURE_CATALOG.md` and `docs/audit/KEEPASS_PARITY.md` until every implementable requirement is completed and verified.
- **Keep the phase order and handoff ledger:** Finish Phase 1, then Phase 2, then Phase 3. Keep `HANDOFF.md`'s `PRIORITÀ E STATO DEL PIANO KEEPass` section permanently and preserve all eleven original rows. After each batch, update each affected row with exact remaining requirements, evidence, associated PRs, external checks and the next mandatory row. Do not replace the table with only the latest PR summary.
- **Keep browser scopes separate:** PR #254 is the non-secret Core authorization contract. Direct browser credential filling is a separate catalog feature and must not be reported complete as part of #254.
- **Suspend Phase 4:** Do not start simultaneous multi-vault sessions, synchronization, plugins, triggers or CLI work until the implementable requirements of Phases 1–3 are complete or only documented external manual checks remain.
- **Group changes into cohesive feature batches:** Do not open a PR for single micro-fixes or isolated catalog entries. Group an entire logical subsystem or related set of items from `docs/audit/KEEPASS_FEATURE_CATALOG.md` (typically 5–15 related items) into a single branch and PR.
- **Update documentation once per batch:** For each completed batch, update `README.md`, `CHANGELOG.md`, the relevant feature guide, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests`), and milestone reports in a single final commit before marking the PR ready.
- Mark a catalog item complete only after its behavior, security properties, and relevant interoperability checks have automated evidence.

## Verification Strategy

- Serialize Avalonia headless sessions using the "Avalonia headless" xUnit collection. UI tests must wait for the current page and selection after authenticated refreshes.
- On Windows, dispose each Avalonia `HeadlessUnitTestSession` before removing its synthetic vault directory. Where SQLite native handles release asynchronously at shutdown, probe exclusive file access with a bounded wait and fail if the vault remains open after the timeout.
The repository pins `.NET SDK 10.0.404` in `global.json`.

- **During Development & Feature PRs (Fast Feedback):**
  Run targeted unit/integration tests and standard build checks (`dotnet test SQLitePass.slnx --no-restore --verbosity minimal` and `git diff --check`). Run full `Release` multi-solution builds and `SQLitePass.UI.Verification` only when closing a major batch that modifies desktop UI layouts, Avalonia/WPF rendering, or platform clipboard/Auto-Type hooks.
- **Final Release Gate (Mandatory before declaring parity complete):**
  Run the full Release verification suite when completing the final catalog batch:
  - `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror`
  - `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror`
  - `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal`
  - `dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/<unique-run-name>`
  - `git diff --check`
- Windows-assisted import changes also require `dotnet run --project SQLitePass.WindowsImport.Verification -c Release --no-build --no-restore` in an interactive Windows session. Record real PassKeeper and Steganos checks separately.
- Use a unique output directory under `artifacts/verification` for each UI verifier run. Generated verification artifacts are not source files.

## Pull Requests & Exit Condition
- Use a `codex/` prefix for feature branches unless the task specifies another convention.
- Open a draft PR only once a feature batch is complete, wait for required CI and analysis checks, then mark it ready and squash merge after checks pass.
- Keep generated release artifacts out of feature commits.
- **Exit Condition (When to Stop):** Once every implementable item in `docs/audit/KEEPASS_FEATURE_CATALOG.md` and `docs/audit/KEEPASS_PARITY.md` is marked complete and verified by automated tests (excluding only physical/external manual audits like live screen-reader hardware tests that cannot run in CI), run the Final Release Gate, update `CHANGELOG.md` and `docs/audit/KEEPASS_PARITY.md` with the final completion summary, and **stop opening new PRs**.

