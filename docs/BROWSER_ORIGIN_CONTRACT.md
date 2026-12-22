# Browser origin contract (prototype)

This document describes the first, non-interactive browser-integration boundary. It is a Core validation contract only; SQLitePass still has no browser extension, native-messaging host, credential injection or automatic form submission.

## Canonical origin

`BrowserOrigin` accepts a page URL only when it is an absolute `http` or `https` URL with a host and no embedded user information. The canonical value contains only:

```text
scheme://host[:non-default-port]
```

The scheme and DNS host are lower-cased, internationalized DNS names are converted to their ASCII form, default ports are omitted, and paths, queries and fragments are ignored for the origin comparison. IPv6 hosts are serialized with brackets. Hostnames with a trailing dot or zone identifier are rejected to avoid ambiguous allowlist entries.

Allowlist entries are stricter than page URLs: they must contain the origin only, with no path, query, fragment or wildcard. Matching is exact across scheme, canonical host and port; subdomains and alternate ports do not match.

## Deliberate non-goals

- No browser permissions are requested or persisted.
- No extension protocol or native-messaging process is implemented.
- No local HTTP, WebSocket or other listener is opened.
- No vault entry, secret, placeholder or Auto-Type sequence is read by this contract.
- No credential is sent to a page and no form is submitted.

The next design gate is the versioned extension/native-messaging protocol with an exact extension allowlist, temporary user-granted page access, an explicit SQLitePass confirmation and a same-tab/same-origin re-check immediately before any future fill operation. The origin match alone is not authentication of a page and does not authorize filling.
