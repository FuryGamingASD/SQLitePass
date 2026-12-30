# Data Protection

## Purpose

This document describes how SQLitePass protects, stores, processes and disposes of sensitive data.

The goal is to provide transparency regarding:

- Data collection
- Data processing
- Data storage
- Data protection mechanisms
- Data retention
- Privacy limitations

SQLitePass is a local-first password manager.

KeePass XML export reads database metadata only through the authenticated vault snapshot. It preserves modeled KeePass timestamps, maintenance/color policy, master-key chronology and navigation references; references to groups or entries omitted from the export are rejected before any destination file is replaced.

The application is specifically designed to minimize disclosure of credential data while maintaining usability and recoverability.

---

# Privacy Overview

SQLitePass follows several privacy principles:

## Data Minimization

SQLitePass collects only the information required to operate the vault.

The application does not require:

- User accounts
- Cloud identities
- Vendor-managed profiles
- Remote synchronization services

---

## Local Processing

All cryptographic operations occur locally.

Examples:

- Key derivation
- Encryption
- Decryption
- Password generation
- Backup validation
- Recovery validation

Credential material is never intentionally transmitted to external services.

---

## User-Controlled Storage

Users control:

- Vault location
- Backup location
- Secondary backup location
- Retention policies

SQLitePass does not automatically export vault contents to external services.

---

# Data Classification

## Highly Sensitive Data

Examples:

- Passwords
- Recovery codes
- API keys
- SSH keys
- VPN credentials
- Service account passwords

These items are encrypted before storage.

---

## Sensitive Data

Examples:

- Usernames
- URLs
- Secure notes
- Custom fields
- Entry history
- Attachments

These items are also encrypted within Vault Format 2.

---

## Operational Metadata

Examples:

- Vault identifier
- Entry identifier
- Group identifier
- Revision number
- KDF parameters
- Timestamps
- Parent relationships

This information may remain visible without unlocking the vault and is required for integrity verification, recovery and storage management.

---

# Protected Data

## Vault Entries

Protected entry data includes:

- Title
- Username
- Password
- URL
- Notes
- Auto-Type configuration
- History
- Custom fields
- Attachments

Vault Format 2 encrypts entry and group contents before storage.

---

## Custom Fields

Custom fields may contain arbitrary sensitive content.

## One-Time Passwords

Entries can use KeePass-compatible `TimeOtp-Secret`, `TimeOtp-Secret-Hex`, `TimeOtp-Secret-Base32` or `TimeOtp-Secret-Base64` custom fields. The entry editor's OTP Generator Settings dialog writes the selected secret field as protected and configures length, period and algorithm. It previews the current code and masks the seed by default. SQLitePass rejects unprotected seeds, decrypts only entry identifiers, revision and custom fields for the OTP operation, and clears the loaded entry fields after generation. RFC 6238 codes use the KeePass defaults unless `TimeOtp-Length`, `TimeOtp-Period` or `TimeOtp-Algorithm` are supplied.

Both setup dialogs accept pasted `otpauth://` URIs. The URI field is masked and cleared after import or when the dialog closes. Parsed secrets are stored as protected fields. Label and issuer metadata from the URI are not copied into the entry title or custom fields.

The **Show Time-Based OTP** action displays the live code and countdown, including when clipboard support is unavailable. Its **Copy** button and the **Copy Time-Based OTP** entry action use existing clipboard ownership and platform checks. SQLitePass schedules clearing at the earlier of the configured clipboard duration and the code's next expiry. Clipboard providers and recipient applications may retain copies outside SQLitePass control. Storing both a password and its TOTP seed in the same vault keeps data encrypted at rest but reduces the independence of the two authentication factors. Setup details and unsupported OTP functions are listed in the [TOTP guide](OTP.md).

HOTP uses one protected KeePass `HmacOtp-Secret*` field and an optional decimal `HmacOtp-Counter`. Its setup dialog masks the secret by default and previews a code without advancing the counter. Generation and counter advancement occur in one authenticated transaction that checks the selected entry revision and Recycle Bin state, writes the encrypted entry and increments its revision. HOTP copies use the configured clipboard duration because they have no time-based expiry. The SQLite vault format is unchanged.

Examples:

- PIN codes
- License keys
- MFA recovery codes
- Private references

Custom field values are encrypted within the vault and cleared when sensitive entry data is disposed.

---

## Attachments

Attachments are encrypted while stored in the vault.

Examples:

- Certificates
- Text files
- Configuration exports
- Documentation

