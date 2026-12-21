# SQLitePass — handoff for a fresh Codex session

## 1. Objective & Scope

Continue the incremental implementation of built-in KeePass 2.x capabilities in SQLitePass. The parity scope and evidence ledger are `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md`. The definition of done is to implement or explicitly justify every in-scope built-in capability, retain automated and interoperability evidence, document security and platform limits, and preserve existing SQLitePass vaults. SQLite remains the native format. KDBX and KeePass XML remain import/export boundaries.

The latest feature milestone adds KeePass Auto-Type `{DELAY=X}` timing. PR [#91](https://github.com/FuryGamingASD/SQLitePass/pull/91) merged to `main` on 2026-12-21 as `e51b878976ebeecc4d17d368dbfe7e3e0904b937`. This changes no database schema or Format 2 vault data. KeePass parity remains an open project objective. Do not mark the overall objective complete.

For every user-visible milestone, update `README.md`, `CHANGELOG.md`, the relevant feature guide, and both parity documents. Run the required Release gates, open a draft PR from a `codex/` branch, resolve CI failures, and merge once required checks pass.

## 2. Current Git & Environment State

Immediately before authoring this handoff, the repository was inspected on `main` at `e51b878976ebeecc4d17d368dbfe7e3e0904b937`. `git status --short --branch` showed a clean tree tracking `origin/main`. `git diff --` and `git diff --cached --` were empty. The exact `git log -n 10 --oneline --decorate` was:

```text
e51b878 (HEAD -> main, origin/main, origin/HEAD) feat: add KeePass Auto-Type default delay (#91)
0c3e34c docs: align handoff with merged checkpoint (#90)
5177427 docs: refresh Auto-Type special keys handoff (#89)
74ed0f2 feat: add KeePass Auto-Type special keys (#88)
5c8efb9 Add Linux X11 two-channel Auto-Type (#87)
6b5225c docs: record final handoff checkpoint (#86)
e4b1fad docs: refresh KeePass parity handoff (#85)
cfc125e Add KeePass two-channel Auto-Type (#84)
8105421 docs: add parity work handoff and repository guidance (#83)
b7219d3 feat: resolve KeePass Auto-Type field references (#82)
```

This document is the sole intended handoff change. `AGENTS.md` exists at the repository root and already contains the architecture, Format 2 compatibility, secret-handling, documentation, Release verification, and PR workflow conventions. No new permanent convention from this milestone needs to be added there.

Observed development environment:

- Windows with PowerShell 7.6.9.
- .NET SDK 10.0.404, pinned by `global.json`.
- Git 2.56.0.windows.3.
- GitHub CLI 2.103.2.
- Local .NET tool `vpk` 1.2.161, pinned in `.config/dotnet-tools.json`.

Local build and test commands use no environment variables. CI, packaging, and optional desktop probes may use these variable names. Values are intentionally omitted: `RUNNER_ENVIRONMENT`, `PACKAGE_IDENTITY`, `UPDATE_SIGNING_PUBLIC_KEY`, `RELEASE_REHEARSAL`, `GITHUB_ACTIONS`, `GITHUB_EVENT_NAME`, `GITHUB_REF`, `GITHUB_SHA`, `GITHUB_OUTPUT`, `GITHUB_REPOSITORY`, `GITHUB_STEP_SUMMARY`, `DISPLAY`, `DBUS_SESSION_BUS_ADDRESS`, `XDG_CURRENT_DESKTOP`, `XDG_SESSION_ID`, `APPIMAGE`, `SQLITEPASS_VERIFY_WAYLAND_CLIPBOARD`, `SQLITEPASS_VERIFY_WINDOWS_CLIPBOARD_HISTORY`, `SQLITEPASS_VERIFY_XWAYLAND_DESKTOP`, and `SQLITEPASS_TRAY_PROBE_WATCHER`.

## 3. Completed Work & Key Files

- `SQLitePass.Core/Services/AutoTypeService.cs` adds `AutoTypeStep.KeypressDelayMilliseconds`, initialized to the existing 10 ms interval. The Auto-Type compiler tracks the active delay and applies it to following literal text, expanded placeholders, environment-variable text, special keys, and repeats.
- `SQLitePass.Core/Services/AutoTypeService.cs` parses case-insensitive `{DELAY=X}` with invariant integer parsing. It accepts 0–10,000 ms and preserves `{DELAY X}` as a one-time wait. It bounds combined explicit waits and configured delay beyond the 10 ms baseline to 30,000 ms per sequence.
- `SQLitePass.Core/Services/AutoTypeService.cs` passes the active interval to `SendCharacter` and `SendKey`. The previous 30 ms post-step wait was removed so the configured per-key interval controls timing between input events. Explicit `{DELAY X}` waits remain.
- `SQLitePass.Desktop/Services/NativeAutoTypeVerification.cs` places `{DELAY=25}` between F1 and F2 in the native special-key scenario. Windows and XWayland CI exercise the command along with native input verification.
- `SQLitePass.Tests/AutoTypeTests.cs` adds tests for case-insensitive parsing, propagation across text and repeated special keys, resetting to zero, environment-variable expansion, malformed values, interval limits, and the total delay budget. Suite count is now 477.
- `scripts/Verify-ReleaseArtifacts.ps1` updates `ExpectedTests` to 477.
- `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, and `docs/audit/KEEPASS_PARITY.md` describe the new behavior, limits, verification, and remaining gaps.
- Earlier Auto-Type work includes named special keys and aliases, bounded repeats, escaped literal syntax, field references, text transformations, window associations, group and date/time placeholders, and two-channel clipboard obfuscation. See the audit docs and earlier merged PRs #83–#90 for details.

## 4. Architectural Decisions & Trade-offs

- Keep the implementation additive in the Auto-Type compiler and executor. Do not alter the SQLite schema, encrypted payloads, or Format 2 vault compatibility for sequence timing.
- Preserve the existing 10 ms default. `{DELAY=X}` only affects later key events and can be changed again in the sequence. `{DELAY X}` remains a one-time wait.
- Interpret both forms with invariant integer parsing. Bound a per-key interval to 10 seconds and the explicit plus configured additional wait budget to 30 seconds, limiting delays from stored sequences.
- Retain SQLitePass's existing literal meaning for unbraced `~`, even though KeePass treats it as Enter. Use `{ENTER}` to send Enter and `{~}` for an explicit literal tilde. Changing unbraced `~` requires a compatibility review of existing saved sequences.
- The per-key delay applies to both character events and special-key events, including repetitions. For two-channel text reconstruction, budget accounting allows two key events per text character.
- Auto-Type is still partial. The current milestone does not claim support for modifier syntax or all KeePass commands and placeholders.
- Follow `AGENTS.md` for authenticated storage transaction boundaries, target verification, and clearing temporary secret data. Keep real credentials out of tests, logs, and docs.

## 5. Verification & Test Results

The complete local Release gate passed for the merged `{DELAY=X}` milestone:

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/autotype-default-delay-20261221-run2
git diff --check
```

Both Release solution builds passed with zero warnings and errors. The test suite passed **477/477**. The UI verifier rendered **1,380** in-memory layout cases. `git diff --check` passed. The native Windows and XWayland CI verification includes the default-delay token.

PR [#91](https://github.com/FuryGamingASD/SQLitePass/pull/91) merged after checks passed. The push Verify run [50906995264](https://github.com/FuryGamingASD/SQLitePass/actions/runs/50906995264) and PR Verify run [50907005353](https://github.com/FuryGamingASD/SQLitePass/actions/runs/50907005353) passed on Windows and Linux x64 and assembled the shared Avalonia candidate. The run summaries skipped release artifact attestation because these were not release runs. CodeQL Analyze C# passed in [run 50907005352](https://github.com/FuryGamingASD/SQLitePass/actions/runs/50907005352). Semgrep SAST and Semgrep OSS passed. A separate CodeQL check was skipped by its workflow condition. No checks are currently failing.

There are no failing local build, lint, or test commands to report for this milestone. No error stack traces are outstanding.

## 6. Known Issues, Risks & Open Questions

- Overall KeePass parity is incomplete. The audit currently records 15 complete, 22 partial, 10 missing, and one third-party plugin ecosystem capability outside scope. Reconfirm these counts before changing them.
- Auto-Type remains partial. Modifier syntax is not implemented. Other remaining commands include `{CLEARFIELD}`, `{VKEY ...}`, `{APPACTIVATE ...}`, and `{BEEP ...}`, along with additional placeholders and native interoperability verification.
- Unbraced `~` remains literal for compatibility. KeePass treats it as Enter. Do not change this without assessing existing saved sequences.
- Linux two-channel Auto-Type remains limited to X11/XWayland. Native Wayland and additional desktop environments need coverage. X11 has a race between confirming an empty clipboard selection and assigning SQLitePass's selection, since portable atomic compare-and-set ownership is unavailable.
- Broader remaining areas include additional generator behavior, URL overrides, print/export formats, more interchange formats, multiple vaults and synchronization, browser integration, triggers, and public automation APIs. Use the parity documents as the source of truth.
- No database or vault schema change was made by PR #91.

## 7. Immediate Next Steps (Ordered)

1. Start with `docs/audit/KEEPASS_FEATURE_CATALOG.md`. Reconfirm the Auto-Type gaps and choose the next milestone using user impact, KeePass documentation, and implementation risk. Auto-Type modifier syntax is a high-impact candidate.
2. Before editing, inspect `SQLitePass.Core/Services/AutoTypeService.cs`, especially `AutoTypeStep`, `IAutoTypeInput`, sequence compilation, and execution. If selecting modifier syntax, design explicit modifier press/release steps, then inspect `SQLitePass.Core/Services/WindowsAutoTypeInput.cs` and `SQLitePass.Desktop/Services/X11AutoTypeInput.cs` for safe platform mappings. Consult the current KeePass Auto-Type documentation and preserve unbraced `~` behavior.
3. Add focused parser, execution-order, cancellation, and native input tests for the selected capability. Keep bounds and target verification intact. Update `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, both parity docs, and `scripts/Verify-ReleaseArtifacts.ps1` if the test count changes.
4. Run both Release solution builds, the full test suite, the UI layout verifier, and `git diff --check`. Include isolated native platform evidence when the change uses native keyboard or clipboard behavior.
5. Open a draft PR from a `codex/` branch. Wait for required Windows/Linux and analysis checks, investigate and fix failures, mark the PR ready, and squash-merge after all required checks pass.
6. Verify `main` and the working tree after merge. Continue the parity objective from the audit catalog. Do not mark the overall project goal complete until all in-scope capabilities are addressed with evidence.
