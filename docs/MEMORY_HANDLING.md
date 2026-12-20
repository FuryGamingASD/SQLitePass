# Memory Handling

## Overview

SQLitePass is designed to minimize the lifetime of sensitive information in memory wherever practical.

Because SQLitePass is implemented using .NET and Avalonia, memory protection must balance:

- Security
- Functionality
- Reliability
- Performance

The application therefore adopts a defense-in-depth strategy that combines:

- Key disposal
- Buffer wiping
- Session locking
- UI cleanup
- Clipboard expiration
- Context invalidation

while acknowledging the limitations of managed runtimes.

---

# Design Goals

SQLitePass memory handling is intended to:

✅ Reduce accident retention of secrets

✅ Minimize lifetime of decrypted credentials

✅ Reduce exposure during normal operation

✅ Remove sensitive data when sessions end

✅ Limit credential visibility after lock events

SQLitePass does not attempt to:

❌ Guarantee complete elimination of secrets from RAM

❌ Defeat administrative memory acquisition

❌ Defeat kernel-level malware

❌ Defeat operating-system compromise

---

# Memory Threat Model

Memory protections primarily target:

- Accidental disclosure
- Stale UI content
- Clipboard persistence
- Crash recovery artifacts
- Long-lived decrypted objects
- User workstation lock scenarios

The architecture assumes the operating system itself remains trusted.

---

# Encryption Key Lifecycle

## Key Creation

Vault encryption keys are derived from:

- Master Password
- Optional Key File

using Argon2id.

The derived key is never stored on disk.

---

## Key Usage

The derived key exists only for the duration of the authenticated vault session.

During use, the key is stored in managed memory as a byte array.

The key remains available only while required for:

- Vault read operations
- Vault write operations
- Backup validation
- Recovery validation
- Rekey operations

---

## Key Disposal

When a vault session ends or the cryptographic engine is disposed:

```text
CryptographicOperations.ZeroMemory()
```

is applied to the internal encryption key buffer before release.

This attempts to overwrite key material before the associated object becomes eligible for garbage collection.

---

# Master Credential Handling

## Password Entry

Master passwords are entered through protected password controls.

The application attempts to keep passwords out of standard text input controls whenever possible.

---

## Password Reveal

When the user explicitly requests password visibility:

- the password becomes visible inside a standard UI text control,
- user convenience is prioritized,
- memory exposure temporarily increases.

Password reveal is therefore a convenience feature and should be used only when necessary.

---

## Key Files

When key files are used:

- the file is read only when required,
- its contents participate in key derivation,
- temporary buffers are cleared after processing where possible.

---

# Entry Data Lifecycle

## Decryption

Vault entries are decrypted only after:

1. Authentication succeeds
2. Vault integrity validation succeeds
3. Session validation succeeds

Decryption occurs in memory immediately before use.

---

## Sensitive Fields

Sensitive entry fields include:

- Title
- Username
- Password
- URL
- Notes
- Auto-Type sequences
- Custom field values
- History snapshots

These values are decrypted for use and are cleared from active models when those models are released or the session is locked. Managed strings and copies held by the runtime may persist until garbage collection; this does not guarantee that plaintext exists only while actively required.

In the Avalonia desktop app, the shield in the entry preview estimates the selected entry's password quality on request. The preview retains the score until selection changes or the page reloads. Ordinary grid reads compute password presence and the lengths used by the page budget without creating password or Auto-Type sequence strings. The authenticated record is still decrypted temporarily. Escaped and Unicode values can require a temporary character buffer, which is cleared. Explicit password sorting uses plaintext strings in the Core while sorting. The Core drops those values before returning grid rows. Copying or revealing a password loads the required data on demand. [Hardening roadmap](audit/KEEPASS_GAP_ROADMAP.md)

Page cursors carry the boundary entry ID, snapshot and query stamps, and navigation flags. The Core reads the boundary sort value inside the authenticated transaction for the next page. Sorting by password or another sensitive field can expose its value in memory during that operation.

Copying the username reads that field from the selected revision. Copying the password, revealing the selected password and estimating its quality each read the password from the selected revision. These reads authenticate the vault and zero the decrypted record buffer. The requested string may remain in managed memory until garbage collection.

