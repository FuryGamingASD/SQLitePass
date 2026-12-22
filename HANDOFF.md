# SQLitePass — handoff for a fresh Codex session

## 1. Objective & Scope

Continue implementing built-in KeePass 2.x capabilities. The authoritative scope and evidence ledger are `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md`. Done means every in-scope capability has evidence or a justified exclusion. Preserve existing Format 2 vaults, with SQLite as native storage and KDBX/XML at interchange boundaries. The overall goal remains active.

For each user-visible milestone update README, changelog, the feature guide and both audit documents. Run Release gates, open a draft PR, wait for required checks, fix failures and squash-merge into main.

## 2. Current Git & Environment State

Before this handoff edit, `main` was clean and synchronized with `origin/main` at `ae1910375408ed0837a9fde289985a8d82ee3da5`. Both staged and unstaged diffs were empty. This handoff is being prepared on `codex/handoff-url-context`.

Recent commits at inspection:

```text
ae19103 feat: resolve URL references in authenticated vault context (#98)
15ea5ef feat: add KeePass-style entry URL overrides (#97)
1e927a4 fix: preserve inherited Auto-Type syntax on export (#96)
f0c2cd6 docs: refresh handoff after Auto-Type Enter alias (#95)
c21de1f feat: support KeePass Auto-Type Enter alias (#94)
5aaa0d4 feat: support KeePass Auto-Type modifiers (#93)
c865686 docs: refresh handoff after Auto-Type delay (#92)
e51b878 feat: add KeePass Auto-Type default delay (#91)
0c3e34c docs: align handoff with merged checkpoint (#90)
5177427 docs: refresh Auto-Type special keys handoff (#89)
```

The development host used Windows, PowerShell 7.6.9, Git 2.56.0.windows.3, GitHub CLI 2.103.2 and .NET SDK 10.0.404 pinned by `global.json`. The local `vpk` tool is pinned in `.config/dotnet-tools.json`. Local build and test commands require no environment variables. CI and optional probes use names including `GITHUB_ACTIONS`, `GITHUB_EVENT_NAME`, `GITHUB_REF`, `GITHUB_SHA`, `GITHUB_OUTPUT`, `GITHUB_REPOSITORY`, `GITHUB_STEP_SUMMARY`, `RUNNER_ENVIRONMENT`, `PACKAGE_IDENTITY`, `UPDATE_SIGNING_PUBLIC_KEY`, `RELEASE_REHEARSAL`, `DISPLAY`, `DBUS_SESSION_BUS_ADDRESS`, `XDG_CURRENT_DESKTOP`, `XDG_SESSION_ID`, `APPIMAGE`, `SQLITEPASS_VERIFY_WAYLAND_CLIPBOARD`, `SQLITEPASS_VERIFY_WINDOWS_CLIPBOARD_HISTORY`, `SQLITEPASS_VERIFY_XWAYLAND_DESKTOP` and `SQLITEPASS_TRAY_PROBE_WATCHER`. No values or credentials are recorded.

## 3. Completed Work & Key Files

- PR #96 updated `SQLitePass.Core/Services/AutoTypeService.cs`, `KdbxExportService.cs` and `KeePassXmlExportService.cs` to materialize inherited entry sequences when legacy literal keys need escaping. Nested groups and history are covered by `SQLitePass.Tests/KdbxExportTests.cs`.
- PR #97 added `PwEntry.OverrideUrl`, editor controls in `SQLitePass.Desktop/EntryEditor.*` and `SQLitePass.UI/Dialogs/EntryEditDialog.*`, and KDBX/XML import/export. `EntryUrlService` resolves HTTP/HTTPS destinations and the UIs confirm the destination before opening.
- PR #98 added `SqliteStorageProvider.ResolveEntryUrlAsync` in `SQLitePass.Core/Database/VaultBrowsing.cs`. Group context and field references resolve in one authenticated snapshot with revision checks. Temporary entries and group notes are cleared. Invalid template expansion leaves the vault writable.
- `SQLitePass.Tests/EntryUrlServiceTests.cs` and `KdbxExportTests.cs` cover URL validation, interchange, references, stale revisions and integrity-state preservation. `SQLitePass.UI.Verification/Program.cs` checks the WPF override field.
- README, changelog, `docs/ENTRY_URL_OVERRIDES.md`, `docs/GROUP_AUTOTYPE_DEFAULTS.md` and both audit documents describe the changes. `scripts/Verify-ReleaseArtifacts.ps1` expects 489 tests.

## 4. Architectural Decisions & Trade-offs

- Existing entry Auto-Type syntax options default to false. Export escapes legacy literals and adds entry overrides only where group inheritance would change behavior.
- URL overrides preserve the original URL and are encrypted in the existing entry payload. No schema migration was needed. Unsupported schemes and commands are preserved during interchange and rejected on launch.
- URL resolution reuses the bounded Auto-Type placeholder compiler and authenticated reference lookup. Reference read failures retain the storage integrity path. Invalid template expansion is surfaced as an input error.
- The HTTP/HTTPS destination is shown for confirmation before an override is opened. Do not execute arbitrary command strings through a shell. Future command support needs explicit consent and argument handling.
- The first full run for #97 detected an Avalonia editor layout regression. Increasing its initial height to 640 restored the layout test. The complete gates passed afterward.

## 5. Verification & Test Results

The following Release gates passed on the final source for #98:

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/url-reference-context-20261222-run1
git diff --check
```

Both builds had zero warnings and errors. The suite passed 489/489 and the UI verifier rendered 1,380 in-memory cases. PRs #96, #97 and #98 passed Windows, Linux x64, shared Avalonia assembly, CodeQL analysis and Semgrep checks before merge. Release attestation was skipped for non-release runs. No failing local command or outstanding stack trace remains.

## 6. Known Issues, Risks & Open Questions

- Overall parity remains incomplete. The catalog records 15 complete, 23 partial, 9 missing and one excluded item. Check the current ledger before changing counts.
- URL overrides still lack global scheme configuration, browser executable placeholders and command execution. URL references and group context are now supported within the documented bounds.
- Remaining Auto-Type commands include `{CLEARFIELD}`, `{VKEY ...}`, `{APPACTIVATE ...}` and `{BEEP ...}`. Native Wayland and additional desktop coverage remain open.
- Other gaps include synchronization, multiple vaults, browser integration, printing, drag-and-drop, additional import formats, triggers and automation APIs. Review the catalog for exact scope and exclusions.
- HTTP/HTTPS override URLs can contain sensitive data. Receiving applications may retain them. The confirmation shows the destination authority, and embedded credentials are rejected.

## 7. Immediate Next Steps (Ordered)

1. Start with `SQLitePass.Core/Services/EntryUrlService.cs` and design global URL scheme overrides following the [KeePass URL field guide](https://keepass.info/help/base/autourl.html). Define precedence between entry and scheme overrides and test it before changing launch behavior.
2. Inspect `SQLitePass.Core/Services/AppSettingsManager.cs`, `AppSettingsStore.cs`, and both settings dialogs. Decide how to persist and validate per-scheme templates without storing credentials in plaintext.
3. Add UI and tests for safe scheme matching, placeholder expansion, disabled overrides, unsupported commands and explicit destination confirmation. Preserve the existing authenticated snapshot boundary.
4. Update docs and the test count when applicable. Run the Release gates with a unique verifier directory, open a draft PR, wait for checks and squash-merge.
5. Continue the full parity objective from the catalog. Review the remaining gaps after each milestone.
