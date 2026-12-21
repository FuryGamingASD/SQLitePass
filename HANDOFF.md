# SQLitePass KeePass parity handoff

## Objective & Scope

Continue implementing the built-in KeePass 2.x capabilities tracked in `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md`. Preserve SQLitePass's SQLite-native vault architecture and existing Format 2 vault compatibility. The overall parity objective remains open. The audit tracks 48 capability units, with 15 complete, 22 partial, 10 missing and one third-party plugin ecosystem item outside scope. These are checklist counts rather than a weighted parity score.

The latest feature milestone adds KeePass two-channel Auto-Type obfuscation, or TCATO, for Windows. It is complete as a Windows capability with import/export persistence and synthetic native verification. Linux retains imported `DataTransferObfuscation` values while using normal keyboard Auto-Type. Further platform support, broader real-KeePass interoperability and the remaining catalog gaps are still in scope. See the [KeePass TCATO description](https://keepass.info/help/v2/autotype_obfuscation.html) and [Auto-Type guide](https://keepass.info/help/base/autotype.html).

Definition of done for the wider project means implementing or explicitly justifying every in-scope built-in KeePass feature, preserving existing vaults, documenting platform and security limits, and providing appropriate automated and interoperability evidence. For each user-facing milestone, update the README, changelog, relevant guide and both audit documents. Run Release verification, open a `codex/` pull request, wait for required checks, and merge after they pass.

Keep authenticated storage reads and writes inside storage transaction APIs. Preserve revision checks and the explicit destination confirmation for Auto-Type. Clear temporary entry data, compiled steps and secret buffers. Never put real credentials in tests, fixtures, logs or documentation.

## Current Git & Environment State

The requested `git status`, `git diff` and `git log -n 10` inspection was performed after PR #85 merged and before this handoff-state refresh. At that checkpoint, `main` was clean and up to date at `e4b1fad3b81f8b1214ee2121ff08d87dc9e1851b`. PR #84 added the feature milestone as `cfc125eef7982bdf6cae27f385a47a64a6cfac10`. PR #85 added the handoff document as `e4b1fad3b81f8b1214ee2121ff08d87dc9e1851b`. This state refresh was authored on `codex/refresh-keepass-handoff-state` from `e4b1fad`. Its only repository change is `HANDOFF.md`, with no other staged or unstaged files. The checkpoint log below is the exact log from the inspected state. A later handoff-only merge advances `main`, so run `git log -n 10` after checkout to see the then-current head.

The checkpoint log was:

```text
e4b1fad docs: refresh KeePass parity handoff (#85)
cfc125e Add KeePass two-channel Auto-Type (#84)
8105421 docs: add parity work handoff and repository guidance (#83)
b7219d3 feat: resolve KeePass Auto-Type field references (#82)
05afc9e feat: add KeePass Auto-Type text transformations (#81)
dcf1373 Expand Auto-Type placeholders in window filters (#80)
8befe20 feat: add KeePass date and time Auto-Type placeholders (#79)
0932cf5 feat: add KeePass URL and UUID Auto-Type placeholders (#78)
7f5ca73 feat: add KeePass group Auto-Type placeholders (#77)
ac6486c feat: search and type group notes (#76)
4b06cc3 feat: add KeePass-compatible group notes (#75)
```

`AGENTS.md` exists in the repository root. PR #84 added the permanent Windows Auto-Type clipboard lease convention. It also documents architecture, compatibility, required release gates, documentation expectations and PR workflow. No additional permanent convention from this session needs to be added there.

Environment observed on the development machine:

- Windows host with PowerShell 7.6.9.
- .NET SDK 10.0.404, pinned by `global.json`.
- Git 2.56.0.windows.3.
- GitHub CLI 2.103.2.
- Local .NET tool `vpk` 1.2.161, pinned in `.config/dotnet-tools.json`.

Local build, test and UI verification commands have no required environment variables. Candidate packaging and isolated native CI verification use the names `RUNNER_ENVIRONMENT`, `PACKAGE_IDENTITY` and `UPDATE_SIGNING_PUBLIC_KEY`. The release plan uses `RELEASE_REHEARSAL`. GitHub Actions scripts also read standard names including `GITHUB_ACTIONS`, `GITHUB_EVENT_NAME`, `GITHUB_REF`, `GITHUB_SHA`, `GITHUB_OUTPUT`, `GITHUB_REPOSITORY` and `GITHUB_STEP_SUMMARY`. Linux desktop checks use `DISPLAY`, `XDG_CURRENT_DESKTOP` and `XDG_SESSION_ID`. Optional platform verification reads `APPIMAGE`, `SQLITEPASS_VERIFY_WAYLAND_CLIPBOARD`, `SQLITEPASS_VERIFY_WINDOWS_CLIPBOARD_HISTORY`, `SQLITEPASS_VERIFY_XWAYLAND_DESKTOP` and `SQLITEPASS_TRAY_PROBE_WATCHER`. Values are omitted.

PR [#84, Add KeePass two-channel Auto-Type](https://github.com/FuryGamingASD/SQLitePass/pull/84) merged on 2026-12-21. Its squash commit is `cfc125eef7982bdf6cae27f385a47a64a6cfac10`.

## Completed Work & Key Files

- `SQLitePass.Core/Models/PwEntry.cs` adds `AutoTypeDataTransferObfuscation` and copies it into overview entries. `SQLitePass.Core/Models/EntrySerialization.cs` includes it in the authenticated Auto-Type execution projection and encrypted entry payload.
- `SQLitePass.Core/Services/AutoTypeService.cs` adds the clipboard-session interface and the TCATO path in `ExecuteAutoTypeCoreAsync`. Safe text fragments alternate between clipboard paste and simulated keys. Whitespace, controls, Auto-Type syntax characters and UTF-16 surrogate units stay on the keyboard channel. The service checks the target before input, checks the clipboard lease before paste, waits 100 ms for the destination to process Ctrl+V, checks the lease again and stops the remaining sequence if it changed.
- `SQLitePass.Core/Services/AutoTypeObfuscationSplit.cs` creates a deterministic, text-derived character mask. It guarantees that each eligible fragment uses both channels and clears temporary source, seed, mask and clipboard text buffers.
- `SQLitePass.Core/Services/WindowsAutoTypeClipboardSession.cs` snapshots only an empty clipboard or `CF_TEXT` and `CF_UNICODETEXT` formats. It installs Windows privacy formats and an identifying lease, clears transient fragments, and restores the previous plain-text formats only while its lease remains recognizable. Unsupported formats or a lease change detected before paste cause keyboard fallback.
- `SQLitePass.Core/Services/WindowsAutoTypeInput.cs` sends Ctrl+V and sets the Win32 extended-key flag for left and right arrows used by TCATO.
- `SQLitePass.Desktop/VaultWindow.AutoType.cs` and `SQLitePass.UI/MainWindow.xaml.cs` pass the respective window handle into the Windows input adapter. `SQLitePass.Desktop/EntryEditor.axaml` and `SQLitePass.UI/Dialogs/EntryEditDialog.xaml` expose the option on Windows. The Avalonia editor shows imported settings as unavailable on Linux.
- `SQLitePass.Core/Services/KdbxImportService.cs`, `KdbxExportService.cs`, `KeePassXmlImport.cs` and `KeePassXmlExportService.cs` preserve `DataTransferObfuscation` in KDBX and KeePass XML. Format 2 vaults remain readable without a schema migration.
- `SQLitePass.Tests/AutoTypeTests.cs`, `KdbxImportTests.cs`, `KdbxExportTests.cs`, `KeePassXmlImportTests.cs` and `KeePassXmlExportTests.cs` cover splitting, exact reconstruction, fallback, lease replacement, cleanup and import/export persistence.
- `SQLitePass.Desktop/Services/NativeAutoTypeVerification.cs` runs a synthetic two-channel Auto-Type scenario against a separate target process on isolated CI desktops. It reports the received synthetic text on mismatch. `SQLitePass.Desktop/Services/X11AutoTypeInput.cs` includes arrow keys in its native preparation plan, while Linux TCATO execution remains unavailable.
- `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md` and `scripts/Verify-ReleaseArtifacts.ps1` document the milestone, limits and 472-test expectation. `AGENTS.md` records the clipboard lease rule.

## Architectural Decisions & Trade-offs

- Store the integer KeePass field in the encrypted JSON entry payload. No SQLite schema change is needed, and old Format 2 entries deserialize with the disabled default.
- Keep the feature opt-in per entry, matching KeePass. Windows editors can enable it. Linux editors retain an imported value and show it unavailable until there is an appropriate native clipboard implementation and test evidence.
- Use a deterministic text-derived split so repeated Auto-Type sends the same partition of a given string. KeePass documents this property as a defense against combining fragments captured across repeated sends. This remains an obfuscation layer and does not protect against a dedicated process observing both keyboard and clipboard.
- Restrict eligible clipboard contents to plain text. Rich clipboard formats are rejected because their ownership and restoration semantics are not covered. The normal keyboard route remains available when the clipboard is unavailable or changed before paste.
- Identify SQLitePass's temporary clipboard contents with a lease format and ID. A prior owner handle alone is not sufficient for restoration because another clipboard operation from the same application window could have replaced the temporary data. Restore only when the exact lease still matches, which preserves newer clipboard contents.
- Wait 100 ms after Ctrl+V before clearing the fragment. An earlier 10 ms delay failed on a Windows PR runner because the target had not consumed the clipboard fragment. Sending left/right arrows without the extended-key flag also proved unreliable, so the Windows adapter sets it for both navigation keys.
- Keep Linux on keyboard fallback for now. X11 and Wayland selection ownership, clipboard-manager persistence and safe restoration need separate implementation and native coverage before enabling TCATO there.
- A first CI failure exposed missing username fragments while keyboard-channel characters arrived. The reported text was `ynthUs42\nSynthetic!@#�93`. After the longer paste-processing wait and extended-arrow correction, the native test passed on both push and PR verification runs.

## Verification & Test Results

The final feature commit was `d6dd48146718515c2d8f882796272e25e6938a00`. These local Release commands passed against it:

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/autotype-tcato-20261221-run4
git diff --check
```

Both builds completed with zero warnings and zero errors. All **472 tests passed**. The UI verifier rendered **1,380 in-memory WPF layout cases** without showing windows or sending desktop input. The five localization JSON files parsed successfully. There are no currently failing tests or checks.

Native verification uses disposable GitHub-hosted desktop runners. The final head passed the push Verify run [50878836338](https://github.com/FuryGamingASD/SQLitePass/actions/runs/50878836338) and PR Verify run [50878848730](https://github.com/FuryGamingASD/SQLitePass/actions/runs/50878848730). Linux x64 and Windows passed in both runs. Candidate assembly passed. Analyze C#, Semgrep OSS and Semgrep SAST passed. Release artifact attestation was skipped because this was not a release workflow. The Windows job logged successful native clipboard, TCATO, focus-loss and global-shortcut verification.

The first PR-run failure on an earlier commit was resolved before merge. Its last observed result showed that the clipboard fragment could be cleared before the target processed Ctrl+V. The final CI runs passed with the 100 ms delay and corrected arrow flags.

## Known Issues, Risks & Open Questions

- KeePass parity remains incomplete. The current audit is 15 complete, 22 partial, 10 missing and one out of scope. Continue to treat the two audit documents as the source of truth.
- TCATO is currently executed only on Windows. Linux imports preserve the setting and use standard keyboard input.
- The native TCATO target is a synthetic Avalonia text-entry window. It proves the clipboard and key reconstruction path on CI, while interoperability with real KeePass installations and a broader set of target controls remains open.
- Clipboard replacement can occur in the short interval after a successful lease check and before the destination processes Ctrl+V. The post-paste lease check stops the rest of the sequence when a change is detected, though Windows has no atomic operation that binds clipboard ownership to a destination paste. Keep this limitation documented.
- Clipboard cleanup and restoration are bounded by Windows clipboard availability. If another process holds the clipboard throughout all clearing retries, the service surfaces a cleanup error and disposal retries. Under persistent contention, the transient fragment could remain until the system releases the clipboard. If contention affects only final restoration, the prior plain-text value may not be restored. A clipboard replacement by another application is preserved.
- TCATO requires editable controls that accept paste and left/right navigation. Controls that move focus at a maximum length or reinterpret arrow keys may not reconstruct correctly, as KeePass also documents.
- UI verification confirms localization and layout, while native input behavior is covered in CI. The development host did not run `--verify-desktop` because that command is intentionally gated to isolated GitHub-hosted runners.
- The `UPDATE_SIGNING_PUBLIC_KEY` value is intentionally not present in this handoff. No API keys, tokens, passwords or private signing material belong in it.

## Immediate Next Steps (Ordered)

1. Start with `SQLitePass.Desktop/Services/X11AutoTypeInput.cs`. Add an opt-in Linux clipboard-session path for TCATO, using the existing X11 selection ownership approach in `SQLitePass.Desktop/Services/X11SensitiveClipboard.cs` only after confirming that prior clipboard contents can be safely handled and restored. Refuse the clipboard channel when a clipboard manager or ownership change makes it unsafe, and preserve keyboard fallback.
2. Add Linux-focused tests in `SQLitePass.Tests/AutoTypeTests.cs` for split reconstruction, clipboard-manager refusal, replacement and cleanup. Add native XWayland verification in `SQLitePass.Desktop/Services/NativeAutoTypeVerification.cs` before making the option editable on Linux.
3. If Linux native evidence is insufficient, keep the option unavailable there and document that result. Do not claim cross-platform TCATO from the Windows implementation.
4. Re-run both Release builds, the full test suite, the UI layout verifier and `git diff --check`. Update `scripts/Verify-ReleaseArtifacts.ps1` whenever the test count changes.
5. Open a draft PR from a `codex/` branch, inspect Linux and Windows native check diagnostics, then mark the PR ready and squash merge after required checks pass. Verify the merged main workflow.
6. Re-audit the remaining KeePass capabilities in `docs/audit/KEEPASS_FEATURE_CATALOG.md` and continue until each in-scope item has completion evidence or a documented reason to remain outside scope.