Revealing the password column reads only the passwords of entries displayed on the current page in one authenticated transaction. An outdated snapshot or entry revision leaves the entire column masked, including on the first page. The preview remains capped at 512 UTF-16 code units per entry. Each requested password can exist as a temporary managed string before that cap is applied.

When the Avalonia page is replaced or the vault locks, old grid rows clear their title, username, URL, note-preview and revealed-password references. This drops SQLitePass-owned references; immutable strings already observed by the runtime are not zeroed in place.

The Avalonia editor and read-only viewer initially materialize credentials and custom fields. Opening the Attachments or History tab materializes that collection from the same authenticated revision. The decoded collection stays in the draft until close or lock. The vault format encrypts an entry as one record, so each projection still decrypts that record into a temporary buffer and clears it after parsing.

KDBX 3 and 4 import is read-only with respect to the source file. The importer decrypts the KDBX payload and parses its XML into managed entry, group, history and attachment objects before creating a new SQLitePass vault. KDBX 3 compressed binary attachments share a 128 MiB post-decompression budget. The import plan owns these objects until it is disposed; its cleanup clears owned attachment/key buffers and releases secret-bearing model fields on cancellation, rejection or completion. .NET strings created by XML parsing, KDBX library internals, and Argon2/cipher provider state without a public clear API cannot be reliably zeroed in place. Import writes to a temporary staging vault and publishes the destination only after the new database is complete; cancellation or a failed write removes the staging data and leaves no partial destination.

The source master password is an immutable managed string passed through the credential dialog and asynchronous KDBX reader to key derivation. The UI releases its references in `finally`, and the KDBX key owners clear their byte buffers, but the source password string and any copies made by the runtime or crypto library cannot be overwritten by SQLitePass.

When the editor closes, its text controls clear credentials, custom fields and the Auto-Type sequence, and the owning operation disposes the draft. A headless integration test checks these controls after a successful save closes the editor. Editable values necessarily remain present while the editor is open.

The TOTP and HOTP settings dialogs mask the seed and pasted `otpauth://` URI by default, clear those inputs and the preview when they close, and transfer accepted KeePass custom fields to the editor draft. A URI input is also cleared after successful import. Cancelling, invalid configuration and vault lock clear any pending accepted fields. URI parsing validates a temporary protected entry and zeroes decoded secret bytes. HOTP preview generation uses a temporary entry and does not update the saved counter. The live TOTP display holds the loaded custom-field projection for the lifetime of the dialog, refreshes the code and countdown, and clears that projection on close. The editor draft retains the configured seed until it is saved or disposed. These controls drop references to managed strings but cannot zero the strings in place.

HOTP generation must increment the counter without losing concurrent edits. Vault Format 2 encrypts each entry as one authenticated record, so the counter transaction decrypts the complete entry, changes the counter and rewrites that record under an expected-revision check. The loaded password, attachments and history are cleared after the transaction. This preserves existing entry data and prevents a stale counter update, although those values are present in managed memory during the operation. HOTP code strings are immutable managed strings and their references are released after display or clipboard handling.

Saving an existing entry rereads its authenticated revision to compare changes, fill unvisited collections and, when needed, append a complete history snapshot. The draft keeps no second serialized original while the editor is open. The save path can temporarily materialize both versions and their details. Closing or locking before Save disposes the draft without a save-time read. Cancellation during save preparation clears any original model already reloaded.

---

## Entry Cleanup

SQLitePass actively clears entry data through dedicated cleanup routines.

Cleanup attempts to remove:

- Passwords
- Usernames
- URLs
- Notes
- Tags
- Auto-Type sequences
- Custom-field values
- Historical snapshots

before the entry leaves active use.

---

# Attachment Memory Handling

## Attachment Loading

Encrypted attachments are decrypted only when loaded.

Attachment contents exist in memory as byte arrays.

---

## Buffer Sanitization

Before attachment data is released:

```text
CryptographicOperations.ZeroMemory()
```

is applied directly to the attachment buffer.

This is one of the strongest memory protections available within managed .NET applications because byte arrays can be overwritten in place.

---

## Attachment Limits

To reduce excessive memory pressure:

- individual attachments are limited to 20 MB,
- oversized attachments are rejected.

This improves both performance and memory safety.

---

