# Entry URL overrides

The entry editor in Avalonia and WPF includes **Override URL**. Leave it empty to open the entry URL. An override can use supported KeePass entry placeholders such as `{URL}`, `{URL:HOST}`, `{TITLE}`, `{USERNAME}`, `{PASSWORD}`, `{NOTES}` and `{S:Name}`. Date/time and supported text transformations use the same expansion rules as Auto-Type.

For example, `https://example.invalid/login?user={USERNAME}` opens the specified address with the entry username substituted. Values are substituted as text. Use supported text transformations when URL encoding is needed.

Opening an override asks for confirmation and displays the destination scheme and authority. The expanded URL can contain sensitive data and may be retained by the receiving application. Only absolute HTTP and HTTPS URLs without embedded credentials are opened. Unsupported templates and schemes are rejected without falling back to the original URL.

KDBX and KeePass XML preserve the override, including in history. Existing Format 2 vaults need no migration. Overrides are limited to 4,096 UTF-16 code units. Group placeholders and `{REF:...}` references resolve within the same authenticated vault snapshot as the entry. Browser executable placeholders, command execution and global scheme overrides remain unsupported.

See the [KeePass URL field documentation](https://keepass.info/help/base/autourl.html) and [placeholder reference](https://keepass.info/help/base/placeholders.html).
