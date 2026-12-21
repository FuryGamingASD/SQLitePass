# SQLitePass — handoff for a fresh Codex session

## Objective & Scope

Continue the progressive implementation of KeePass 2.x built-in functionality in SQLitePass. Use docs/audit/KEEPASS_PARITY.md and docs/audit/KEEPASS_FEATURE_CATALOG.md as the scope and evidence ledger. Preserve SQLite as the native vault format and keep existing Format 2 vaults readable. KDBX and KeePass XML remain import/export boundaries.

The project definition of done is to implement or explicitly justify every in-scope built-in KeePass capability, preserve existing vaults, document platform and security limits, and retain automated and interoperability evidence. For each user-visible milestone, update README.md, CHANGELOG.md, the relevant guide, and both audit documents. Run Release verification, open a codex/ pull request, and merge once required checks pass. The current audit counts are 15 complete, 22 partial, 10 missing, and one third-party plugin ecosystem item outside scope. These are checklist counts rather than a weighted parity score.

The latest feature milestone implements KeePass Auto-Type named special keys, aliases, bounded repeat counts, and escaped literal characters. PR [#88](https://github.com/FuryGamingASD/SQLitePass/pull/88) merged to main as 74ed0f29aa98d2c7611c1407d8d8c34eddd111b2 on 2026-12-21. It adds no vault schema or Format 2 data change. Handoff PR [#89](https://github.com/FuryGamingASD/SQLitePass/pull/89) then merged as 51774274103dd0b9f175a2519dcb6513a677ebeb. KeePass parity remains an ongoing objective.

## Current Git & Environment State

The state was inspected immediately before this handoff refresh. The active branch is codex/handoff-post-merge-parity-checkpoint, based on main at 51774274103dd0b9f175a2519dcb6513a677ebeb. At inspection, git status --short --branch showed a clean working tree. Both staged and unstaged diffs were empty. This refresh is the only intended working-tree change. The exact git log -n 10 --oneline --decorate at that inspection is:

    5177427 (HEAD -> codex/handoff-post-merge-parity-checkpoint, origin/main, origin/HEAD, main) docs: refresh Auto-Type special keys handoff (#89)
    74ed0f2 feat: add KeePass Auto-Type special keys (#88)
    5c8efb9 Add Linux X11 two-channel Auto-Type (#87)
    6b5225c docs: record final handoff checkpoint (#86)
    e4b1fad docs: refresh KeePass parity handoff (#85)
    cfc125e Add KeePass two-channel Auto-Type (#84)
    8105421 docs: add parity work handoff and repository guidance (#83)
    b7219d3 feat: resolve KeePass Auto-Type field references (#82)
    05afc9e feat: add KeePass Auto-Type text transformations (#81)
    dcf1373 Expand Auto-Type placeholders in window filters (#80)
    8befe20 feat: add KeePass date and time Auto-Type placeholders (#79)

AGENTS.md exists in the repository root. It already records SQLite and Format 2 compatibility, storage and secret-handling rules, documentation and verification requirements, and PR workflow. This milestone did not introduce another permanent repository convention. The handoff refresh itself is the only intended working-tree change. It had not been staged, committed, or pushed at the time of inspection.

Environment observed on the development machine:

- Windows with PowerShell 7.6.9.
- .NET SDK 10.0.404, pinned in global.json.
- Git 2.56.0.windows.3.
- GitHub CLI 2.103.2.
- Local .NET tool vpk 1.2.161, pinned in .config/dotnet-tools.json.

Local build and test commands need no environment variables. CI, packaging, and optional desktop probes use names including RUNNER_ENVIRONMENT, PACKAGE_IDENTITY, UPDATE_SIGNING_PUBLIC_KEY, RELEASE_REHEARSAL, GITHUB_ACTIONS, GITHUB_EVENT_NAME, GITHUB_REF, GITHUB_SHA, GITHUB_OUTPUT, GITHUB_REPOSITORY, GITHUB_STEP_SUMMARY, DISPLAY, DBUS_SESSION_BUS_ADDRESS, XDG_CURRENT_DESKTOP, XDG_SESSION_ID, APPIMAGE, SQLITEPASS_VERIFY_WAYLAND_CLIPBOARD, SQLITEPASS_VERIFY_WINDOWS_CLIPBOARD_HISTORY, SQLITEPASS_VERIFY_XWAYLAND_DESKTOP, and SQLITEPASS_TRAY_PROBE_WATCHER. Values are omitted.

## Completed Work & Key Files

- SQLitePass.Core/Services/AutoTypeService.cs adds AutoTypeStep.RepeatCount, case-insensitive special-key parsing, aliases, escaped literal syntax, and repeated key execution through the existing safe input path. Supported names include Tab, Enter, arrows, Insert, Delete, Home, End, Page Up/Down, Space, Backspace, Break, Caps Lock, Escape, Windows keys, Apps, Help, Num Lock, Print Screen, Scroll Lock, F1–F16, numpad digits, and numpad arithmetic keys. Aliases include INS, DEL, PGUP, PGDN, BS, BKSP, and LWIN/RWIN.
- SQLitePass.Core/Services/AutoTypeService.cs bounds one repeated token to 1,000 key presses and the parsed sequence to 4,096 repeated presses. It supports repeated key syntax such as {TAB 5} and escaped literal special characters including braces, parentheses, brackets, plus, caret, percent, tilde, and closing brace.
- SQLitePass.Core/Services/WindowsAutoTypeInput.cs sets Windows extended-key flags for navigation, system, lock, Print Screen, and keypad divide keys.
- SQLitePass.Desktop/Services/X11AutoTypeInput.cs maps the new virtual keys to X11 keysyms, including F1–F16 and keypad keys. Lock-key input refreshes keyboard state and the typing plan.
- SQLitePass.Desktop/Services/NativeAutoTypeVerification.cs adds an isolated peer-process scenario that verifies exact native key events for Backspace, Tab, arrows, Home/End, Insert/Delete, Page Up/Down, Escape, F1/F2, and Enter.
- SQLitePass.Tests/AutoTypeTests.cs adds regression coverage for mappings and aliases, escaped characters, repeat limits, and execution order.
- scripts/Verify-ReleaseArtifacts.ps1 updates ExpectedTests to 475.
- README.md, CHANGELOG.md, docs/AUTOTYPE_ASSOCIATIONS.md, docs/audit/KEEPASS_PARITY.md, and docs/audit/KEEPASS_FEATURE_CATALOG.md document the milestone, limits, and remaining parity gaps.
- Earlier merged Linux TCATO work is in SQLitePass.Desktop/Services/X11AutoTypeInput.cs, SQLitePass.Desktop/Services/X11SensitiveClipboard.cs, SQLitePass.Desktop/Services/NativeAutoTypeVerification.cs, SQLitePass.Desktop/Program.cs, and SQLitePass.Core/Services/AutoTypeService.cs. That feature requires an empty X11 selection and no clipboard manager in production, keeps keyboard fallback, and preserves Format 2 vault compatibility.

## Architectural Decisions & Trade-offs

- Auto-Type sequence parsing is additive and does not change SQLitePass Format 2 storage, encrypted payloads, or database schema.
- KeePass-style names and aliases are matched case-insensitively. Repeat counts are deliberately bounded to avoid unbounded key dispatch from a saved or user-entered sequence.
- The parser handles the literal opening-brace token (two opening braces followed by a closing brace) and the literal closing-brace token (an opening brace followed by two closing braces) explicitly. A generic brace scan can otherwise interpret the literal brace as a nested placeholder.
- Existing SQLitePass semantics for unbraced ~ are retained as literal text for saved sequence compatibility. {~} is available as an explicit escaped literal. KeePass advanced commands and standalone modifier forms remain unsupported and are listed in docs/AUTOTYPE_ASSOCIATIONS.md.
- The current milestone covers common named key tokens, aliases, repetitions, and escaped literals. It does not claim complete KeePass Auto-Type syntax parity.
- Linux X11/XWayland native input maps through X11 keysyms. Native Wayland input is a separate platform path and remains outside this implementation.
- Linux TCATO is a separate, partial feature. X11 does not provide portable atomic compare-and-set selection ownership, so a documented race remains between checking for an empty selection and assigning SQLitePass's temporary transfer. Clipboard cleanup is restricted to the same selection owner and transfer identity. Do not describe this protection as atomic.
- Existing safety rules in AGENTS.md remain in force. Keep authenticated storage operations within storage transaction APIs, preserve revision checks and target confirmation, clear temporary secret data, and keep real credentials out of tests, logs, and docs.

## Verification & Test Results

Local Release verification passed for this feature:

    dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
    dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
    dotnet build SQLitePass.Desktop/SQLitePass.Desktop.csproj -c Release --no-restore --warnaserror
    dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
    dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/autotype-special-keys-20261221-run1
    git diff --check

Both solution builds passed with zero warnings and errors. The targeted Desktop build passed after the final native verifier log adjustment. The full suite passed 475/475 tests. The UI verifier passed 1,380 layout cases. git diff --check passed before this handoff refresh. The Legacy WPF build preceded a later Desktop-only verifier log adjustment, and the affected Desktop project was rebuilt afterward.

PR [#88](https://github.com/FuryGamingASD/SQLitePass/pull/88) merged after all feature checks passed. Push Verify run [50898049499](https://github.com/FuryGamingASD/SQLitePass/actions/runs/50898049499) and PR Verify run [50898211851](https://github.com/FuryGamingASD/SQLitePass/actions/runs/50898211851) passed on Windows and Linux x64. Both runs reported 475 tests passed. Native Windows and XWayland logs reported “Verified native KeePass special Auto-Type keys through a separate process.” The shared Avalonia candidate assembly passed. Release artifact attestation was skipped because these were not release runs. PR CodeQL's Analyze C# job passed, and Semgrep SAST plus Semgrep OSS passed.

The handoff-only PR [#89](https://github.com/FuryGamingASD/SQLitePass/pull/89) also passed the Verify workflow on Windows and Linux x64, candidate assembly, CodeQL Analyze C#, Semgrep SAST, and Semgrep OSS. Release artifact attestation was skipped because this was not a release run. It merged as 51774274103dd0b9f175a2519dcb6513a677ebeb. There are no currently failing checks.

## Known Issues, Risks & Open Questions

- KeePass parity remains incomplete. The audit currently records 15 complete, 22 partial, 10 missing, and one third-party plugin ecosystem capability out of scope. Reconfirm the audit before changing these counts.
- KeePass Auto-Type still has advanced syntax gaps, including standalone modifiers, {CLEARFIELD}, {VKEY ...}, {APPACTIVATE ...}, {BEEP ...}, and {DELAY=...}. Consult docs/AUTOTYPE_ASSOCIATIONS.md before extending the grammar.
- The supported repeat limits are 1,000 presses per token and 4,096 total in a parsed sequence. Keep tests and documentation aligned if a future change adjusts them.
- Unbraced ~ deliberately remains a literal in SQLitePass. Any change to its meaning requires a compatibility review of existing saved sequences and migration or opt-in considerations.
- Linux TCATO remains limited to X11/XWayland. Native Wayland, additional desktop environments, varied destination controls, and broad interoperability with real KeePass installations need additional evidence. The X11 selection ownership race remains documented.
- The broader partial and missing parity areas include additional generator behavior, URL overrides, print/export formats, more interchange formats, multiple vaults and synchronization, browser integration, triggers, and public automation APIs. Use the two audit documents as the source of truth.
- No database or vault schema changes were made in the latest milestone.

## Immediate Next Steps (Ordered)

1. Start in docs/audit/KEEPASS_FEATURE_CATALOG.md. Review the remaining partial and missing built-in capabilities and choose a high-impact feasible gap. Cite authoritative KeePass behavior and preserve the current completion counts until the next milestone has passed its evidence gates.
2. Before coding, inspect the selected feature's current model, storage transaction boundary, relevant desktop paths, documentation, and tests. Preserve SQLitePass Format 2 compatibility and avoid broad refactors outside the selected capability.
3. Implement the capability with focused regression tests and relevant interoperability checks. Update README.md, CHANGELOG.md, the relevant feature guide, and both audit documents. Update scripts/Verify-ReleaseArtifacts.ps1 ExpectedTests if the test count changes.
4. Run both Release solution builds, the full test suite, the UI layout verifier, and git diff --check. Add isolated native platform evidence for features that use native input or clipboard operations.
5. Open a draft PR from a codex/ branch. Inspect required CI and security checks, fix any failures, mark the PR ready only after checks pass, and squash merge it.
6. Verify the merged main state and working tree, then repeat the parity review from the audit catalog.
