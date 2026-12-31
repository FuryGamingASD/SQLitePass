# Browser form filling

## Status and scope

The current implementation is a partial direct-fill path for the primary Avalonia desktop client and Google Chrome, Microsoft Edge and Mozilla Firefox on Windows and Linux. Firefox uses the same Manifest V3 flow with a non-persistent background script and an explicit Gecko add-on ID. The native host accepts only the packaged Chromium ID or Firefox ID with the matching browser launch-argument contract. It is separate from the non-secret Core authorization contract delivered in PR #254. Automated tests cover protocol forwarding for both browser identities, desktop picker and form behavior. Installed-browser checks remain a separate evidence item. Safari, direct fill in the legacy WPF client and browser-store publication are not included.

The flow is user-started from the extension popup. SQLitePass must have an active unlocked vault. The app displays the requested HTTP(S) origin, lets the user choose a matching active entry and asks for a second local confirmation. It does not submit the form.

## Components

- `browser/extension/manifest.json` is a Manifest V3 extension with `activeTab`, `scripting` and `nativeMessaging`. Chromium uses its service worker and Firefox uses the paired event-page background script. Both paths use the same request code. The extension has no persistent host permission and does not store credentials.
- `browser/extension/service-worker.js` binds the request to one active tab in the last-focused browser window. It compares the active-tab query with `tabs.get()` before sending authorization, before answering the desktop context challenge, after credentials return and immediately before asking the browser to compile the fill script. It injects only into the main frame.
- `SQLitePass.BrowserNativeHost` validates the exact packaged extension identity and the browser-specific process arguments, then relays bounded, length-prefixed UTF-8 frames between Chromium/Firefox and the app pipe.
- `SQLitePass.Desktop.Services.BrowserDirectFillPipeServer` accepts one current-user pipe client while an Avalonia vault is unlocked. Locking or closing the vault stops the server.
- `VaultWindow.BrowserFill.cs` selects a candidate and requires local confirmation. `BrowserFillAuthorizationBroker.CompleteAndLoadCredentialsAsync` validates the post-confirmation tab/origin and loads the selected credentials in an authenticated storage read that rechecks entry ID, revision, URL origin and active group.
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

The automated pipe test runs the native-host relay through the app pipe for Chromium and Firefox identities and checks the post-confirmation context challenge, origin-only forwarding and credential frame. The DOM tests cover ambiguous fields, `new-password` rejection, origin changes and no automatic submission. These tests do not establish interoperability with installed browsers. The manual check remains open for Chrome, Edge and Firefox on Windows and Linux with the Avalonia client, including extension reload, vault lock/reconnect and host/extension installation or upgrade. Record browser and OS versions, the host and extension build, observed results and failures for each run. Keep the catalog item partial until the required evidence exists.

The cross-browser worker tests run the real service-worker source in isolated Node contexts for Firefox and Chromium. They also cover Chrome exposing both namespaces, where Firefox identity must not be inferred from the presence of `browser`. The extension uses Firefox's `runtime.getBrowserInfo()` when available and defaults to Chromium for Chrome/Edge. The permanent lifecycle suite covers tab and window changes before authorization, during the context challenge, during credential decoding and before script compilation, plus closure, redirects, failed tab and active-tab queries, cancellation and native-host disconnection. The full extension suite passes **51/51**. The targeted Browser .NET tests pass **19/19**. These simulated API tests remain distinct from browser-session evidence.

An isolated Windows Chrome 159.0.8154.113 profile was used with a localhost-only synthetic page, temporary extension copy and synthetic vault. The observed flow showed the exact localhost origin and one entry. Cancel left both fields unchanged. After the entry choice and second local confirmation, the username and password fields were filled, the page submit counter stayed at zero, and the extension reported that the user must submit manually. After locking the vault, another request returned a generic denial and left both fields blank. Before the worker identity fix, the same Chrome environment was misidentified as Firefox and could not connect to the Chromium host. Before the native-host timeout fix, a locked desktop produced an unhandled named-pipe timeout. The current code returns a generic `desktop_unavailable` response and has a deterministic regression test.

The run used an unpacked temporary extension and staged native host. It predates the active-context worker correction and does not verify its live tab/window lifecycle. Packaged installation and upgrade checks remain pending. Edge, Firefox, Linux, stale revision, redirect and changed-tab live cases remain unverified. A later attempt to start Edge with an isolated profile and temporary extension was rejected by the local automation review before Edge started, so it produced no browser evidence. Item 11 remains partial until the matrix and lifecycle criteria below are evidenced. No browser store publication is included.

## Active-tab lifecycle follow-up

On 31 December 2026 the independent `active-tab.test.mjs` probe failed four of eight cases on the `e823544` baseline. Chromium and Firefox filled the original page after the active context changed before and after the desktop context check. The initial permanent lifecycle suite reproduced **23 failures and 10 passes out of 33** cases on that worker. After the correction and added fail-closed cases, the lifecycle suite passed **39/39** and the complete Node suite passed **51/51**. The independent probe passed **8/8**. The tests use synthetic browser APIs, fields and credentials. They do not prove that the updated worker was exercised in an installed browser.

