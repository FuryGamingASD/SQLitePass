# Browser form filling

## Status and scope

The current implementation is a partial direct-fill path for the Avalonia and legacy WPF desktop clients with Google Chrome, Microsoft Edge and Mozilla Firefox on Windows and Linux. Firefox uses the same Manifest V3 flow with a non-persistent background script and an explicit Gecko add-on ID. The native host accepts only the packaged Chromium ID or Firefox ID with the matching browser launch-argument contract. It is separate from the non-secret Core authorization contract delivered in PR #254. Automated tests cover protocol forwarding for both browser identities, desktop pickers and form behavior. Installed-browser checks remain a separate evidence item. Safari and browser-store publication are not included.

The flow is user-started from the extension popup. SQLitePass must have an active unlocked vault. The app displays the requested HTTP(S) origin, lets the user choose a matching active entry and asks for a second local confirmation. It does not submit the form.

## Components

- `browser/extension/manifest.json` is a Manifest V3 extension with `activeTab`, `scripting` and `nativeMessaging`. Chromium uses its service worker and Firefox uses the paired event-page background script. Both paths use the same request code. The extension has no persistent host permission and does not store credentials.
- `browser/extension/service-worker.js` binds the request to one active tab in the last-focused browser window. It compares the active-tab query with `tabs.get()` before sending authorization, before answering the desktop context challenge, after credentials return and immediately before asking the browser to compile the fill script. It injects only into the main frame.
- `SQLitePass.BrowserNativeHost` validates the exact packaged extension identity and the browser-specific process arguments, then relays bounded, length-prefixed UTF-8 frames between Chromium/Firefox and the app pipe.
- `SQLitePass.BrowserIntegration.Services.BrowserDirectFillPipeServer` is the shared current-user-only pipe relay. Avalonia and WPF each start one pipe only for their active unlocked vault, then stop it during lock and close.
- `VaultWindow.BrowserFill.cs` and `SQLitePass.UI/MainWindow.BrowserFill.cs` select a candidate and require a second local confirmation. `BrowserFillAuthorizationBroker.CompleteAndLoadCredentialsAsync` validates the post-confirmation tab/origin and loads the selected credentials in an authenticated storage read that rechecks entry ID, revision, URL origin and active group.
- `SQLitePass.UI/Dialogs/BrowserFillDialogs.cs` implements the WPF candidate picker and confirmation. `WindowSecurityService` applies the configured capture protection to both dialogs.
- `EntrySerialization.BrowserCandidateOptions`, `BrowserCredentialOptions` and `BrowserGroupOptions` project only fields needed by each step. Candidate discovery does not deserialize passwords, attachments, notes, tags or group CustomData. Temporary UTF-8 credential buffers are zeroed when disposed.

Chrome's `activeTab` grants temporary access after the user invokes the extension action and is revoked after leaving the origin or closing the tab. `scripting` permits `executeScript` for that tab, and `nativeMessaging` enables the local host connection. See the [Chrome activeTab documentation](https://developer.chrome.com/docs/extensions/develop/concepts/activeTab), [scripting API](https://developer.chrome.com/docs/extensions/reference/api/scripting) and [native messaging guide](https://developer.chrome.com/docs/extensions/develop/concepts/native-messaging).

On Windows, Chrome and Edge pass the caller origin and may also pass `--parent-window=<decimal handle>` to the native host. The host validates both argument forms. Firefox passes the absolute native-manifest path and its add-on ID. Linux Chromium passes the caller origin, while Linux Firefox passes the native-manifest path and add-on ID. Unit tests exercise the Windows Chromium and cross-platform Firefox argument shapes. Mozilla's documented contracts cover [native messaging](https://developer.mozilla.org/en-US/docs/Mozilla/Add-ons/WebExtensions/Native_messaging), [background scripts](https://developer.mozilla.org/en-US/docs/Mozilla/Add-ons/WebExtensions/manifest.json/background) and [native manifest locations](https://developer.mozilla.org/en-US/docs/Mozilla/Add-ons/WebExtensions/Native_manifests).

