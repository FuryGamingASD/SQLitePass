# Repository guidance

## Architecture and compatibility

- Keep `SQLitePass.Core` as the domain and storage core, SQLite as the native vault format, and KDBX/XML handling at import/export boundaries.
- Preserve existing Format 2 vaults. Prefer additive, backward-compatible payload changes. If a format or schema change is necessary, include a tested migration and rollback strategy.
- Keep authenticated reads and writes inside the storage transaction APIs. Use revision checks for edits and batch operations.
- Preserve legacy Auto-Type literal behavior with additive, default-false per-entry KeePass syntax options. Enable the options on KeePass import and escape legacy literals on export. Test inherited group sequences when changing interchange behavior.
- Resolve URL override references and group context in the same authenticated read transaction as the entry. Treat invalid template expansion as input validation and preserve the integrity-failure path for storage reads. Confirm the destination before opening an override.
- Keep global URL scheme rules in local settings, with entry overrides taking precedence. Never store credentials in rules. Reject non-HTTP/HTTPS destinations and require confirmation for overrides.
- Treat user-entered Auto-Type/search syntax errors as input validation failures. Do not let them enter the `InvalidDataException` path in `SqliteStorageProvider.ReadAsync`, which intentionally marks a vault read-only after integrity failures.
- Project only the fields needed for searches and Auto-Type. Clear temporary entries, compiled steps and secret buffers in `finally`/`Dispose` paths. Never place real credentials in tests, fixtures, logs or documentation.
- Windows two-channel Auto-Type uses a temporary clipboard lease tied to the application window handle. Pass that owner handle from each desktop UI to `WindowsAutoTypeInput`. Preserve and restore supported plain-text clipboard formats, refuse unsupported formats, and retain the standard keyboard fallback when the lease cannot be used.
- Linux X11 two-channel Auto-Type may start only when the `CLIPBOARD` selection is empty and no clipboard manager is detected. The isolated synthetic verification may use the existing `SQLitePass.AllowLinuxClipboardManagerProbe` override. Keep the KDE sensitive-data hint, verify both X11 selection ownership and the in-process transfer identity, and clear the temporary selection only while both still match. X11 cannot atomically compare-and-set selection ownership, so document the narrow race between the initial empty check and assigning the selection. The session interface is synchronous, so do not block Avalonia's UI dispatcher on the asynchronous D-Bus manager probe. Retain the standard keyboard fallback when the clipboard session cannot be used. Native XWayland verification must confirm that a session was acquired, the target text arrived and the final selection is empty.

## Documentation and parity tracking

- For a user-visible capability, update `README.md`, `CHANGELOG.md`, the relevant feature guide, and both `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md`.
- Preserve the full KeePass parity scope. Mark an item complete only after its behavior, security properties and relevant interoperability checks have evidence.
- When the test suite count changes, update `scripts/Verify-ReleaseArtifacts.ps1` `ExpectedTests` and the current milestone reports.

## Verification

The repository pins .NET SDK 10.0.404 in `global.json`. Run relevant project tests during development, then use these Release gates for a complete desktop change.

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/<unique-run-name>
git diff --check
```

Use a unique output directory under `artifacts/verification` for each UI verifier run. Generated verification artifacts are not source files.

## Pull requests

- Use a `codex/` prefix for feature branches unless the task specifies another convention.
- Open a draft PR by default, wait for required CI and analysis checks, then mark it ready and merge after checks pass.
- Prefer a squash merge for incremental parity milestones and keep generated release artifacts out of feature commits.
