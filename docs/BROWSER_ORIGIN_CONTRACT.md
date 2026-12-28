# Browser origin and authorization contract

## Separation of responsibilities

The non-secret Core broker delivered in PR #254 is an authorization decision boundary. It validates extension identity, canonical origin, tab, confirmation, request lifetime and the authenticated entry revision. It does not transport credentials.

Direct browser fill is a separate, partial integration described in [Browser form filling](BROWSER_FORM_FILL.md). It adds an MV3 extension, a native-messaging host and a local named pipe. It currently targets the primary Avalonia desktop app and Chrome/Edge. The extension's credential-bearing transport uses `BrowserDirectFillProtocol`, not the non-secret `BrowserNativeMessageProtocol`.

## Origin and policy

`BrowserOrigin` accepts absolute HTTP(S) page URLs without user information. It canonicalizes the scheme and host, converts internationalized DNS names to ASCII, omits default ports and brackets IPv6 addresses. Paths, queries and fragments are excluded from origin comparison. Trailing-dot hosts and zone identifiers are rejected.

The direct-fill UI creates a request-scoped exact-origin allowlist only after the user selects an entry and confirms the destination. Subdomains and alternate ports do not match. Templates and recycled groups are excluded.

## Non-secret Core broker (#254)

`BrowserNativeMessageProtocol` reads and writes a four-byte little-endian length followed by UTF-8 JSON. Frames are bounded to 64 KiB, JSON depth to 32, type to 64 characters and request ID to 128 characters. The version 1 envelope requires exactly `protocolVersion`, `type`, `requestId` and `payload`. Duplicate, missing and unknown properties are rejected.

Permitted message payloads are `hello`, `authorize`, `decision` and `error`. Credential-bearing message types are rejected. The `hello` fields are claims and do not authenticate a sender.

`BrowserFillAuthorizationBroker.BeginAsync` verifies the selected entry's stored URL origin, revision and active group in an authenticated read transaction. It projects only entry ID, group ID, revision and URL. It issues a local one-use ticket. `CompleteAsync` consumes the ticket even when denied, requires local confirmation and rechecks the authenticated entry and current tab context. A monotonic deadline limits lifetime, and replayed request IDs are rejected.

## Direct-fill transport

The extension requests a native-messaging connection only after the user opens its popup and starts fill. Chrome/Edge starts the native host and supplies a caller extension origin argument. On Windows it may also supply `--parent-window=<decimal handle>`. The host validates these arguments, checks the extension ID against its fixed allowlist and forwards a bounded authorization request to `SQLitePass.BrowserFill.v1`. It reduces browser URLs to canonical origins before forwarding them to the app pipe. The pipe uses current-user access and accepts one client at a time.

The app shows the canonical origin and matching entry candidates. After a selection and a separate local confirmation, it asks the extension to read the same tab again. The broker checks the tab and origin, then loads username/password with a fresh authenticated storage read that rechecks ID, revision, URL origin and active group. The result is returned as a bounded base64 JSON credential frame; base64 is encoding and does not encrypt the local transport. Buffers owned by the app and host are cleared after use. No credential frame is logged or stored.

The extension checks the tab's current URL again and calls `scripting.executeScript` for frame 0, passing the expected origin for a final in-page check. The injected routine fills one visible password input and at most one username input associated with the same form. Multiple candidates and password inputs marked `autocomplete="new-password"` fail closed. No form is submitted.

## Permissions and sender trust

The extension requests `activeTab`, `scripting` and `nativeMessaging`, without persistent host permissions. Chrome documents `activeTab` as temporary page access following an explicit user gesture. See the [Chrome activeTab guide](https://developer.chrome.com/docs/extensions/develop/concepts/activeTab), [scripting API](https://developer.chrome.com/docs/extensions/reference/api/scripting) and [native messaging guide](https://developer.chrome.com/docs/extensions/develop/concepts/native-messaging).

The extension ID and native-host caller argument are not cryptographic proof against arbitrary software running as the same OS user. The public extension key is present in the unpacked source so it can retain a deterministic ID. A local process or recreated unpacked extension can imitate that ID, and the same-user named-pipe ACL cannot distinguish it. The user must not confirm an unexpected request. This feature does not defend an already-compromised desktop account.

An approved page receives the credentials and can read them. Browser JavaScript strings cannot be reliably zeroed. SQLitePass does not control subsequent page behavior. Direct fill is intentionally not an automatic login action.

## Remaining verification

Automated tests cover origin canonicalization, minimal authenticated projections, revision changes, lock invalidation, bounded framing, native-host relay, current-tab challenge, Windows host arguments, DOM ambiguity, page-origin changes and no auto-submit. The Avalonia candidate build packages the native host, extension and install scripts.

Real Chrome/Edge end-to-end verification, extension install/upgrade behavior, the legacy WPF client, Firefox/Safari and browser-store distribution remain open. No external extension or release has been published. The direct-fill catalog entry remains partial until the browser and client gaps are closed and verified.
