# Browser form filling

## Status and scope

The current implementation is a partial direct-fill path for the primary Avalonia desktop client and Chromium-based Google Chrome and Microsoft Edge on Windows and Linux. It is separate from the non-secret Core authorization contract delivered in PR #254. Automated tests cover the protocol, desktop picker and form behavior. Installed Chrome/Edge end-to-end checks have not been run. The legacy WPF client in `SQLitePass.UI` builds via `SQLitePass.LegacyWpf.slnx`. Direct fill is integrated only in Avalonia. Firefox, Safari and browser-store publication are not included.

The flow is user-started from the extension popup. SQLitePass must have an active unlocked vault. The app displays the requested HTTP(S) origin, lets the user choose a matching active entry and asks for a second local confirmation. It does not submit the form.

## Components

- `browser/extension/manifest.json` is a Manifest V3 extension with `activeTab`, `scripting` and `nativeMessaging`. It has no persistent host permission and does not store credentials.
- `browser/extension/service-worker.js` reads the selected tab, opens native messaging, asks the browser for the same tab's URL again after the SQLitePass confirmation, and injects only into the main frame.
- `SQLitePass.BrowserNativeHost` validates the extension origin supplied by the browser and relays bounded, length-prefixed UTF-8 frames between Chrome/Edge and the app pipe.
- `SQLitePass.Desktop.Services.BrowserDirectFillPipeServer` accepts one current-user pipe client while an Avalonia vault is unlocked. Locking or closing the vault stops the server.
- `VaultWindow.BrowserFill.cs` selects a candidate and requires local confirmation. `BrowserFillAuthorizationBroker.CompleteAndLoadCredentialsAsync` validates the post-confirmation tab/origin and loads the selected credentials in an authenticated storage read that rechecks entry ID, revision, URL origin and active group.
- `EntrySerialization.BrowserCandidateOptions`, `BrowserCredentialOptions` and `BrowserGroupOptions` project only fields needed by each step. Candidate discovery does not deserialize passwords, attachments, notes, tags or group CustomData. Temporary UTF-8 credential buffers are zeroed when disposed.

Chrome's `activeTab` grants temporary access after the user invokes the extension action and is revoked after leaving the origin or closing the tab. `scripting` permits `executeScript` for that tab, and `nativeMessaging` enables the local host connection. See the [Chrome activeTab documentation](https://developer.chrome.com/docs/extensions/develop/concepts/activeTab), [scripting API](https://developer.chrome.com/docs/extensions/reference/api/scripting) and [native messaging guide](https://developer.chrome.com/docs/extensions/develop/concepts/native-messaging).

On Windows, Chromium passes the caller origin and may also pass `--parent-window=<decimal handle>` to the native host. The host validates both argument forms. Linux starts it with the caller origin. The integration test exercises the Windows argument form.

## Field selection and fail-closed behavior

Entry discovery requires an exact canonical scheme, host and port match. Entries in the Recycle Bin, its descendants, the templates group and its descendants are excluded. If the requested origin has no matching entry, the app returns a generic denial.

Before secrets are loaded, the extension and app recheck the same tab ID and origin. The storage transaction rechecks the selected entry revision and stored origin. A vault lock, stale revision, changed origin, invalid context, cancelled dialog, expired request or replay denies the request.

The extension fills a single visible, enabled password input. It fills at most one username input associated with the same form. Multiple candidates and password inputs marked `autocomplete="new-password"` fail closed. Only frame 0 is targeted. Custom widgets, cross-origin frames, pages without a unique password field and pages that require automatic submission are unsupported.

## Installation

For a source checkout, run `browser/Install-BrowserNativeHost.ps1` on Windows or `browser/install-browser-native-host.sh` on Linux. For a packaged Avalonia candidate, run the matching installer script under its `browser` directory. The script installs the self-contained native host for the current user, writes Chrome and Edge native-host registrations and copies the extension to a stable per-user directory. The script does not add the extension to a browser store. In Chrome or Edge, enable Developer mode and load the copied extension directory as an unpacked extension. The browser may need to be restarted after native-host registration.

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

The automated pipe test runs the native-host relay through the app pipe and checks the post-confirmation context challenge, origin-only forwarding and credential frame. The DOM tests cover ambiguous fields, `new-password` rejection, origin changes and no automatic submission. These tests do not establish interoperability with installed Chrome or Edge. The manual check remains open for both browsers on Windows and Linux with the Avalonia client, including extension reload, vault lock/reconnect and host/extension installation or upgrade. Record browser and OS versions, the host and extension build, observed results and failures for each run. Keep the catalog item partial until the required evidence exists.

The extension tests require Node.js 18 or later.