Attachment data is decrypted only when needed and attachment buffers are explicitly overwritten when released.

---

# Cryptographic Protection

SQLitePass protects stored data using:

| Control | Purpose |
|----------|----------|
| Argon2id | Key Derivation |
| AES-256-GCM | Authenticated Encryption |
| AAD | Record Binding |
| Manifest Verification | Vault Integrity |

The implementation protects both confidentiality and integrity of stored content.

---

# Password Protection

## Master Password

The master password is never stored inside the vault.

SQLitePass stores:

- Salt
- Key derivation parameters
- Authentication artifacts

but not the plaintext password.

---

## Key Files

When configured, a key file becomes part of the credential material required to unlock the vault.

Access requires possession of both:

```text
Password
+
Key File
```

when the dual-factor mode is enabled.

---

# Clipboard Protection

Clipboard operations present a privacy risk because copied secrets temporarily leave vault protection.

SQLitePass implements several controls.

---

## Automatic Clipboard Clearing

Copied secrets automatically expire after a configurable time interval.

Default:

```text
12 seconds
```

Supported range:

```text
3 to 300 seconds
```



---

## Clipboard Ownership Tracking

Clipboard contents are cleared only if SQLitePass still owns them.

This prevents accidental deletion of unrelated user clipboard content.

---

## Clipboard History Exclusion

Where supported by Windows, SQLitePass requests exclusion from:

- Clipboard History
- Cloud Clipboard Synchronization