## Field selection and fail-closed behavior

Entry discovery requires an exact canonical scheme, host and port match. Entries in the Recycle Bin, its descendants, the templates group and its descendants are excluded. If the requested origin has no matching entry, the app returns a generic denial.

The worker checks the active tab, window ID when available and exact page URL. The desktop validates the tab ID and origin before loading credentials. The storage transaction rechecks the selected entry revision and stored origin. A vault lock, stale revision, changed tab/window/URL, unverifiable browser state, invalid context, cancelled dialog, expired request or replay denies the request. The worker does not send its context response if a change is already observed, does not decode credentials after a change detected on desktop response, and checks again immediately before page-script compilation. Unexpected or late credential messages are cleared, and a disconnected native host ends the request. No persistent host permission was added.

The extension fills a single visible, enabled password input. It fills at most one username input associated with the same form. Multiple candidates and password inputs marked `autocomplete="new-password"` fail closed. Only frame 0 is targeted. Custom widgets, cross-origin frames, pages without a unique password field and pages that require automatic submission are unsupported.

## Installation

For a source checkout, run `browser/Install-BrowserNativeHost.ps1` on Windows or `browser/install-browser-native-host.sh` on Linux. For a packaged Avalonia candidate, run the matching installer script under its `browser` directory. The script installs the self-contained native host for the current user, writes Chromium `allowed_origins` manifests and a Firefox `allowed_extensions` manifest, registers each browser's native-host location and copies the shared extension to a stable per-user directory. The script does not add the extension to a browser store. In Chrome, Edge or Firefox, load the copied extension directory as an unpacked extension. The browser may need to be restarted after native-host registration.

The native host runs with the logged-in user. Native messaging and the local named pipe are not a security boundary against arbitrary software running as that same OS user. The extension's public manifest key and caller-origin argument are identifiers, not a cryptographic proof against a same-user process or a locally recreated unpacked extension. Local origin/entry confirmation, exact origin binding and current-tab checks reduce accidental or silent disclosure, but cannot protect against a user who confirms a malicious local request. Never confirm a request you did not initiate in the browser.

An approved web page receives the selected username and password and can read them. JavaScript strings in the browser cannot be reliably zeroed. SQLitePass clears its own temporary byte buffers and does not log or persist the credentials, but cannot control what the page does after filling.

## Verification

Offline extension tests:

```text
node --test browser/extension/test/*.test.js
```

Targeted .NET browser tests:

```text
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj --no-restore --verbosity minimal --filter "FullyQualifiedName~Browser"
```

The automated pipe test runs the native-host relay through the app pipe for Chromium and Firefox identities and checks the post-confirmation context challenge, origin-only forwarding and credential frame. WPF UI Verification covers single and multiple synthetic candidates, explicit selection and the second confirmation. The DOM tests cover ambiguous fields, `new-password` rejection, origin changes and no automatic submission. These tests do not establish interoperability with installed browsers. Manual checks remain open for Chrome, Edge and Firefox on Windows and Linux with both desktop clients, including extension reload, vault lock/reconnect and host/extension installation or upgrade. Record browser and OS versions, the host and extension build, observed results and failures for each run. Keep the catalog item partial until the required evidence exists.

The cross-browser worker tests run the real service-worker source in isolated Node contexts for Firefox and Chromium. They also cover Chrome exposing both namespaces, where Firefox identity must not be inferred from the presence of `browser`. The extension uses Firefox's `runtime.getBrowserInfo()` when available and defaults to Chromium for Chrome/Edge. The permanent lifecycle suite covers tab and window changes before authorization, during the context challenge, during credential decoding and before script compilation, plus closure, redirects, failed tab and active-tab queries, cancellation and native-host disconnection. The full extension suite passes **51/51**. The targeted Browser .NET tests pass **86/86** on the WPF integration candidate. These simulated API tests remain distinct from browser-session evidence.

