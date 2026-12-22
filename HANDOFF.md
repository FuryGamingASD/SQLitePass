# SQLitePass — handoff for a fresh Codex session

## Objective & Scope

Continue toward full built-in KeePass 2.x parity using `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md` as the scope and evidence ledger. Done means each in-scope capability has behavioral, security and relevant interoperability evidence or a justified exclusion. Preserve existing Format 2 vaults. SQLite remains native storage, with KDBX/XML at interchange boundaries. The user requested a pause after the current intervention. Resume only when asked.

For user-visible milestones update README, changelog, the feature guide and both audits. Update the release test count when it changes. Run Release gates, open a draft PR, wait for required checks, mark ready and squash-merge into main. Keep generated artifacts out of commits.

## Current Git & Environment State

At inspection `main` and `origin/main` were clean at `10f500f9b7d95f5da3c8a1f70eda24838ed655fb` after merging PR #100. Both staged and unstaged diffs were empty. This document is prepared on `codex/handoff-url-schemes`; its only intended change is the handoff itself. Check `git status`, `git diff`, `git diff --cached` and `git log -n 10` on the next machine.

Recent commits at inspection

```text
10f500f feat: add global URL scheme overrides (#100)
11b47d0 docs: refresh handoff after URL reference support (#99)
ae19103 feat: resolve URL references in authenticated vault context (#98)
15ea5ef feat: add KeePass-style entry URL overrides (#97)
1e927a4 fix: preserve inherited Auto-Type syntax on export (#96)
f0c2cd6 docs: refresh handoff after Auto-Type Enter alias (#95)
c21de1f feat: support KeePass Auto-Type Enter alias (#94)
5aaa0d4 feat: support KeePass Auto-Type modifiers (#93)
c865686 docs: refresh handoff after Auto-Type delay (#92)
e51b878 feat: add KeePass Auto-Type default delay (#91)
```

Windows host used .NET SDK 10.0.404 pinned in `global.json`, PowerShell 7.6.9, Git 2.56.0.windows.3 and GitHub CLI 2.103.2. The local `vpk` tool is pinned in `.config/dotnet-tools.json`. Local builds and tests require no environment variables. CI and optional probes use names including `GITHUB_ACTIONS`, `GITHUB_EVENT_NAME`, `GITHUB_REF`, `GITHUB_SHA`, `GITHUB_OUTPUT`, `GITHUB_REPOSITORY`, `GITHUB_STEP_SUMMARY`, `RUNNER_ENVIRONMENT`, `PACKAGE_IDENTITY`, `UPDATE_SIGNING_PUBLIC_KEY`, `RELEASE_REHEARSAL`, `DISPLAY`, `DBUS_SESSION_BUS_ADDRESS`, `XDG_CURRENT_DESKTOP`, `XDG_SESSION_ID`, `APPIMAGE`, `SQLITEPASS_VERIFY_WAYLAND_CLIPBOARD`, `SQLITEPASS_VERIFY_WINDOWS_CLIPBOARD_HISTORY`, `SQLITEPASS_VERIFY_XWAYLAND_DESKTOP` and `SQLITEPASS_TRAY_PROBE_WATCHER`. Values are omitted.

## Completed Work & Key Files

- PR #100 added `SQLitePass.Core/Services/UrlSchemeOverrides.cs` to parse bounded, case-insensitive local scheme rules, including disabled rules. `EntryUrlService.cs` expands `{BASE}` components and gives entry overrides precedence. `SQLitePass.Core/Database/VaultBrowsing.cs` resolves references and group context in the authenticated snapshot.
- `AppSettingsManager.cs` and `AppSettingsStore.cs` persist rules. `SQLitePass.Desktop/SettingsWindow.axaml` and its code-behind, `SQLitePass.UI/Dialogs/SettingsDialog.xaml` and its code-behind provide validation and editing. Both desktop launch paths pass the settings and confirm the HTTP/HTTPS destination.
- `SQLitePass.Tests/EntryUrlServiceTests.cs`, `KdbxExportTests.cs` and `AvaloniaSettingsTests.cs` cover parsing, precedence, authenticated resolution, rejection and settings validation. `SQLitePass.UI.Verification/Program.cs` checks the WPF settings control.
- PRs #97–#98 added encrypted per-entry URL overrides, KDBX/XML interchange, group context and field references. PR #96 preserves inherited Auto-Type syntax on export. Documentation is in `docs/ENTRY_URL_OVERRIDES.md`, `docs/GROUP_AUTOTYPE_DEFAULTS.md`, README, changelog and both audits. `scripts/Verify-ReleaseArtifacts.ps1` expects 492 tests.

