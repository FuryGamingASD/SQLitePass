# SQLitePass — handoff for a fresh Codex session

## 1. Objective & Scope

Implement built-in KeePass 2.x functionality incrementally while preserving existing SQLitePass Format 2 vaults. SQLite is the native storage format and KDBX/XML are interchange boundaries. The scope and evidence ledger are in `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md`.

Done means every in-scope capability has implementation and evidence or an explicit, justified exclusion. Overall parity remains open. For each user-visible milestone update README, changelog, the feature guide and both audit documents, run Release gates, open a draft PR, resolve checks and squash-merge into main.

The last completed intervention was PR #94, adding opt-in KeePass Auto-Type Enter alias support. The user requested a pause after this intervention and this handoff. Resume feature development only when requested.

## 2. Current Git & Environment State

At handoff inspection, `main` tracked `origin/main` at `c21de1f381927b4d835dbbb8cbee09fd1669b08b` after merging PR #94. The working tree and index were clean and both diffs were empty before this handoff edit. This document and the repository guidance update are the only intended subsequent changes.

Recent log at inspection:

```text
c21de1f feat: support KeePass Auto-Type Enter alias (#94)
5aaa0d4 feat: support KeePass Auto-Type modifiers (#93)
c865686 docs: refresh handoff after Auto-Type delay (#92)
e51b878 feat: add KeePass Auto-Type default delay (#91)
0c3e34c docs: align handoff with merged checkpoint (#90)
5177427 docs: refresh Auto-Type special keys handoff (#89)
74ed0f2 feat: add KeePass Auto-Type special keys (#88)
5c8efb9 Add Linux X11 two-channel Auto-Type (#87)
6b5225c docs: record final handoff checkpoint (#86)
e4b1fad docs: refresh KeePass parity handoff (#85)
```

Windows, PowerShell 7.6.9, Git 2.56.0.windows.3 and GitHub CLI 2.103.2 were used. `global.json` pins .NET SDK 10.0.404. The local .NET tool `vpk` is pinned in `.config/dotnet-tools.json`. Build and test commands need no environment variables. CI and optional probes use names including `GITHUB_ACTIONS`, `GITHUB_EVENT_NAME`, `GITHUB_REF`, `GITHUB_SHA`, `GITHUB_OUTPUT`, `GITHUB_REPOSITORY`, `GITHUB_STEP_SUMMARY`, `RUNNER_ENVIRONMENT`, `PACKAGE_IDENTITY`, `UPDATE_SIGNING_PUBLIC_KEY`, `RELEASE_REHEARSAL`, `DISPLAY`, `DBUS_SESSION_BUS_ADDRESS`, `XDG_CURRENT_DESKTOP`, `XDG_SESSION_ID`, `APPIMAGE`, `SQLITEPASS_VERIFY_WAYLAND_CLIPBOARD`, `SQLITEPASS_VERIFY_WINDOWS_CLIPBOARD_HISTORY`, `SQLITEPASS_VERIFY_XWAYLAND_DESKTOP`, and `SQLITEPASS_TRAY_PROBE_WATCHER`. No values or credentials are recorded here.

## 3. Completed Work & Key Files

- `SQLitePass.Core/Models/PwEntry.cs` and `EntrySerialization.cs` persist the additive `AutoTypeUseKeePassEnterAlias` option. Existing entries default to false.
- `SQLitePass.Core/Services/AutoTypeService.cs` interprets unbraced `~` as Enter when enabled, supports literal `{~}`, and provides `EscapeLegacyKeysForKeePass` for interchange.
- `SQLitePass.Core/Services/KdbxImportService.cs` and `KeePassXmlImport.cs` enable KeePass syntax on imported entries. `KdbxExportService.cs` and `KeePassXmlExportService.cs` escape legacy literal keys on export.
- `SQLitePass.Desktop/EntryEditor.axaml`, `EntryEditor.axaml.cs`, `EntryEditor.History.cs` and `SQLitePass.UI/Dialogs/EntryEditDialog.*` expose and restore the per-entry setting. `SQLitePass.UI/Localization/*.json` includes the labels.
- `SQLitePass.Desktop/Services/NativeAutoTypeVerification.cs` verifies native Enter events across a separate process. `SQLitePass.Tests/AutoTypeTests.cs`, `KdbxExportTests.cs` and `KeePassXmlExportTests.cs` cover parsing and interchange. `SQLitePass.UI.Verification/Program.cs` covers the editor control.
- `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md` and both audit documents describe the change. `scripts/Verify-ReleaseArtifacts.ps1` expects 485 tests.
- Earlier milestones added modifiers, per-key delays, special keys, field references and two-channel Auto-Type. See the audit documents for evidence and remaining limits.

## 4. Architectural Decisions & Trade-offs

- Keep syntax switches per entry, with false defaults for existing vaults. This preserves literal `~`, `+`, `^` and `%` behavior for existing entries. KeePass imports opt in to KeePass syntax.
- No SQLite schema migration was needed. Preserve authenticated storage transactions, revision checks and temporary secret clearing.
- Export escapes legacy literals outside placeholders. Group default sequences are exported as configured. Groups lack per-entry syntax flags, so a group sequence can have different meaning in KeePass. A future change should address this limitation with explicit group semantics and tests for inherited sequences and mixed entry settings.
- Native Windows and XWayland verification exercises real key events in isolated synthetic scenarios. Keep focus verification and input limits in place.
- `AGENTS.md` contains permanent repository conventions. Do not mark the entire Auto-Type feature complete while other commands and platform checks remain open.

## 5. Verification & Test Results

The following commands passed locally for PR #94:

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/autotype-enter-alias-20261222-run1
git diff --check
```

Both builds had zero warnings and errors. The suite passed 485/485 tests and the UI verifier rendered 1,380 cases. PR #94 checks passed for Windows, Linux x64, shared Avalonia assembly, CodeQL analysis and Semgrep. Native Enter alias verification passed on Windows and XWayland. Release attestation was skipped for non-release runs. No failing local command or outstanding stack trace was observed.

## 6. Known Issues, Risks & Open Questions

- KeePass parity is incomplete. Consult the current catalog for status and evidence before changing counts.
- Group default Auto-Type export semantics remain a compatibility gap, especially when entries inherit a group sequence with different syntax settings.
- Auto-Type still lacks commands including `{CLEARFIELD}`, `{VKEY ...}`, `{APPACTIVATE ...}` and `{BEEP ...}`, plus additional placeholders and native interoperability coverage.
- Linux two-channel Auto-Type is limited to X11/XWayland. The initial empty-selection check and assignment cannot be atomic. Native Wayland and additional desktop environments need coverage.
- Broader work includes generator behavior, URL overrides, print/export formats, multiple vaults and synchronization, browser integration, triggers and automation APIs. Review the catalog for exact scope.

## 7. Immediate Next Steps (Ordered)

1. When work resumes, start in `SQLitePass.Core/Services/KdbxExportService.cs` and trace group default Auto-Type export. Add a focused regression test for an inherited legacy literal sequence before changing export behavior.
2. Inspect `SQLitePass.Core/Services/KeePassXmlExportService.cs`, both import services and the group model. Decide how to represent group syntax compatibly and preserve per-entry overrides and nested inheritance.
3. Implement and test the agreed behavior for both interchange formats, including round trips and mixed syntax flags. Keep Format 2 vaults readable and retain security boundaries.
4. Update the documentation and test count, run the Release gates above with a new verifier output directory, then open a draft PR and wait for required checks before squash-merging.
5. Refresh the handoff at the next pause. Continue the parity objective only when authorized.