An isolated Windows Chrome 159.0.8154.113 profile was used with a localhost-only synthetic page, temporary extension copy and synthetic vault. The observed flow showed the exact localhost origin and one entry. Cancel left both fields unchanged. After the entry choice and second local confirmation, the username and password fields were filled, the page submit counter stayed at zero, and the extension reported that the user must submit manually. After locking the vault, another request returned a generic denial and left both fields blank. Before the worker identity fix, the same Chrome environment was misidentified as Firefox and could not connect to the Chromium host. Before the native-host timeout fix, a locked desktop produced an unhandled named-pipe timeout. The current code returns a generic `desktop_unavailable` response and has a deterministic regression test.

The run used an unpacked temporary extension and staged native host. It predates the active-context worker correction and does not verify its live tab/window lifecycle. Packaged installation and upgrade checks remain pending. Edge, Firefox, Linux, stale revision, redirect and changed-tab live cases remain unverified. A later attempt to start Edge with an isolated profile and temporary extension was rejected by the local automation review before Edge started, so it produced no browser evidence. The updated Chrome observation is recorded below. Item 11 remains partial until the matrix and lifecycle criteria below are evidenced. No browser store publication is included.

## Active-tab lifecycle follow-up

On 31 December 2026 the independent `active-tab.test.mjs` probe failed four of eight cases on the `e823544` baseline. Chromium and Firefox filled the original page after the active context changed before and after the desktop context check. The initial permanent lifecycle suite reproduced **23 failures and 10 passes out of 33** cases on that worker. After the correction and added fail-closed cases, the lifecycle suite passed **39/39** and the complete Node suite passed **51/51**. The independent probe passed **8/8**. The tests use synthetic browser APIs, fields and credentials. They do not prove that the updated worker was exercised in an installed browser.