# History Handling

SQLitePass supports entry history.

Historical revisions may contain:

- Usernames
- Passwords
- URLs
- Notes

When historical records are released, stored plaintext values are overwritten with empty content before disposal.

History retention is intentionally limited to reduce long-term memory growth.

---

# User Interface Memory Protection

## Sensitive Dialog Cleanup

When sensitive windows close or the vault is locked:

- Password fields and other sensitive text controls are cleared
- The vault view and entry lists are cleared
- Dialogs are closed

The app removes visible credential data as part of lock and dialog cleanup.

---

## Undo History Removal

Sensitive Avalonia text fields have undo disabled.

This prevents previously visible secrets from remaining available through user-interface undo operations.

---

## Draft Removal

Vault locks also remove:

- Active drafts
- Entry editing content
- Pending authentication data

This reduces accidental exposure after unlock interruptions.

---

# Session Lock Handling

## Desktop Session Lock

When desktop locking is enabled, Win+L on Windows and supported logind or Xfce Screensaver events on Linux trigger the vault lock workflow.

Actions include:

- Password field clearing
- Dialog termination
- Session invalidation
- Active operation cancellation

---

## Credential Generation Tracking

Authentication-sensitive operations maintain an internal generation counter.

Whenever a security-sensitive lock event occurs:

- existing generations become invalid,
- pending operations are rejected.

This prevents stale authenticated actions from continuing after a lock event.

---

# Clipboard Handling

## Centralized Clipboard Service

Sensitive clipboard operations are processed through a dedicated coordinator.

Features include:

- Ownership tracking
- Automatic expiration
- Retry logic
- Centralized management

---

## Clipboard Ownership Validation

Clipboard clearing occurs only if SQLitePass still owns the clipboard contents.

This avoids deleting unrelated user clipboard data copied after the original credential.

---

## Automatic Cleanup

Clipboard contents expire automatically after a configurable interval.

Supported values:

| Setting | Range |
|----------|---------|
| Clipboard Timeout | 3-300 seconds |

Default:

```text
12 seconds
```

---

## Clipboard History Controls

Where supported by Windows, SQLitePass requests exclusion from:

- Clipboard History
- Cloud Clipboard Synchronization

On Windows build 26300, copies fail closed whenever roaming is enabled, Windows reports Clipboard History enabled, or its state cannot be queried. The application can proceed only when both settings are confirmed disabled, and still requests per-item exclusion from history and roaming. This follows synthetic paired-device tests where privacy-marked fixtures reached the other PC even though the roaming API reported disabled. Linux X11 copies carry a password-manager hint, but clipboard history tools decide whether to honor it. Copying is blocked when the X11 `CLIPBOARD_MANAGER` owner or the tested Xfce Clipman D-Bus service is active, and when a configured session bus cannot be queried. Unknown managers and a manager starting after the check remain outside this detection.

Clipboard calls pass an immutable managed string through the asynchronous operation. Windows transfers a separate buffer to OS ownership; the X11 adapter retains a `DataTransfer` during its clipboard lease. SQLitePass can clear only the copy it still owns. The runtime, clipboard manager, history service and other consumers may retain additional copies.

The vault-copy caller and clipboard coordinator now drop their local string references in `finally` after processing. The Windows adapter zeroes its temporary native-format byte array after transfer; X11 must keep its `DataTransfer` available while SQLitePass owns the selection. These steps reduce application-held references but do not erase immutable strings or copies already held by the OS.

Clipboard lifetime review covers selected-username and selected-password copies, revealed-password column values, generated passwords, clipboard coordinator callbacks, Windows native formats and the X11 `DataTransfer` lease. SQLitePass can release its references after the clipboard call and clear its own clipboard entry while it still owns the selection. The managed source strings cannot be overwritten. Windows clipboard internals, clipboard history/sync, X11 managers, observing applications and later paste targets can retain copies; SQLitePass cannot inspect or erase those external copies. The application blocks credential copies whenever roaming is enabled, and on Windows build 26300 while clipboard history is enabled or cannot be checked. On X11 it blocks when the tested clipboard manager is detected. Unknown managers and the time-of-check race remain residual limits.

