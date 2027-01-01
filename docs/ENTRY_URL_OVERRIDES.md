# Entry URL overrides

The entry editor in Avalonia and WPF includes **Override URL**. Leave it empty to open the entry URL. An override can use supported KeePass entry placeholders such as `{URL}`, `{URL:HOST}`, `{TITLE}`, `{USERNAME}`, `{PASSWORD}`, `{NOTES}` and `{S:Name}`. Date/time and supported text transformations use the same expansion rules as Auto-Type.

For example, `https://example.invalid/login?user={USERNAME}` opens the specified address with the entry username substituted. Values are substituted as text. Use supported text transformations when URL encoding is needed.

Opening an override asks for confirmation and displays the destination scheme and authority. The expanded URL can contain sensitive data and may be retained by the receiving application. Only absolute HTTP and HTTPS URLs without embedded credentials are opened. Unsupported templates and schemes are rejected without falling back to the original URL.

KDBX and KeePass XML preserve the override, including in history. Existing Format 2 vaults need no migration. Overrides are limited to 4,096 UTF-16 code units. Group placeholders and `{REF:...}` references resolve within the same authenticated vault snapshot as the entry. Browser executable placeholders and command execution remain unsupported.

## Global scheme overrides

In Settings, enter one `scheme = URL template` per line. For example, `custom = https://proxy.invalid/{BASE:HOST}` maps a custom URL to an HTTPS destination. `{BASE}` denotes the original URL and `{BASE:SCM}`, `{BASE:RMVSCM}`, `{BASE:HOST}`, `{BASE:PORT}`, `{BASE:PATH}`, `{BASE:QUERY}`, `{BASE:USERINFO}`, `{BASE:USERNAME}` and `{BASE:PASSWORD}` select its components. Prefix a line with `#` to disable it. Scheme matching is case-insensitive and each scheme may appear once. Bare host names use the HTTPS scheme.

An entry override takes precedence over a global scheme rule. Both use the same authenticated placeholder resolution and destination confirmation. The settings file is local and unencrypted. Do not put credentials in the rules. Use entry placeholders for sensitive values. Commands and non-HTTP destinations remain rejected.

The URL is resolved from the current authenticated entry and its current group context. The storage API checks the requested entry revision and rejects entries whose group or any ancestor is in the Recycle Bin. Invalid templates and unsupported destinations are input errors and leave the vault writable. A changed entry revision fails with a conflict instead of opening a stale destination.

The installed Chrome/Edge browser checks for direct fill are separate from opening an entry URL. They use a local test page and synthetic entries. No HTTP, HTTPS or custom-scheme URL rules are sent to a remote service by SQLitePass.

In the Windows browser session recorded in [the direct-fill evidence](BROWSER_FORM_FILL.md), the user opened the synthetic entry's ordinary stored URL on localhost. That observation did not establish that the entry had an `OverrideURL` or that its separate confirmation dialog appeared. The override confirmation remains an unverified live case.

See the [KeePass URL field documentation](https://keepass.info/help/base/autourl.html) and [placeholder reference](https://keepass.info/help/base/placeholders.html).
