# Browser origin contract (prototype)

This document describes the first, non-interactive browser-integration boundary. It is a Core validation contract only; SQLitePass still has no browser extension, native-messaging host, credential injection or automatic form submission.

## Canonical origin

`BrowserOrigin` accepts a page URL only when it is an absolute `http` or `https` URL with a host and no embedded user information. The canonical value contains only:

```text
scheme://host[:non-default-port]
```

The scheme and DNS host are lower-cased, internationalized DNS names are converted to their ASCII form, default ports are omitted, and paths, queries and fragments are ignored for the origin comparison. IPv6 hosts are serialized with brackets. Hostnames with a trailing dot or zone identifier are rejected to avoid ambiguous allowlist entries.

Allowlist entries are stricter than page URLs: they must contain the origin only, with no path, query, fragment or wildcard. Matching is exact across scheme, canonical host and port; subdomains and alternate ports do not match.

## Versioned authorization decision (prototype)

`BrowserFillAuthorizationPolicy` adds a non-secret decision contract for a future fill request. Protocol version `1` requires all of the following before it returns `Authorized`:

- the exact browser/extension identity is present in the configured allowlist;
- the request uses a positive tab id and an allowlisted canonical origin;
- the request timestamp is UTC, not in the future and no older than 30 seconds by default (the policy permits a deliberate window from 1 to 120 seconds);
- the current tab id and current page origin are re-read and match the request;
- the user has explicitly confirmed the operation.

The result contains only an allow/deny flag and a reason. The policy never opens a vault, resolves an entry, reads a secret or returns credential data. Its exact extension and origin allowlists are immutable snapshots. This is a decision boundary, not a transport protocol: no extension, native-messaging host, permission request or browser connection is included yet.

## Native-messaging framing (design boundary)

`BrowserNativeMessageProtocol` now defines the transport prerequisite without implementing a browser connector. Each frame has a four-byte little-endian unsigned length followed by one UTF-8 JSON object. The body is bounded to 64 KiB, JSON nesting to 32 levels, `type` to 64 characters and `requestId` to 128 characters. Truncated, zero-length, oversized, invalid-UTF-8, invalid-JSON and unsupported-version frames fail closed.

Version `1` permits only the non-secret message types `hello`, `authorize` and `error`. Every envelope has `protocolVersion`, `type`, `requestId` and an object `payload`; each type has a bounded allowlist of non-secret fields (`browser`/`extensionId`, tab/origin request data, or error code/message), and the protocol rejects a future `fill`/`credentials` type. The codec clears temporary frame buffers and never logs or reads vault data. Payloads are intentionally non-secret: this contract does not define a credential-bearing envelope, a native host, an extension, browser permissions or a listener.

Before a future connector can be added, its packaging must bind the exact extension identity to this versioned framing, request temporary page access, require the existing explicit confirmation, re-read the same tab and canonical origin immediately before filling, and undergo a separate credential-delivery threat review. The protocol tests prove framing and rejection behavior only; they do not prove browser interoperability or authorize a fill.

## Deliberate non-goals

- No browser permissions are requested or persisted.
- No extension protocol or native-messaging process is implemented.
- No local HTTP, WebSocket or other listener is opened.
- No vault entry, secret, placeholder or Auto-Type sequence is read by this contract.
- No credential is sent to a page and no form is submitted.

The next design gate is the versioned extension/native-messaging transport with an exact extension allowlist, temporary user-granted page access, an explicit SQLitePass confirmation and a same-tab/same-origin re-check immediately before any future fill operation. The origin match and this non-secret decision contract are not authentication of a page; they do not authorize filling until the transport, permissions and credential-delivery threat review are complete.
