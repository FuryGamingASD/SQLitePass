# Browser origin and authorization contract

SQLitePass provides a non-secret Core authorization boundary. No browser extension, native-messaging host, credential delivery, listener or form submission is implemented. Direct browser filling remains a separate catalog item.

## Origins and policy

`BrowserOrigin` accepts absolute HTTP(S) page URLs without user information. It canonicalizes the scheme and host, converts internationalized DNS names to ASCII, omits default ports and brackets IPv6 addresses. Paths, queries and fragments are excluded from origin comparison. Trailing-dot hosts and zone identifiers are rejected.

Allowlist entries contain only an origin. Matching is exact across scheme, host and port. Subdomains and alternate ports require separate entries. The extension allowlist matches the normalized browser name and exact extension ID. The default authorization window is 30 seconds, configurable from 1 to 120 seconds.

## Control frames

`BrowserNativeMessageProtocol` reads and writes a four-byte little-endian length followed by UTF-8 JSON. Frames are bounded to 64 KiB, JSON depth to 32, type to 64 characters and request ID to 128 characters. The version 1 envelope requires exactly `protocolVersion`, `type`, `requestId` and `payload`. Duplicate, missing and unknown properties are rejected.

The permitted payloads are `hello` with `browser` and `extensionId`, `authorize` with a positive integer `tabId` and string `pageUrl`, `decision` with Boolean `authorized` and an enum `reason`, and `error` with `code` and `message`. Decision values must agree. Text fields are bounded, nonempty tokens without whitespace or control characters. Unsupported types, including credential-bearing messages, fail closed. Temporary frame buffers are cleared.

The broker accepts only a canonical origin in `authorize.pageUrl`, such as `https://example.com`. It rejects paths, queries, fragments and noncanonical spellings. The wire message cannot supply a confirmation or timestamp. The `hello` fields do not authenticate the sender.

## Local authorization

`BrowserFillAuthorizationBroker.BeginAsync` receives the extension identity from a trusted host, the selected entry ID and revision, and the active vault. It checks the policy and verifies the entry's stored URL origin, revision and active group in an authenticated read transaction. Only the ID, group ID, revision and URL are projected. It issues a local one-use ticket for confirmation. No password, username, override URL or placeholder is resolved.

`CompleteAsync` requires local confirmation and the same storage and crypto session. It consumes the ticket even when denied, rechecks the authenticated entry and asks the host for the current tab and page after that check. The policy checks the tab, origin, UTC window and confirmation. A monotonic deadline also limits the ticket lifetime. Request IDs are retained for the window to reject replay, with a maximum of 256 pending or consumed requests. Expired records are pruned on subsequent requests.

The host must call `Clear` on vault lock, switch or disconnect. This invalidates pending and in-flight decisions and releases vault references. Dispose the broker when its host shuts down. A decision is not a transferable capability and does not deliver credentials.

## Trust boundary and remaining work

The future host must authenticate the extension identity independently of message claims, obtain explicit confirmation inside SQLitePass, and read the actual current tab and origin through a trusted browser connection. Temporary page access must be user initiated. The host must bind any future credential retrieval to the same entry revision in an authenticated transaction and recheck the destination immediately before delivery. A decision cannot eliminate races between the browser, vault and eventual delivery.

An allowed origin can still host hostile content. A future connector needs a separate review of extension permissions, packaging, native-host registration, redirects, frames and credential delivery. Do not send secrets in control frames or logs, open a local HTTP/WebSocket listener, or submit forms automatically. Browser interoperability and actual filling remain unimplemented and unverified.

The [threat model](THREAT_MODEL.md#browser-form-filling-not-implemented) records the remaining trust assumptions.