The [review of #299](audit/KEEPASS_PHASE_6_REVIEW_DOSSIER.md) repeated the same probe against both commits. On `a46d96d`, switching tabs before or after the desktop context check returned `page-changed` in both simulated browsers. No script ran and both fields stayed empty. With the original tab active, the worker filled the form once. The full 39-case suite is part of the 51 extension tests.

The worker captures tab ID, window ID when provided, exact URL and HTTP(S) origin. It checks the current active tab in the last-focused window and the original tab's `active` state and URL at each authorization boundary. Unknown state and API errors fail closed. No access is persisted in the extension manifest. Page submission remains manual. This reduces the time-of-check window, while a browser does not provide an atomic operation that checks the active tab and injects into it in one step.

The extension tests require Node.js 18 or later.

The #299 session reported Chrome 159.0.8154.113, Edge 159.0.4402.78 and Firefox 162.0.2 on Windows. The review session found the same Chrome and Edge versions. Firefox did not appear in the uninstall entries or standard paths checked. Record the version and hashes in the session that actually runs the test.

## Updated Chrome synthetic observation

On 31 December 2026 the corrected worker from candidate `e92014d2b5c8095e3b8d2e9be99651ff30c6ecd4` was exercised in an isolated Windows Chrome profile named `SQLitePass Test`. The installed executable was `C:\Program Files\Google\Chrome\Application\chrome.exe`, version `159.0.8154.113`, SHA-256 `15462C6D9BFD83F047F47944637C605A0493E0DD973007D936A36678D6C001D4`. The staged native host hash was `4C52B1D943462763CCD9BCD1F0C7D17D994F0AF825DB9E329BBBF817FD4FDD6B`. The extension tree hash was `354A45194B15194F1699CD08FA511BCC676CCAF52A5BBBA2BB842769B6CAE67B`.

The temporary extension and host used only a synthetic vault entry and a page on `http://127.0.0.1:51327`. After unlocking the vault, the user confirmed the displayed origin and entry, then approved the single fill. Chrome showed the synthetic username and password in the fields and reported that the user should submit manually. The local page counter remained `No submission`. Reloading the page cleared both fields and left the counter unchanged. An earlier locked-vault attempt returned a generic denial and left the fields blank. Chrome displayed its own save-password prompt after the successful fill, which was not accepted. The test did not use an installer-managed extension or host and does not cover install/upgrade, tab/window changes, redirect, revision changes or lock during a live WPF request. The temporary profile was left on a blank local page and the extension popup was closed. This observation is separate from the synthetic Node lifecycle tests and does not close item 11.

## Chrome Windows with the updated WPF candidate · `3224f7f`

On 1 January 2027 the user manually exercised an isolated `SQLitePass Test` profile with Chrome `159.0.8154.113`, executable `C:\Program Files\Google\Chrome\Application\chrome.exe`, SHA-256 `15462C6D9BFD83F047F47944637C605A0493E0DD973007D936A36678D6C001D4`. SQLitePass candidate `3224f7f5d798167a34f619d7454600ab2becfb5f` used WPF Release `SQLitePass.exe` SHA-256 `19FAC45FA3C3A5B2D8F01BAB1254FAF82E550FB550B6955F8F38BDDBA9C6E7`, staged host SHA-256 `35C88248553663C282103253DD954CC86AC9A3C148129013C95B394472554F9E`, extension tree SHA-256 `7C0F9C6AA131C4D56423B33167B1260097D5A71ABE63EA3C6744A6F665EE6353` and synthetic vault SHA-256 `0A72493AC52D6888E40CC4D2F66A65FC6F09572CEF4EEDB3CDAACC28C5AD413A`.

The confirmed single fill populated only the synthetic username and password. `Submit attempts` remained `0`. Cancellation left both fields blank. A request after vault lock was denied with a generic message, then a confirmed fill after unlocking/reconnection succeeded. The form remained unsubmitted. Host and extension were temporary staged/unpacked artifacts, so installer-managed installation and upgrade are still untested. The user also exercised SQLitePass “Open URL” against the local fixture. The first `/login` route returned 404. After correcting the fixture route to `/login/`, the user reports that the stored entry URL opened directly without a confirmation dialog. This observation covers the ordinary entry URL path. The current policy requires explicit confirmation when the resolved destination is an `OverrideURL`; that distinct path was not established in the live test and remains to be verified. Item 11 stays partial for the other browser/OS/install lifecycle checks.

## Synthetic installed-browser check

The automated checks exercise the extension DOM helper, native-host framing, local pipe, user confirmation contract and authenticated entry read. They do not prove that an installed browser loads the host registration and extension together. Keep the following Windows and Linux runs separate and record the actual browser and OS versions. Do not use a personal vault or account.

1. Build the candidate and install the per-user native host with `browser/Install-BrowserNativeHost.ps1` on Windows or `browser/install-browser-native-host.sh` on Linux. Load the unpacked extension from the installed per-user directory in Chrome, then repeat in Edge and Firefox. Do not publish the extension or add persistent host permissions.
2. Start a localhost-only static server from the repository root with `py -3 -m http.server 8765 --bind 127.0.0.1 --directory browser/e2e` on Windows or `python3 -m http.server 8765 --bind 127.0.0.1 --directory browser/e2e` on Linux. Open `http://127.0.0.1:8765/synthetic-login.html`. The page has one visible username and password input and prevents form submission while incrementing a local counter.
3. Create a new temporary SQLitePass vault with one synthetic entry whose URL is exactly `http://127.0.0.1:8765/`. Use a synthetic username and password. Keep the vault separate from other test or personal vaults.
4. With the local page active, invoke the extension action. Confirm SQLitePass shows the exact scheme, host and port, the synthetic entry and the expected username. Cancel once and verify neither field changes. Repeat, choose the entry and confirm, then verify only the unique visible matching fields changed and the page's submit counter remains zero.
5. Repeat with two password fields, a `new-password` field, no matching entry, a switch to a second tab or another window, closure of the original tab, a same-origin URL change, a redirected origin and an entry whose URL or revision changes while the request is pending. Each case must fail closed without modifying the page. Exercise switches on both sides of the desktop context check where observable. Record any timing that could not be confirmed as unobserved. Verify that neither page changes. Lock the vault while a confirmation is pending and verify the host stops serving the locked session.
6. Record fresh installation and upgrade separately, including the previous version and extension reload. Record host and extension build hashes, browser versions, OS, each observed assertion and any failure. Stop only the local server and remove the test vault and temporary browser profile created for the run. Remove the per-user host registration and installed copy only if they were created for this test.

The installation and upgrade tests in the Phase 6.5 catalog remain pending until an operator observes them. A local extension test or native-host unit test is not a substitute for these browser runs.

## WPF integration

The legacy WPF client now uses the same `SQLitePass.BrowserIntegration` transport as Avalonia, with its active-window owner selecting the one permitted pipe server. The server is available only while that owner's vault is unlocked, and lock awaits server cancellation before storage closes. The handler is bound to the WPF storage instance, crypto instance and session generation. It uses the authenticated candidate/revision broker, a WPF picker, and a second local confirmation. Rejected or stale credential buffers are disposed. The menu command only explains the user-started extension flow and does not trigger a fill by itself.

Automated WPF verification checks that ambiguous candidates require a selection, a single candidate is displayed as selected, and the confirmation shows the exact origin, entry title and username without password data. The pipe cancellation test verifies that stopping the server while UI authorization is pending does not return credentials. UI Verification rendered **1,860** cases in Debug and Release. The WPF direct-fill flow has not yet been observed in a live browser session. Format 2 is unchanged.

## WPF initial pipe startup · PR #303

On 1 January 2027, an authorized Chrome synthetic session reached the local page and the user confirmed the origin and single-fill prompts, but the extension reported that SQLitePass had not authorized the request or that the native host was unavailable. The running WPF process still had the pre-fix assembly loaded. A direct pipe probe timed out while the vault window was visible.

The regression verifier then created and unlocked a synthetic vault, showed a WPF `MainWindow`, and attempted to connect to the browser-fill pipe without sending any credential request. Before the fix, the test failed after five seconds with `OperationCanceledException` from `NamedPipeClientStream.ConnectAsync`. The first `Activated` event can occur before WPF sets `IsLoaded`, so desktop ownership and the pipe server were skipped. `MainWindow_Loaded` now activates ownership after load. The same test passes and confirms that the unlocked window accepts a pipe connection. The test disposes the window after the client disconnects.

This verifies WPF pipe initialization in the synthetic UI process. It does not show that the corrected assembly completed a live Chrome fill. The user-facing pipe error came from the earlier loaded binary, and no new live browser claim is made. The release-artifact verifier now expects **1,860** UI cases. Installed Chrome, Edge and Firefox lifecycle checks and install/upgrade checks remain separate evidence requirements.

## WPF login lease closure follow-up · PR #304

The WPF login dialog blocks closing while authentication is in progress. After successful authentication, the dialog transfers the storage provider, cryptographic session and file lease to its owner before setting a successful modal result. The success path now clears the busy guard at that boundary, allowing the login dialog to close while the authenticated session retains its lease. Failed or cancelled authentication still disposes resources through the existing cleanup path.

The permanent `WpfLoginLeaseVerification` creates a synthetic Format 2 vault and invokes the real WPF unlock action. Before the fix, authentication and lease transfer succeeded but the modal dialog remained open, and a duplicate session was rejected because the first lease was still held. After the fix, the dialog closes, the lease remains transferred and the duplicate session remains rejected. This verifier sends no browser request and does not establish a live direct-fill result. Format 2 and the extension permission set are unchanged.