## Architectural Decisions & Trade-offs

- Global rules are local settings and are unencrypted. Never put credentials in rules. Use entry placeholders for sensitive values. Entry overrides take precedence. Existing vaults require no migration.
- Only absolute HTTP/HTTPS destinations without embedded credentials are opened. Overrides require confirmation. Commands and browser executable placeholders remain unsupported. Avoid shell execution of arbitrary strings. Any future support needs explicit consent and safe argument handling.
- URL expansion reuses the bounded placeholder compiler. Keep reference resolution inside authenticated reads, clear temporary secrets, and treat invalid templates as input errors so a vault does not become read-only. Storage integrity failures retain their existing handling.
- Global rules are validated on save and on use. A prior settings validation placement error was corrected before the final test run.

## Verification & Test Results

The following commands passed for PR #100

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/url-scheme-overrides-20261222-run1
git diff --check
```

Both builds had zero warnings and errors, 492/492 tests passed, and the UI verifier rendered 1,380 in-memory cases. A targeted URL/settings run passed 6/6. Windows, Linux x64, shared Avalonia assembly, CodeQL analysis and Semgrep checks passed before merge. Release attestation was skipped on non-release runs. No current failing test or stack trace remains. The line-ending warning for AGENTS.md is benign.

## Known Issues, Risks & Open Questions

- Full parity remains incomplete. The catalog records 15 complete, 23 partial, 9 missing and one excluded item. Consult the current ledger before changing counts.
- URL command execution and browser executable placeholders remain open. Local settings are plaintext and expanded URLs may be retained by receiving applications.
- Remaining Auto-Type commands include `{VKEY ...}`, `{APPACTIVATE ...}` and `{BEEP ...}`. Native Wayland and additional desktop coverage remain open.
- Other gaps include synchronization, multiple vaults, browser integration, printing, drag-and-drop, additional import formats, triggers and automation APIs. Review the catalog for exact scope and exclusions.

## Immediate Next Steps (Ordered)

1. Start in `SQLitePass.Core/Services/AutoTypeService.cs`. Inspect the compiler and execution interfaces for `{VKEY ...}` against the KeePass Auto-Type documentation. Select the next bounded capability and add failing tests for accepted syntax and invalid input.
2. Implement the selected capability without changing legacy literal behavior. Add platform-specific execution only where supported, clear temporary buffers, and preserve the vault integrity error boundary.
3. Test relevant KDBX/XML inheritance and round trips if syntax behavior changes. Update the feature guide, README, changelog, both audits and expected test count as needed.
4. Run both Release builds, full tests, UI verification with a unique output directory and `git diff --check`. Open a draft PR, wait for checks, squash-merge and refresh this handoff.

## Session update — 22 December 2026

### Completed in this session

- Cloned `FuryGamingASD/SQLitePass` at `main` commit `3ee1abc` and created branch `codex/autotype-clearfield`.
- Implemented KeePass `{CLEARFIELD}` in `SQLitePass.Core/Services/AutoTypeService.cs`. The bounded command reuses the existing input path as Ctrl+A followed by Backspace, keeps focus/process checks and does not change the SQLite schema or legacy literal behavior. External modifier combinations and malformed forms are rejected as input validation.
- Added execution and validation coverage in `SQLitePass.Tests/AutoTypeTests.cs`.
- Updated `docs/AUTOTYPE_ASSOCIATIONS.md`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md` and `scripts/Verify-ReleaseArtifacts.ps1` (expected suite count 494).

### Verification

The checkout had no NuGet sources configured, so the first locked restore failed with `NU1100`. No dependencies or lockfiles were changed; restore succeeded by explicitly passing `--source https://api.nuget.org/v3/index.json` for both solutions.

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~AutoTypeTests --verbosity minimal
# 49/49 passed
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 494/494 passed
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/clearfield-20261222-run1
# passed
git diff --check
# passed
```

Generated verification output remains under ignored `artifacts/`; no generated artifacts are part of the source diff. The working tree has the eight intended modified files and no unrelated changes.

### Next steps

1. Review and merge this branch through the repository’s normal draft-PR/checks/squash workflow.
2. Continue the next bounded Auto-Type capability, `{VKEY ...}`, only after checking its KeePass parameter semantics and platform input contract. Keep `{APPACTIVATE ...}` and `{BEEP ...}` open until their safety and platform behavior are defined.