TOTP copying uses the same clipboard ownership checks and chooses a clearing timeout no later than the code's next expiry. The interval is based on the UTC timestamp used to generate the code, including its fractional-second position. The clipboard backend and receiving applications can retain the code outside SQLitePass control.

---

# Auto-Type Memory Considerations

Auto-Type requires temporary access to:

- Usernames
- Passwords
- Custom fields

Candidate matching authenticates the vault and reads the title, URL, eligibility and identity from each inspected record. It returns the title, ID and revision for confirmation. The confirmed read checks that revision and loads the fields supported by the Auto-Type sequence, including custom fields. Attachments and entry history are outside that read. Decryption still produces a temporary record buffer, which is zeroed after reading.

Parsed Auto-Type steps release their text references after validation or execution, including cancellation and failure. `{TIMEOTP}` is generated when execution reaches that step so earlier Auto-Type delays do not consume its validity window. Parsing avoids duplicating literal text fragments, and validation does not retain the parsed steps. These are reference releases, not in-place zeroization of immutable .NET strings.

SQLitePass attempts to:

- minimize retention,
- validate the destination window before and after input events,
- cancel execution when the target changes or when the vault window is minimized.

Credentials are not permanently cached by the Auto-Type subsystem.
On Windows, `SendInput` uses the global keyboard stream, so a target change can race with an input event. Linux Auto-Type uses X11 and requires a trusted local X display. Verify the destination before approving Auto-Type.

---

# Search and Paging

SQLitePass loads entry data on demand.

The user interface avoids retaining the entire vault in memory simultaneously.

Benefits include:

- reduced memory consumption
- shorter secret lifetime
- reduced attack surface
- better performance on large vaults

Large collections such as:

- Attachments
- History
- Custom fields

are loaded when required rather than continuously.

---

# Memory Cleanup During Errors

If cryptographic errors occur:

- temporary plaintext buffers are cleared,
- failed operations are aborted,
- invalid content is discarded.

Sensitive data is not intentionally retained after cryptographic failures.

---

# Managed Runtime Limitations

## Immutable Strings

SQLitePass runs on .NET.

Many sensitive values are represented using:

```text
System.String
```

String objects are immutable.

Consequently:

- their contents cannot be overwritten directly,
- zeroization is not possible,
- garbage collection timing cannot be controlled.

Replacing a string with an empty value removes the reference but cannot guarantee immediate erasure of previous memory contents.

---

## Garbage Collection

The .NET garbage collector ultimately controls:

- object lifetime,
- memory reuse,
- physical reclamation.

SQLitePass cannot guarantee when released objects are removed from memory.

---

## Operating-System Caches

The operating system may maintain these data.

- input buffers
- display buffers
- clipboard buffers
- memory pages

outside of SQLitePass control.

These behaviors are governed by the operating system.

---

# Threats Mitigated

SQLitePass memory protections help reduce exposure from:

- Walk-up workstation access
- Forgotten unlocked sessions
- Clipboard persistence
- Dialog remnants
- Stale edit windows
- Long-lived attachment buffers
- User-interface history retention

---

# Threats Not Mitigated

SQLitePass memory protections do not defend against:

- Administrative access
- Kernel-level malware
- Memory dumping tools
- Debugger attachment
- Physical RAM acquisition
- Hypervisor inspection
- Compromised operating systems
- Hardware keyloggers

Additional endpoint security controls are required for those threats.

---

# Security Recommendations

For high-value environments:

## Recommended

- Enable Auto-Lock
- Enable automatic locking on desktop lock
- Use a Key File
- Avoid unnecessary password reveal
- Use screen capture protection
- Keep clipboard timeout short
- Lock the vault when not actively used

## Strongly Recommended

- Full-disk encryption
- Endpoint protection and credential isolation where available
- Endpoint application control
- Regular backup verification

---

# Conclusion

SQLitePass implements a layered memory-protection strategy focused on reducing the amount of time secrets remain exposed in memory and user-interface components.

While no managed desktop application can completely eliminate memory exposure, SQLitePass actively disposes cryptographic keys, sanitizes attachment buffers, clears sensitive interface elements, invalidates stale sessions and limits clipboard persistence wherever practical.

The architecture should be viewed as a defense-in-depth approach that reduces risk while acknowledging the limitations inherent to the .NET runtime and the host operating system.