The [review of #299](audit/KEEPASS_PHASE_6_REVIEW_DOSSIER.md) repeated the same probe against both commits. On `a46d96d`, switching tabs before or after the desktop context check returned `page-changed` in both simulated browsers. No script ran and both fields stayed empty. With the original tab active, the worker filled the form once. The full 39-case suite is part of the 51 extension tests.

The worker captures tab ID, window ID when provided, exact URL and HTTP(S) origin. It checks the current active tab in the last-focused window and the original tab's `active` state and URL at each authorization boundary. Unknown state and API errors fail closed. No access is persisted in the extension manifest. Page submission remains manual. This reduces the time-of-check window, while a browser does not provide an atomic operation that checks the active tab and injects into it in one step.

The extension tests require Node.js 18 or later.

The #299 session reported Chrome 159.0.8154.113, Edge 159.0.4402.78 and Firefox 162.0.2 on Windows. The review session found the same Chrome and Edge versions. Firefox did not appear in the uninstall entries or standard paths checked. Record the version and hashes in the session that actually runs the test.

## Synthetic installed-browser check

The automated checks exercise the extension DOM helper, native-host framing, local pipe, user confirmation contract and authenticated entry read. They do not prove that an installed browser loads the host registration and extension together. Keep the following Windows and Linux runs separate and record the actual browser and OS versions. Do not use a personal vault or account.

1. Build the candidate and install the per-user native host with `browser/Install-BrowserNativeHost.ps1` on Windows or `browser/install-browser-native-host.sh` on Linux. Load the unpacked extension from the installed per-user directory in Chrome, then repeat in Edge and Firefox. Do not publish the extension or add persistent host permissions.
2. Start a localhost-only static server from the repository root with `py -3 -m http.server 8765 --bind 127.0.0.1 --directory browser/e2e` on Windows or `python3 -m http.server 8765 --bind 127.0.0.1 --directory browser/e2e` on Linux. Open `http://127.0.0.1:8765/synthetic-login.html`. The page has one visible username and password input and prevents form submission while incrementing a local counter.
3. Create a new temporary SQLitePass vault with one synthetic entry whose URL is exactly `http://127.0.0.1:8765/`. Use a synthetic username and password. Keep the vault separate from other test or personal vaults.
4. With the local page active, invoke the extension action. Confirm SQLitePass shows the exact scheme, host and port, the synthetic entry and the expected username. Cancel once and verify neither field changes. Repeat, choose the entry and confirm, then verify only the unique visible matching fields changed and the page's submit counter remains zero.
5. Repeat with two password fields, a `new-password` field, no matching entry, a switch to a second tab or another window, closure of the original tab, a same-origin URL change, a redirected origin and an entry whose URL or revision changes while the request is pending. Each case must fail closed without modifying the page. Exercise switches on both sides of the desktop context check where observable. Record any timing that could not be confirmed as unobserved. Verify that neither page changes. Lock the vault while a confirmation is pending and verify the host stops serving the locked session.
6. Record fresh installation and upgrade separately, including the previous version and extension reload. Record host and extension build hashes, browser versions, OS, each observed assertion and any failure. Stop only the local server and remove the test vault and temporary browser profile created for the run. Remove the per-user host registration and installed copy only if they were created for this test.

The installation and upgrade tests in the Phase 6.5 catalog remain pending until an operator observes them. A local extension test or native-host unit test is not a substitute for these browser runs.

## WPF integration assessment

The WPF client can support the same protocol without a Format 2 change. `SQLitePass.UI/MainWindow.xaml.cs` already has an active-window owner (`_desktopIntegrationOwner`), authenticated `_storage` and `_crypto`, a session generation, lock cancellation and owner release points. The pipe server currently lives in `SQLitePass.Desktop/Services/BrowserDirectFillPipeServer.cs`, and the Avalonia picker and confirmation are in `VaultWindow.BrowserFill.cs` and `BrowserFillDialog.axaml`. `SQLitePass.UI` references Core but intentionally does not reference the Avalonia Desktop project.

A WPF implementation should extract the platform-neutral, current-user-only pipe relay into a small shared assembly that references Core, or move that relay into an existing platform-neutral host library. WPF should own its server only while the active vault is unlocked, stop it before `_storage.CloseAsync()` in `LockVaultAsync`, stop it from `OnClosed`, and restart it after successful `PromptUnlock`. Its handler should bind requests to `_sessionGeneration`, use the existing authenticated candidate and credential broker, show a WPF candidate picker plus a second local confirmation, and repeat the same current-tab and entry-revision checks before returning credential bytes. Tests should exercise owner handoff between WPF windows, lock during each dialog, stale session generation, cancellation and synthetic browser/native-host relay. A WPF-only transport copy would duplicate security-sensitive code and is not recommended.

No WPF direct-fill integration has been added in this batch. The remaining product decision is whether the legacy WPF client must provide browser fill alongside Avalonia. If authorized, the shared transport extraction and WPF UI belong in one cohesive follow-up batch with UI verifier and lifecycle evidence.