Credential copies are blocked whenever Windows reports clipboard roaming enabled. On Windows build 26300, copies are also blocked when Clipboard History is enabled or its state cannot be checked; if both settings are disabled, the copy is permitted with per-item exclusions requested. On Linux, the X11 adapter advertises a password-manager hint and SQLitePass blocks copies when the tested clipboard-manager signals are present. See the [platform-specific behavior and limitations](CROSS_PLATFORM.md#desktop-clipboard).

---

## Clipboard Limitations

Clipboard contents remain visible to:

- The operating system
- Privileged applications
- Malware with appropriate permissions

while present in the clipboard buffer.

Clipboard protection reduces exposure but cannot guarantee complete confidentiality.

---

# Screen Capture Protection

SQLitePass supports optional screen-capture protection on Windows.

Protected windows attempt to use:

```text
WDA_EXCLUDEFROMCAPTURE
```

with fallback to:

```text
WDA_MONITOR
```

when necessary.

---

## Scope

The protection is intended to reduce disclosure through:

- Snipping Tool
- Windows Graphics Capture
- Many screen-recording utilities
- Various conferencing platforms

on supported Windows versions.

---

## Limitations

Screen-capture protection does not protect against:

- Cameras
- Smartphones
- Memory inspection
- Kernel malware
- Administrative compromise

Protection should be considered best-effort rather than absolute.

---

# Session Protection

## Automatic Lock

SQLitePass can lock automatically after inactivity.

Supported range:

```text
0-60 minutes
```

A value of:

```text
0
```

disables inactivity locking.

---

## Desktop Session Lock

With automatic desktop locking enabled, SQLitePass locks on Windows session lock, including Win+L. On Linux the app responds to supported logind lock and suspend events and to Xfce Screensaver activation. Unlocking the desktop leaves the vault locked.

---

## Vault Lock Effects

When a vault locks, SQLitePass:

- Disposes cryptographic keys
- Closes sensitive dialogs
- Clears UI content
- Cancels Auto-Type operations
- Invalidates in-flight credential operations



---

# Memory Protection

SQLitePass attempts to reduce retention of sensitive content in memory.

Examples include:

- Encryption key disposal
- Attachment buffer wiping
- History cleanup
- Custom-field cleanup
- UI control cleanup



---

# Memory Limitations

SQLitePass is built on .NET.

Because .NET strings are immutable:

- String contents cannot be overwritten directly.
- Garbage collection timing cannot be controlled.
- Complete memory erasure cannot be guaranteed.

This limitation applies to managed desktop applications in general.

---

# Diagnostic Data

## Application Settings

SQLitePass stores local settings under:

```text
%APPDATA%\SQLitePass
```

Examples:

- Recent vault paths
- Window preferences
- Language preferences
- Backup settings

Settings are not encrypted.

---

## Logging

Diagnostic logging can be enabled for troubleshooting.

Designed behavior:

- Credentials are not logged.
- Secrets are not intentionally written to log files.
- Raw credential values are excluded.

Logs remain operational data and should still be protected appropriately.

---

# Import and Export Privacy

## Supported Imports

- KeePass KDBX 3.x, 4.0 and 4.1 into a new vault
- Unencrypted KeePass 2.x XML exports into the selected folder of an unlocked vault
- KeePass 1.x CSV (`Account`, `Login Name`, `Password`, `Web Site`, `Comments`) and the SQLitePass grouped CSV variant; headings are matched by name, comma/semicolon/tab separators are accepted, and KeePass backslash escapes are decoded
- Browser CSV
- Bitwarden JSON

CSV, JSON and KeePass XML import files can contain plaintext credentials. KeePass KDBX files are encrypted. KeePass documents its 2.x XML as a generic exchange format and notes that XML is not a specialized password database format. Use it only for migration. From File, choose **Import KeePass XML 1.x**, **Export KeePass XML 1.x**, **Import KeePass XML 2.x** or **Export KeePass XML 2.x**. The 1.x flow preserves only standard fields, group paths, UUIDs, dates, expiry and standard icons; it omits Recycle Bin contents, custom fields, attachments, tags, Auto-Type, history and custom icons. Import 2.x maps group paths, standard and custom fields, tags, standard entry icon IDs, bounded custom icons, entry dates, attachments, up to 50 history items and Auto-Type sequences and window associations. Export 2.x writes all history retained in SQLitePass, subject to the 32 MiB output limit, and includes the bounded custom-icon catalog and its group/entry references. XML 2.x preserves Recycle Bin entries and restores them inactive into the destination SQLitePass Recycle Bin; XML 1.x continues to omit Recycle Bin contents. Export writes basic group names, standard icons, expansion state and timestamps. It omits deleted-object records. Window associations are limited to 64 per entry; unsupported filters or sequences disable Auto-Type on import. XML custom icons are limited to 256 items, 512 KiB per image and 8 MiB total; imports reject duplicate/conflicting UUIDs and dangling references. XML import rejects values marked as encrypted by a KDBX inner stream because standalone XML has no key for that stream. It requires UTF-8, disables DTDs and external entities, and caps source files at 32 MiB, entries at 100,000, groups at 10,000, group depth at 63 and materialized attachments at 64 MiB total. XML export stages a private temporary file, publishes it atomically, and caps the resulting file at 32 MiB, entries at 100,000, groups at 10,000, group depth at 63, individual attachments at 20 MiB and materialized attachments at 64 MiB total. Oversized or invalid XML output is rejected without replacing the destination. KeePass XML exposes credentials in plain text, including password fields marked for in-memory protection. Keep XML files in a secure location and remove them after confirming the migration.

From the unlock screen, choose **Import KDBX** and provide the source credentials when asked. SQLitePass supports KDBX 3.x and KDBX 4.0/4.1 with a 128 MiB encrypted input limit. KDBX 3 AES-KDF is capped at 20 million rounds and its decompressed binary pool at 128 MiB. Review the preserved and unsupported data, choose a new `.kpd` destination, and then enter credentials for the new SQLitePass vault in the import dialog. A password is confirmed; a key file may also be used, including by itself. On success, SQLitePass opens the imported vault and shows the saved path. The import reads the source without changing it. Keep the source until you have verified the new vault and made a backup. Unknown CSV columns are retained as protected custom fields. [KeePass import/export documentation](https://keepass.info/help/base/importexport.html) · [Import memory handling](MEMORY_HANDLING.md) · [KeePass migration evidence](audit/KEEPASS_GAP_ROADMAP.md)

From an unlocked vault, **File → Export KeePass KDBX** writes an encrypted KDBX 4.1 copy using the historical ChaCha20/Argon2id profile. The Core export contract also accepts explicit additive profiles, including KDBX 3.1 with AES-KDF and Salsa20 protected streams, plus the supported KDBX 4.1 ciphers/KDFs; unsafe KDF ranges and incompatible format/KDF combinations are rejected before output. Choose a password, a key file, or both. Password entry is confirmed in the dialog. The export includes all current groups and entries, the Recycle Bin, entry history, attachments, tags, dates, Auto-Type sequence and custom fields available in SQLitePass. SQLitePass writes to a private temporary file and publishes it atomically. The source SQLite vault and its recovery files cannot be selected as the destination. The exporter checks encrypted vault payload sizes before loading entry data and rejects input above 128 MiB. It also rejects a conservative content estimate above 96 MiB and caps KDBX output at 128 MiB. Synthetic KDBX 3.1 and 4.1 exports are opened by the independent reader; one export was also opened with KeePass 2.62 and its password and protected custom field were recovered. Verify exports in your KeePass version before relying on them. SQLitePass and KeePass use independent implementations, so these checks do not establish compatibility with every KeePass release or every possible database.

For a repeatable boundary check, build `SQLitePass.InteropVerifier` and run `scripts/Verify-KeePassRealInterop.ps1` under Windows PowerShell 5.1 with a KeePass executable and synthetic KDBX password. The script opens the file through the installed KeePassLib and then imports it through SQLitePass Core, checking groups, protected password, attachments, history, recycle-bin entries, tags, dates and Auto-Type without emitting secret values. The local run has evidence for KeePass `2.61.1.0`; run the same harness for each additional KeePass version before treating the multi-version parity gate as complete.

New vaults start with **General** and **Recycle Bin** groups. Their names follow the selected application language, then the operating-system language when no language is selected, and fall back to English for unsupported locales.

---

## CSV Export

CSV exports contain plaintext information.

Before choosing the destination, the desktop clients offer optional **Group** and **SQLitePassCustomFields** columns. The five standard columns use the KeePass field names **Account**, **Login Name**, **Password**, **Web Site** and **Comments**. Group carries a complete group path. The custom-field column is an opt-in SQLitePass extension that stores a bounded JSON array with field names, values and protection markers. Other CSV consumers may ignore that column. The stream is UTF-8 without a BOM, comma-delimited, and quotes every field. It uses KeePass backslash escaping for embedded quotes and backslashes. KeePass 2.x can import the file through its configurable Generic CSV Importer with the documented mapping. Installed KeePass GUI checks remain pending. See the [CSV export guide](CSV_EXPORT.md) for the synthetic verification procedure.

Exported data includes:

- Titles
- Usernames
- Passwords
- URLs
- Notes
- Custom fields, only when the SQLitePass extension column is explicitly enabled



---

## Export Limitations

CSV exports do not preserve:

- Attachments
- History
- Custom fields when the SQLitePass extension column is disabled
- Full vault integrity protections

CSV exports should be used for migration purposes only.

---

# Backup Privacy

Backups contain encrypted vault data and remain protected by the same cryptographic controls as the active vault.

However:

- Historical backups remain accessible if corresponding credentials remain known.
- Older backups may preserve older data.
- Retention policies remain the responsibility of the user or organization.

---

# End User Responsibilities

Users should:

✅ Choose strong master passwords

✅ Use key files when appropriate

✅ Enable automatic locking

✅ Enable screen-capture protection

✅ Store backups securely

✅ Verify recovery procedures

✅ Protect export files

---

# Organizational Responsibilities

Organizations should additionally:

✅ Use BitLocker

✅ Protect backup repositories

✅ Control administrator access

✅ Maintain endpoint protection

✅ Periodically test recovery

✅ Define backup retention policies

✅ Protect key files separately from vault files

---

# Regulatory Considerations

SQLitePass is a local software application and does not itself determine regulatory compliance.

Organizations remain responsible for evaluating requirements under:

- GDPR
- NIS2
- ISO/IEC 27001
- SOC-related controls
- Internal security policies

Privacy and compliance outcomes depend on deployment practices, endpoint security and operational controls.

---

# What SQLitePass Protects

SQLitePass is designed to protect against:

- Vault theft
- Backup theft
- Offline analysis
- Database tampering
- Credential disclosure from storage
- Clipboard persistence
- Accidental screen capture
- Common recovery failures

---

# What SQLitePass Does Not Protect Against

SQLitePass is not designed to protect against:

- Administrative compromise
- Privileged malware
- Memory-dump acquisition
- Kernel-level compromise
- Hardware keyloggers
- Physical observation
- Compromised operating systems

Additional endpoint and organizational controls are required for those threats.

---

# Implementation References

The design and limitations described here are summarized in the project's [cryptography](CRYPTOGRAPHY.md), [security architecture](SECURITY_ARCHITECTURE.md), [memory handling](MEMORY_HANDLING.md), [backup and recovery](BACKUP_AND_RECOVERY.md), and [threat model](THREAT_MODEL.md) documents. Those summaries are not independent attestations; consult the current source and the release-specific verification report for implementation status.

---

# Conclusion

SQLitePass implements a defense-in-depth data protection strategy based on:

- Modern authenticated cryptography
- Local-first processing
- Controlled clipboard handling
- Screen-capture protection
- Session hardening
- Verified backups
- Recovery validation

The application minimizes unnecessary exposure of sensitive information while remaining transparent about the limitations imposed by local operating systems, managed runtimes and endpoint security conditions.
