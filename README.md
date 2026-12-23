# SQLitePass

SQLitePass is a local password manager for Windows x64 and Linux x64 built with .NET 10, Avalonia and SQLite.

**23 December 2026 — KeePass XML standard-field protection markers.** XML import/export now preserves per-entry `ProtectInMemory` markers for Title, UserName, Password, URL and Notes, while the global XML `MemoryProtection` block follows the optional vault metadata. Missing per-entry markers keep the legacy default (Password only); SQLitePass vault encryption remains independent. The full Debug suite passes **582/582 tests** and no SQLite Format 2 migration is required. [Data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale)

**23 December 2026 — KeePass-shaped XPath advanced search.** WPF and Avalonia advanced search now supports bounded XPath 1.0 expressions over a synthetic KeePass XML context for the current entry and direct group. External resolvers and `kp:*` extensions are disabled; projected passwords, custom fields, attachments and history are cleared before results leave the authenticated read transaction. The full Debug suite passes **581/581 tests** and no SQLite Format 2 migration is required. [Usage and limits](docs/ADVANCED_SEARCH.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-1--modello-di-dominio-e-produttività)

**23 December 2026 — Persistent advanced-search profiles.** WPF and Avalonia can now save, load and delete bounded named search profiles from the filter toolbar. Profiles include search text/options, tag, expiry and sorting, remain in local application settings rather than the vault, and are validated before persistence. The full Debug suite passes **578/578 tests**; no SQLite Format 2 migration is required. [Usage and limits](docs/ADVANCED_SEARCH.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-1--modello-di-dominio-e-produttività)

**23 December 2026 — KDBX database provenance.** KDBX `Generator`, `MasterKeyChanged` and `MasterKeyChangeRec` now survive the optional Format 2 metadata and KDBX 3/4 import/export. The KeePass `-1` change-count sentinel is preserved; values below it and oversized generator names are rejected before authenticated writes. No schema migration or UI change is required; release verification remains **577/577 tests**. [Data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale)

**23 December 2026 — KDBX group dates.** Staged KDBX import now preserves group creation and modification dates for newly created SQLitePass groups while leaving dates on existing destination groups unchanged. No schema migration or UI change is required; release verification remains **577/577 tests**. [Data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale)

**23 December 2026 — KDBX standard-field protection markers.** KDBX import/export now preserves the per-field `Protected` marker for Title, UserName, Password, URL and Notes in an optional encrypted Format 2 payload field. Older vaults keep the legacy export default when the field is absent; SQLitePass encrypts all native vault fields independently. Release verification remains **577/577 tests**. [Data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale)

**23 December 2026 — KDBX MemoryProtection defaults.** The five KeePass global `MemoryProtection` defaults now survive the optional Format 2 metadata and KDBX 3/4 import/export. Invalid flag combinations are rejected before authenticated writes; no schema migration or UI change is required. Release verification remains **577/577 tests**. [Data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale)

**23 December 2026 — KDBX entry usage dates.** `UsageCount` and `LocationChangedAt` now survive the optional encrypted SQLite payload and KDBX import/export. Negative counters are rejected; SQLitePass does not increment imported values implicitly. No schema migration or UI change is required, and release verification remains **577/577 tests**. [Data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale)

**23 December 2026 — KDBX attachment protection flags.** KDBX 4 import/export now preserves each attachment's `IsProtected` binary-pool flag in the optional encrypted SQLite payload, including separate handling for identical bytes with different flags. Binary-specific dates remain outside the model; the native SQLite vault remains encrypted independently. Release verification remains **577/577 tests**. [Data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale)

**23 December 2026 — External vault change detection.** WPF and Avalonia now monitor the active SQLite vault plus its WAL/SHM artifacts and compare an authenticated snapshot stamp after debounced file notifications. When another session changes the vault, the client offers an explicit reload; declining does not overwrite or merge anything, and existing revision checks remain active. No SQLite Format 2 migration is required. Release verification covers **575 tests**. [External vault changes](docs/EXTERNAL_VAULT_CHANGES.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**SQLitePass 1.3.0** adds KeePass KDBX 4 import, optional machine policy and authenticated updates. Install 1.3.0 manually to establish trust in the publisher key for future updates. [Latest stable downloads](https://github.com/FuryGamingASD/SQLitePass/releases/latest) · [First installation and updates](docs/UPDATE_SIGNING.md#transition-for-existing-installations) · [Release notes](RELEASE_NOTES.md#sqlitepass-130)

**23 December 2026 — KeePass Auto-Type `{CMD}`.** Auto-Type now supports a bounded direct-process subset: absolute executables must be present in the local settings allowlist, the UI asks for explicit confirmation, execution uses `M=C` without a shell, and `O`, `W` and `WS` are bounded and validated. `M=S`, `V`, documents, relative paths and unallowlisted files are rejected; output and process lifetime are limited and the target is rechecked before and after the command. Release verification covers **574 tests**; no SQLite Format 2 migration is required. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html)

**23 December 2026 — KeePass Auto-Type `{PASSWORD_ENC}`.** Auto-Type now defers password encryption to a Windows UI adapter that produces KeePass-compatible current-user DPAPI/Base64 output using the documented domain-separation tag. The encrypted value is transient, never persisted or replaced by plaintext; non-Windows systems and unavailable adapters fail closed. Release verification covers **571 tests**; no SQLite Format 2 migration is required. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html)

**22 December 2026 — Browser-fill authorization boundary (Core prototype).** SQLitePass now verifies the non-secret preconditions for a future browser fill: exact extension and origin allowlists, protocol version, positive and unchanged tab id, short UTC TTL, current-page origin recheck and explicit user confirmation. The policy returns only an authorization reason; it does not connect to a browser, request permissions, open a listener, read a vault entry or deliver credentials. The Release suite passes **536 tests**. [Browser origin and authorization limits](docs/BROWSER_ORIGIN_CONTRACT.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — Advanced batch entry properties.** WPF and Avalonia batch editing now includes URL overrides, standard KeePass icon indices (0–68), two-channel Auto-Type, KeePass modifier syntax and the `~` Enter alias. Each property has an explicit apply control so mixed values remain untouched when not selected. The Core validates icon and URL limits before mutation; changed entries retain history snapshots and the existing revision-checked atomic SQLite save. Release verification passes **537 tests**. No SQLite Format 2 migration is required. [Batch editing usage and limits](docs/BATCH_ENTRY_OPERATIONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — Custom icon preservation boundary.** SQLitePass now preserves KeePass custom icon UUIDs and bounded image bytes in encrypted metadata and KDBX import/export. References are validated against the catalog, image counts and sizes are bounded, temporary buffers are cleared, and credential rotation re-encrypts the catalog. Assignment controls, safe UI preview/rendering and XML custom-icon exchange remain open follow-up work. Release verification covers **538 tests**; existing SQLite Format 2 vaults require no migration. [Custom icon limits](docs/CUSTOM_ICONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — Custom icon desktop UI.** WPF and Avalonia now expose bounded custom-icon selectors for entries and groups and render valid catalog images in the tree/grid with a neutral synthetic-icon fallback for invalid or oversized image data. Existing Format 2 vaults require no migration; XML custom-icon exchange and selective catalog maintenance remain open. Release verification covers **543 tests**. [Custom icon limits](docs/CUSTOM_ICONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — Custom icon catalog maintenance.** The Core now provides an authenticated, non-destructive inventory with group/entry reference counts, explicit removal of selected unreferenced UUIDs and age-based pruning. Referenced icons are never removed; icons without a modification timestamp are retained by the age policy. Cleanup is atomic, clears temporary icon and entry buffers, requires no SQLite Format 2 migration and is not yet exposed as a destructive desktop command. Release verification covers **544 tests**. [Custom icon limits](docs/CUSTOM_ICONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — KeePass XML custom-icon exchange.** KeePass 2.x XML import/export now transfers the bounded custom-icon catalog and preserves group, entry and history references. Imports merge the catalog atomically, accept exact UUID/data collisions and reject conflicting UUID reuse, dangling references, duplicate UUIDs and oversized images. XML remains plaintext; KeePass 1.x XML intentionally continues to omit custom icons. Release verification covers **547 tests** and existing SQLite Format 2 vaults require no migration. [Custom icon limits](docs/CUSTOM_ICONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — Custom-icon desktop maintenance.** WPF and Avalonia now provide an authenticated inventory and an explicitly confirmed cleanup workflow. Only unreferenced icons can be selected; age-based pruning retains referenced, recent and undated icons, and every write creates a `pre-custom-icon-maintenance-*` recovery copy. The workflow is atomic, clears temporary buffers and requires no SQLite Format 2 migration. Release verification covers **548 tests**; the UI verifier rendered **1,440** synthetic cases without opening an interactive client window. [Custom icon limits](docs/CUSTOM_ICONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — Group batch properties.** WPF and Avalonia now let users select non-system groups and explicitly apply standard icon indices, custom icons, default Auto-Type sequences, inherited Auto-Type/search rules and group notes in one revision-checked atomic save. Unchecked properties remain unchanged; invalid indices, oversized sequences and notes are rejected before mutation. Release verification covers **550 tests**; the WPF verifier rendered **1,500** synthetic cases. [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — Auto-Type window-association editing.** Window-association dialogs in WPF and Avalonia now validate both bounded window filters and each draft sequence before accepting changes. Validation runs against a draft association list without replacing the stored list, and invalid syntax remains an input error. Release verification covers **552 tests**; the WPF verifier rendered **1,560** synthetic cases. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — KeePass Auto-Type comment placeholder.** The deterministic `{C:Comment}` placeholder is now removed during Auto-Type compilation in sequences, window filters and supported templates. Unterminated comment placeholders are rejected before execution; no clipboard, process or additional secret access is introduced. Release verification covers **554 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass Auto-Type reference](https://keepass.info/help/base/placeholders.html)

**22 December 2026 — KeePass Auto-Type environment placeholders.** Auto-Type now expands `{APPDIR}`, `{ENV_DIRSEP}` and `{ENV_PROGRAMFILES_X86}` from bounded local process/platform context, with a `ProgramFiles` fallback when the x86-specific variable is unavailable. These placeholders do not read vault data or launch processes. Release verification covers **555 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html)

**22 December 2026 — KeePass Auto-Type database placeholders.** Auto-Type now expands `{DB_PATH}`, `{DB_DIR}`, `{DB_NAME}`, `{DB_BASENAME}` and `{DB_EXT}` from the authenticated vault-read context. The path is transient and never serialized into the vault; missing context produces empty text and the compiler never opens files. Release verification covers **556 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html)

**22 December 2026 — KeePass Auto-Type `{NEWPASSWORD}`.** Auto-Type can generate a password once per sequence from the configured new-entry profile, a named local profile, a derived profile (`~`) or a bounded KeePass pattern (`#` with optional `R=1`). Repeated placeholders reuse the same value; generation stays in memory and does not change the vault. Release verification covers **559 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html)

**23 December 2026 — KeePass Auto-Type `{PICKCHARS}`.** Auto-Type now supports standard and custom source fields, bounded character counts, `ID` reuse, `Hide`, and combo-box conversion with `Conv=D`, `Conv-Offset` and `Conv-Fmt`. Both desktop clients show an explicit picker, clear temporary selection buffers and require the same target window/process after the dialog closes. Release verification covers **563 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html)

**23 December 2026 — KeePass Auto-Type `{PICKFIELD}`.** Auto-Type now lets the user choose a standard or custom field and inserts its value at the selected step. The picker receives only non-secret field labels/IDs, validates the selection in Core, clears the transient step and requires the same target window/process after the dialog closes. Release verification covers **566 tests**; no SQLite Format 2 migration is required. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html)

**23 December 2026 — KeePass Auto-Type clipboard placeholders.** Auto-Type now supports `{CLIPBOARD}` and `{CLIPBOARD-SET:/Text/}` in sequences. Clipboard reads are deferred until execution, writes use each desktop client's existing timed-clear policy, and clipboard text is never persisted in the vault or typed for a set operation. Release verification covers **568 tests**; no SQLite Format 2 migration is required. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html)

**22 December 2026 — KeePass Auto-Type `{CLEARFIELD}`.** SQLitePass now accepts the command and clears the focused single-line edit control through Ctrl+A followed by Backspace, matching KeePass's documented behavior. Malformed commands and modifier combinations are rejected before input. The SQLite vault format and existing literal behavior remain unchanged; Release verification is covered by **494 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass Auto-Type reference](https://keepass.info/help/base/autotype.html)

**22 December 2026 — KeePass Auto-Type `{VKEY X [F]}`.** Sequences can send bounded virtual-key codes with extended/non-extended hints and explicit key-down/key-up pairs. Modifier virtual keys are rejected in favor of KeePass modifier syntax, and held keys must be balanced and released on cancellation where supported. Release verification is covered by **497 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass Auto-Type reference](https://keepass.info/help/base/autotype.html)

**22 December 2026 — KeePass Auto-Type `{APPACTIVATE WindowTitle}`.** On Windows, sequences can activate an exact case-insensitive window title and continue with refreshed focus and process checks. Titles are bounded and the command never launches a process or shell command. Release verification is covered by **499 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass Auto-Type reference](https://keepass.info/help/base/autotype.html)

**22 December 2026 — KeePass Auto-Type `{BEEP X Y}`.** On Windows, sequences can emit a bounded frequency/duration beep; malformed and cumulative over-duration requests are rejected, and unsupported adapters refuse the command. Release verification is covered by **501 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass Auto-Type reference](https://keepass.info/help/base/autotype.html)

**22 December 2026 — External entry-field drag-and-drop.** Drag title, user name, URL or notes from the WPF or Avalonia entry grid into another application. Password drag requires an explicit temporary reveal, and masked passwords are never placed in the payload. Existing drag-to-group moves continue to work, no vault schema changes are required, and the receiving application may retain the plain-text payload. [External field drag limits](docs/EXTERNAL_FIELD_DRAG.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — Vault printing.** File → Print report now offers the entire database, the current group with subgroups or selected entries, with table or detailed layout and selectable fields. Passwords are omitted by default; selecting them requires a clear-text warning and confirmation. WPF uses the native print dialog, while Avalonia uses a read-only preview and the operating-system spooler through a private temporary text file. [Print report limits](docs/PRINT_REPORTS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md)

**22 December 2026 — TXT/HTML report export.** File → Export report writes the same authenticated report as TXT or HTML, using the selected scope, fields and layout with atomic private temporary files. Passwords remain opt-in with the same clear-text warning. [Print and report limits](docs/PRINT_REPORTS.md)

**22 December 2026 — KeePass 1.x XML import.** WPF and Avalonia can import the unencrypted KeePass 1.x XML exchange format into the selected folder. The bounded reader maps standard fields, group paths, UUIDs, dates, expiry and standard entry icons, rejects non-UTF-8 input, DTDs, malformed UUIDs and excessive structure, and keeps the existing SQLite vault format unchanged. Custom fields, attachments, Auto-Type and history are not represented by this format. Release verification covers **509 tests**. [KeePass import/export documentation](https://keepass.info/help/base/importexport.html) · [Import and export privacy](docs/DATA_PROTECTION.md#import-and-export-privacy)

**22 December 2026 — KeePass 1.x XML export.** WPF and Avalonia can export active entries to the legacy unencrypted KeePass 1.x XML exchange format. The exporter preserves standard fields, group paths, UUIDs, dates, expiry and standard icons, omits the Recycle Bin and KeePass 2.x-only data, validates XML-safe input, and writes through a bounded private atomic temporary file. Release verification covers **512 tests**. [KeePass 1.x XML limits](docs/KEEPASS_XML1.md) · [KeePass import/export documentation](https://keepass.info/help/base/importexport.html)

**22 December 2026 — Keyboard focus for search.** Press `Ctrl+F` in an unlocked WPF or Avalonia vault to focus the entry search box and select its current text. The shortcut is window-local, does not execute a query or expose protected values, and preserves the existing search scope and SQLite vault contract. [Keyboard navigation and accessibility](docs/KEYBOARD_ACCESSIBILITY.md)

**22 December 2026 — Workspace accessibility names.** The Avalonia search box, filter actions and sortable entry-column headers now expose localized accessible names; the search action reflects whether the active view or Recycle Bin is selected. No vault, search or keyboard contract changes. [Keyboard navigation and accessibility](docs/KEYBOARD_ACCESSIBILITY.md)

**22 December 2026 — WPF workspace accessibility names.** WPF entry-grid column headers now expose their localized visible content to automation peers, matching the existing Avalonia workspace names. No vault, search, keyboard or data contract changes. [Keyboard navigation and accessibility](docs/KEYBOARD_ACCESSIBILITY.md)

- **Windows x64.** Use `SQLitePass-win-Setup.exe` to install or upgrade SQLitePass. The installer is unsigned and Windows may display a publisher or reputation prompt. `SQLitePass-win-Portable.zip` is available for portable use.
- **Linux x64.** Download `SQLitePass.AppImage`, make it executable with `chmod u+x SQLitePass.AppImage` and launch it with `./SQLitePass.AppImage`. Launch and in-place updates were verified with FUSE. Keep the AppImage in a user-writable directory to apply in-place updates.
- **Upgrading or moving a vault.** Keep an independent backup, close the app before copying the vault and use the existing password and key file. Both platforms use the same Vault Format 2. Keep the vault on a local filesystem with SQLite locking support.
- **Moving data to or from KeePass.** Import KDBX 3.x, 4.0 or 4.1 into a new SQLitePass vault, including empty groups and databases with no active entries, import KeePass 1.x or 2.x XML into an unlocked vault, export active entries as KeePass 1.x or 2.x XML, or export an encrypted KDBX 4.1 copy. Group notes are kept where the source and destination flows support them. XML files are unencrypted and limited to 32 MiB. XML import and export omit Recycle Bin contents. Keep XML files in a secure location and remove them after migration. KDBX import and export can use a password, a key file, or both. Verify exported databases in KeePass before relying on them. [Data protection and transfer limits](docs/DATA_PROTECTION.md#import-and-export-privacy) · [group notes](docs/GROUP_NOTES.md) · [KeePass import/export documentation](https://keepass.info/help/base/importexport.html) · [KeePass parity checklist and development roadmap](docs/audit/KEEPASS_PARITY.md)
- **One-time passwords.** Configure KeePass-compatible protected `TimeOtp-*` and `HmacOtp-Secret*` fields with setup dialogs and previews. TOTP dialogs warn that codes depend on the device UTC clock and automatic time synchronization; SQLitePass does not contact an external time service. Paste an `otpauth://` URI or choose an image to import TOTP or HOTP settings. SQLitePass decodes the selected image locally and does not send it to a service or save it in the vault. The image must contain one readable QR code and meet documented size limits. Show or copy TOTP with timed clipboard clearing, or use `{TIMEOTP}` in Auto-Type. HOTP advances its counter atomically and supports show, copy and `{HMACOTP}` Auto-Type. [OTP setup and limitations](docs/OTP.md)

## KeePass compatibility

SQLitePass supports per-entry and global scheme URL overrides with KeePass-style placeholders, group context and field references for HTTP and HTTPS destinations. The destination is confirmed before opening. KDBX and XML preserve entry overrides. Command execution and browser executable placeholders remain open. [URL override guide](docs/ENTRY_URL_OVERRIDES.md)

KDBX and KeePass XML exports preserve inherited Auto-Type behavior for existing entries with different syntax settings. Legacy literal keys are escaped in an entry override when needed. [Group Auto-Type defaults](docs/GROUP_AUTOTYPE_DEFAULTS.md)

The 22 December 2026 audit tracks 48 built-in KeePass 2.x capabilities. SQLitePass has 15 complete, 25 partial and 7 missing items, with one third-party plugin ecosystem item outside the measurable scope. These counts are checklist units and represent no weighted parity score. The current [feature catalog](docs/audit/KEEPASS_FEATURE_CATALOG.md) and [development roadmap](docs/audit/KEEPASS_PARITY.md) describe the evidence and gaps.

## Recent development progress

**23 December 2026 — KeePass entry colors.** `ForegroundColor` and `BackgroundColor` now survive the encrypted SQLite payload and KDBX import/export. Values are bounded to empty or `#RRGGBB`; malformed source data is rejected before storage, with no schema migration or UI change. The full suite remains **577/577 tests**. [Data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale).

**23 December 2026 — KeePass Auto-Type environment placeholders.** Added `{ENV_APPDATA}`, `{ENV_LOCALAPPDATA}`, `{ENV_PROGRAMFILES}`, `{ENV_USERPROFILE}` and `{ENV_WINDIR}`. Values come from bounded local context only; missing values become empty text, no vault data is read and no process is launched. The full suite passes **576/576 tests**. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**23 December 2026 — KeePass data contract matrix.** The `PwEntry`/`PwGroup`/metadata-to-KDBX mapping is now explicit, including supported fields, bounded behavior, unknown KeePass properties and controlled-loss report codes. The generated KDBX 3.1 fixture now exercises metadata, custom icons, group rules, tags, Auto-Type, an attachment and history; the independent KeePass 2.62 KDBX 4.0 fixture remains conservative until it can be regenerated with KeePass. The full suite remains **575/575 tests**. [Data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-0--inventario-e-contratti-dati).

**21 December 2026 — KeePass Auto-Type Enter alias.** An independent per-entry option interprets `~` as Enter and `{~}` as a literal tilde. KeePass imports enable the option. Existing SQLitePass entries retain their original behavior, and KDBX/XML entry exports escape legacy literal tildes. Both Release builds passed without warnings, all **485 tests passed**, and the UI verifier rendered **1,380 layout cases**. Format 2 vaults require no migration. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass reference](https://keepass.info/help/base/autotype.html).

**21 December 2026 — KeePass Auto-Type modifiers.** Enable Shift, Ctrl and Alt syntax per entry, including combinations and groups. KeePass imports enable the option. Existing SQLitePass entries retain their literal behavior until enabled. Entry sequences exported to KDBX or XML escape legacy literal modifiers. Both Release builds passed without warnings, all **482 tests passed**, and the UI verifier rendered **1,380 layout cases**. Native Windows and XWayland verification covers modifier chords. Format 2 vaults require no migration. [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass reference](https://keepass.info/help/base/autotype.html).

**21 December 2026 — KeePass Auto-Type timing.** Auto-Type sequences now support {DELAY=X} to set the interval between subsequent key presses, alongside the existing {DELAY X} one-time wait. The setting applies across following text and special-key tokens and can be changed later in the sequence. A per-key limit and a 30-second additional delay budget bound saved sequences. The default 10 ms interval and Format 2 vault data remain unchanged. Both Release solution builds passed without warnings or errors, all **477 tests passed**, and the UI verifier rendered **1,380 layout cases**. The native Windows and XWayland verifier exercised the new command. [Auto-Type timing and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass Auto-Type reference](https://keepass.info/help/base/autotype.html).

**21 December 2026 — KeePass Auto-Type special keys.** Auto-Type sequences now accept KeePass navigation, editing, function and numeric-keypad key codes with aliases and case-insensitive names. Key codes can repeat with bounded counts, and `{+}`, `{%}`, `{^}`, `{~}`, `{(}`, `{)}`, `{[}`, `{]}`, `{{}` and `{}}` insert escaped special characters. The change keeps SQLitePass's existing literal `~` behavior for saved sequences and does not change Format 2 vaults. Shared and legacy WPF Release builds passed without warnings, all **475 tests passed**, and WPF rendered **1,380 layout cases**. Native verification checks a separate target process on Windows and X11 in CI. Standalone modifier syntax and advanced Auto-Type commands remain open. [Supported Auto-Type keys and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass Auto-Type reference](https://keepass.info/help/base/autotype.html).

**21 December 2026 — Linux KeePass two-channel Auto-Type.** SQLitePass now supports TCATO on Linux X11 and XWayland. Auto-Type requires the `CLIPBOARD` selection to start empty and no clipboard manager to be detected. It adds the KDE sensitive-data hint, checks selection ownership and the in-process transfer identity, and clears the temporary selection only while the lease remains valid. An unavailable or occupied clipboard uses normal typing. X11 cannot atomically compare-and-set selection ownership, so a concurrent update during the initial check and assignment can race with the transfer. Native Wayland clipboard support remains open. [TCATO implementation and limits](docs/AUTOTYPE_ASSOCIATIONS.md#offuscamento-auto-type-a-due-canali) · [KeePass technical description](https://keepass.info/help/v2/autotype_obfuscation.html).

**21 December 2026 — KeePass two-channel Auto-Type obfuscation.** Added KeePass `DataTransferObfuscation` to entry editing, encrypted SQLite payloads and KDBX/XML round-trips. On Windows, Auto-Type splits safe text between clipboard paste and simulated keys, clears each transient clipboard fragment and restores the previous text only while SQLitePass still owns its clipboard lease. Unsupported formats or a lease change detected before paste use the standard keystroke path. A lease change during paste stops the remaining sequence. The Windows clipboard data includes privacy flags for history, cloud upload and monitoring. Existing Format 2 vaults remain compatible without migration. Both Release solutions built without warnings or errors, all **472 tests passed**, and WPF rendered **1,380 layout cases**. Native clipboard execution across KeePass versions and broader Linux verification remain open before parity can be marked complete. [TCATO implementation and limits](docs/AUTOTYPE_ASSOCIATIONS.md#offuscamento-auto-type-a-due-canali) · [KeePass technical description](https://keepass.info/help/v2/autotype_obfuscation.html).

**21 December 2026 — KeePass Auto-Type field references.** Auto-Type sequences and target-window filters now support `{REF:<WantedField>@<SearchIn>:<Text>}` across entries. References resolve standard fields, while `O` can locate an entry through custom-field names or values but cannot return a custom field. Lookup uses KeePass-style simple search and a stable SQLite first-match order. The selected entry, its group context and the confirmed sequence are prepared from one authenticated SQLite snapshot, with temporary records cleared afterward. Cycles, missing matches and malformed references stop preparation before keystrokes are sent. Existing vaults need no schema migration. Shared and legacy WPF Release builds passed without warnings or errors, all **467 tests passed**, and WPF rendered **1,380 layout cases**. [Auto-Type references and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass field references](https://keepass.info/help/base/fieldrefs.html).

**21 December 2026 — KeePass Auto-Type text transformations.** Auto-Type sequences and window-match text now support environment variables, `{T-CONV}` conversions for case, Base64, hexadecimal, URI escaping/unescaping and raw text, plus `{T-REPLACE-RX}`. Nested parameters are compiled, regex replacement is limited to 100 ms, and expanded text remains capped at 4,096 UTF-16 code units. Undefined environment variables stay unchanged. Existing SQLite vaults need no migration. Shared and legacy WPF Release builds passed without warnings or errors, all **463 tests passed**, and WPF rendered **1,380 layout cases**. [Auto-Type limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholders](https://keepass.info/help/base/placeholders.html).

**21 December 2026 — KeePass Auto-Type placeholders in window filters.** Auto-Type expands supported entry, group, URL, UUID, date/time and `{S:Name}` placeholders in entry titles, URLs and target-window filters. Global matching loads password, notes and custom-field values only when a filter needs them, within the authenticated read transaction, and clears the temporary entry after matching. Expanded filters remain bounded to 4,096 UTF-16 code units. No vault schema migration is required. Shared and legacy WPF Release builds passed without warnings or errors, all **461 tests passed**, and WPF rendered **1,380 layout cases**. [Auto-Type filters and data-handling limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass Auto-Type](https://keepass.info/help/base/autotype.html).

**21 December 2026 — KeePass date and time Auto-Type placeholders.** Auto-Type supports the seven local-time and seven UTC placeholders `{DT_SIMPLE}`, `{DT_YEAR}`, `{DT_MONTH}`, `{DT_DAY}`, `{DT_HOUR}`, `{DT_MINUTE}`, `{DT_SECOND}` and their `{DT_UTC_...}` equivalents. All date and time components use invariant formatting and one timestamp snapshot per sequence. Existing vaults and the SQLite format remain unchanged. Shared and legacy WPF Release builds passed without warnings or errors, all **459 tests passed**, and WPF rendered **1,380 layout cases**. [Supported Auto-Type placeholders](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html).

**21 December 2026 — Auto-Type URL and UUID placeholders.** Auto-Type supports KeePass `{UUID}` and `{URL:...}` components for scheme-free URL, scheme, host, port, path, query, user information, username and password. UUID output uses KeePass's 32-character uppercase hex encoding of the identifier bytes. URL component values follow KeePass's .NET URI behavior. These tokens use the already loaded entry and do not change the vault format. Shared and legacy WPF Release builds passed without warnings or errors, all **458 tests passed**, and WPF rendered **1,380 layout cases**. [Supported Auto-Type placeholders and privacy limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html).

**21 December 2026 — Auto-Type group placeholders.** Auto-Type supports KeePass `{GROUP}` and `{GROUP_PATH}` alongside `{GROUP_NOTES}`. The group name, path and notes load with the confirmed entry from one authenticated SQLite snapshot. Group paths use KeePass's period separator and omit the database root for entries in child groups. Entries stored directly in the root group use its name. The execution context clears its references after use. The expanded-text limit remains 4,096 UTF-16 code units, and existing SQLite vaults need no schema migration. Shared and legacy WPF Release builds passed without warnings or errors, all **456 tests passed**, and WPF rendered **1,380 layout cases**. [Auto-Type limits and supported group placeholders](docs/AUTOTYPE_ASSOCIATIONS.md) · [KeePass placeholder reference](https://keepass.info/help/base/placeholders.html) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**21 December 2026 — Group notes.** WPF and Avalonia can edit notes on groups, stored in the existing authenticated encrypted group payload with no SQLite schema migration. Notes round-trip through KDBX and KeePass XML where group paths are imported or exported. Advanced search can explicitly match the direct parent group's notes, and Auto-Type supports KeePass `{GROUP_NOTES}` using group notes read with the confirmed entry from one SQLite snapshot. Search is opt-in. Expanded Auto-Type text remains limited to 4,096 UTF-16 code units, while stored group notes are limited to 1,048,576. XML imports preserve destination notes on matching groups and warn when source root notes cannot be applied to an existing vault. Shared and legacy WPF Release builds passed without warnings or errors, all **454 tests passed**, and WPF rendered **1,380 layout cases**. CI completed and found 110 coverage reports, with the known Coverlet Cobertura diagnostic for U+0001. [Group notes and exchange limits](docs/GROUP_NOTES.md) · [advanced search](docs/ADVANCED_SEARCH.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**21 December 2026 — Database name and description.** WPF and Avalonia can edit the database name and description in the vault-defaults dialog. The name appears in the window title while unlocked and is stored in the readable SQLite metadata header. Descriptions remain encrypted, both values survive credential rekey, and existing vaults open without a schema migration. KDBX import into a new vault and KDBX export preserve the name and description. KeePass XML export includes database name, description and default username. XML import into an existing vault continues to merge entries without replacing destination metadata. The WPF unlock path now reloads the description as well as the name and default username. Release and legacy WPF builds passed without warnings or errors, the full suite passed **448/448 tests**, and WPF rendered **1,380 layout cases**. Coverlet emitted its known U+0001 Cobertura diagnostic, while CI completed and found 110 reports. [Vault settings and limits](docs/VAULT_DEFAULTS.md) · [KeePass database settings](https://keepass.info/help/v2/dbsettings.html) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**21 December 2026 — Existing-vault KDF reconfiguration.** Credential rotation in WPF and Avalonia can now change Argon2id iterations, memory and parallelism on an existing vault. The selected values are used to derive the replacement key while the existing atomic SQLite rekey re-encrypts entries, groups and the authenticated metadata. A pre-rekey recovery copy keeps the prior credentials and KDF. No schema migration is required. Tests change parameters, verify stored metadata and secret data, reopen the vault with the replacement credential, and check that locking closes the KDF dialog and clears the replacement secret. Release and legacy WPF builds passed without warnings or errors, all **444 tests passed**, and WPF rendered **1,380 synthetic layout cases**. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. Other KeePass KDF algorithms remain unsupported. [Key derivation settings and limits](docs/KEY_DERIVATION.md) · [KeePass database security settings](https://keepass.info/help/v2/dbsettings.html).

**21 December 2026 — Argon2id key derivation settings.** WPF and Avalonia now allow new SQLitePass vaults to configure Argon2id iterations, memory and parallelism. A local calibration measures one iteration and estimates an iteration count for a target derivation time, with an explicit notice when SQLitePass’s 20-iteration limit keeps the estimate below the target. Avalonia KDBX imports use the selected settings for the destination vault. At this stage, existing vaults kept their current parameters. Rekey support for existing vaults is now available in the entry above. Other KeePass KDF algorithms remain open. Release and legacy WPF builds passed without warnings or errors, all **442 tests passed**, and WPF rendered **1,380 synthetic layout cases**. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. [Key derivation settings and limits](docs/KEY_DERIVATION.md) · [KeePass database security settings](https://keepass.info/help/v2/dbsettings.html).

**21 December 2026 — History maintenance by age.** WPF and Avalonia can remove history revisions older than a chosen age from every entry, including recycle-bin entries and templates. The operation scans in pages, updates only changed entries with a new revision, and commits all changes atomically after creating a recovery copy. Cancelling or encountering invalid data rolls the transaction back. Existing vaults need no schema migration. Earlier backup copies may still contain removed revisions, and the per-entry size limit continues to use SQLitePass serialization rather than KeePass’s in-memory measurement. Release and legacy WPF builds passed without warnings or errors, all **437 tests passed**, and WPF rendered **1,320 synthetic layout cases**. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. [History retention and maintenance](docs/ENTRY_HISTORY_RETENTION.md) · [KeePass history](https://keepass.info/help/v2/entry.html).

**21 December 2026 — Selective history deletion.** WPF and Avalonia can remove one selected revision from an entry’s history after confirmation, while retaining the other revisions. Removed history values are cleared in memory, and the change is saved with the entry’s existing revision check. Cancelling the entry edit also cancels the deletion. The test reopens the vault to verify the selected revision was removed while retained history and a new edit snapshot remain. Release and legacy WPF builds passed without warnings or errors, all **433 tests passed**, and WPF rendered **1,260 synthetic layout cases**. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. Backup files may still contain removed revisions. [History retention and deletion limits](docs/ENTRY_HISTORY_RETENTION.md) · [KeePass history](https://keepass.info/help/v2/entry.html).

**21 December 2026 — History retention.** WPF and Avalonia can configure per-entry history limits with KeePass-compatible defaults of 10 revisions and 6 MiB, or disable either limit. Each entry save prunes the oldest snapshots in the same revision-checked SQLite transaction. Size is measured from the exact UTF-8 JSON serialization of each SQLitePass history object, including its complete snapshot. KDBX/XML exports preserve the configured values and no longer truncate exports at 50 history items, while existing import limits remain. Format 2 metadata stays canonical for existing vaults. Format 1 migration keeps the prior 50-item history without imposing a size limit. Release and legacy WPF builds passed without warnings or errors, all **432 tests passed**, and WPF rendered **1,200 synthetic layout cases**. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. [History retention behavior and limits](docs/ENTRY_HISTORY_RETENTION.md) · [vault defaults](docs/VAULT_DEFAULTS.md) · [KeePass history](https://keepass.info/help/v2/entry.html).

**21 December 2026 — Batch expiration.** WPF and Avalonia can apply one expiration date to selected entries or clear expiration in the same batch editor. Setting an expiration requires a date. Only changed entries receive history snapshots, and the existing revision-checked atomic SQLite save is retained. Existing vaults need no schema migration. The Release and legacy WPF builds passed without warnings or errors, all **426 tests passed**, and WPF rendered **1,200 synthetic layout cases**, including the batch editor. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. [Batch editing usage and limits](docs/BATCH_ENTRY_OPERATIONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md).

**21 December 2026 — Batch editing of custom fields.** WPF and Avalonia can now add or replace one custom field by exact key across the selected entries, or remove that field from the selection. Replacing a value preserves each entry’s existing protection setting, while a newly created field is protected by default. Duplicate matching keys in any selected entry reject the operation before changes are applied. Changed entries include the prior custom field in their history snapshot, and the existing revision-checked atomic SQLite save is retained. Existing vaults need no schema migration. Release and legacy WPF builds passed without warnings or errors, and all **425 tests passed**. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. [Usage and limits](docs/BATCH_ENTRY_OPERATIONS.md) · [KeePass parity roadmap](docs/audit/KEEPASS_PARITY.md).

**21 December 2026 — Empty KDBX groups.** KDBX imports now preserve the full active folder tree, including nested groups with no entries. A KeePass database containing groups but no active entries can create a new encrypted SQLitePass vault. Group creation, entries and supported group rules and Auto-Type defaults are staged in the same SQLite transaction before atomic publication. Existing SQLite vaults are unchanged and need no migration. Release and legacy WPF builds passed without warnings or errors, all **421 tests passed**, and WPF rendered **1,140 synthetic layout cases**. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. [KDBX import and remaining limits](docs/audit/KEEPASS_PARITY.md) · [KeePass import/export](https://keepass.info/help/base/importexport.html).

**21 December 2026 — Empty KeePass XML groups.** KeePass 2.x XML import now carries the group tree independently of its entries, so empty top-level and nested groups are retained, including in files with no entries. Imported paths are merged with matching destination folders, existing group defaults are preserved, and supported default Auto-Type and tri-state rules are saved for new groups. WPF and Avalonia allow a group-only import and show the group count before saving. Group creation and entry import share one SQLite transaction, with no vault schema migration. Release and legacy WPF builds passed without warnings or errors, all **420 tests passed**, and WPF rendered **1,140 synthetic layout cases**. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. [KeePass import/export and remaining limits](docs/audit/KEEPASS_PARITY.md) · [KeePass XML import/export](https://keepass.info/help/base/importexport.html).

**21 December 2026 — Vault and root-group defaults.** WPF and Avalonia now configure the default username for new entries, the root group's Auto-Type sequence, and inherited Auto-Type/search rules in one vault-defaults dialog. The settings are saved in one revision-checked SQLite transaction, so a stale root cannot leave only the username changed. The username remains encrypted in authenticated metadata and root settings remain in the encrypted group payload. Older vaults need no schema migration. Release build passed with zero warnings and errors, all **419 tests passed**, and WPF rendered **1,140 synthetic layout cases** including the updated dialog. Coverlet reported a U+0001 Cobertura diagnostic, and CI still produced 110 coverage reports. [Vault defaults and limits](docs/VAULT_DEFAULTS.md) · [group rules](docs/GROUP_AUTOTYPE_DEFAULTS.md) · [KeePass database settings](https://keepass.info/help/v2/dbsettings.html).

**21 December 2026 — Inherited group behavior rules.** WPF and Avalonia now configure KeePass tri-state group rules for Auto-Type and searching. Auto-Type blocks group-disabled entries during candidate selection and verifies the rule again before sending input. Searches respect inherited `EnableSearching`, with an advanced-search option to ignore group rules. KDBX preserves root and materialized group rules, and KeePass XML reads and writes subgroup rules. XML imports into an existing vault warn when explicit source-root rules cannot be applied without affecting old entries. New booleans are omitted from encrypted SQLite payloads when inherited, so existing vaults need no migration. Release build passed with zero warnings and errors, and **417 tests passed**. Legacy WPF build, in-memory layout checks, vulnerability scan and release-artifact verification passed. Coverlet still reports the U+0001 Cobertura diagnostic. The local installer smoke test stopped before touching the existing installation because its safety check found a prior SQLitePass install. [Group rules and limits](docs/GROUP_AUTOTYPE_DEFAULTS.md) · [advanced search](docs/ADVANCED_SEARCH.md) · [KeePass Auto-Type](https://keepass.info/help/base/autotype.html) · [KeePass search](https://keepass.info/help/base/search.html).

**21 December 2026 — Group-level Auto-Type defaults.** WPF and Avalonia can configure a default Auto-Type sequence per group. Entries with an empty sequence inherit the nearest value from their group hierarchy, and new entries start in this inherited state. Window associations and explicit entry sequences retain precedence. SQLite stores the optional group field inside its encrypted authenticated payload and omits it when unset, so existing vaults need no migration. KDBX import/export and KeePass XML exchange preserve supported group defaults, with empty source groups still outside the import model. `scripts/Invoke-Ci.ps1` passed with a Release build free of warnings and errors and **415 tests passed**. Coverlet still reports the U+0001 Cobertura diagnostic, while CI completes and finds 110 reports. [Usage and import limits](docs/GROUP_AUTOTYPE_DEFAULTS.md) · [KeePass Auto-Type documentation](https://keepass.info/help/base/autotype.html) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**21 December 2026 — Per-vault default username.** WPF and Avalonia let you set the username that starts in new entry drafts. Existing entries are unchanged. SQLitePass stores the value encrypted in the authenticated metadata and re-encrypts it during master-credential rotation. KDBX import and export preserve the KeePass database default username. Older vaults read as an empty setting and need no migration. Release build and the complete test suite passed with zero warnings and errors and **412 tests passed**. Coverlet still reports the U+0001 Cobertura diagnostic, while the CI script completes and finds 110 reports. [Usage and limits](docs/VAULT_DEFAULTS.md) · [KeePass entry documentation](https://keepass.info/help/v2/entry.html) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**21 December 2026 — Selection across result pages.** Avalonia now keeps explicitly selected entries while you navigate between pages of the same query. The selected count remains visible, and **Clear selection** removes the full selection. Changing the query clears it. If the authenticated vault snapshot changes, selections off the visible page are dropped and visible rows are refreshed to their current revisions. Batch edits and organizational actions continue to validate expected revisions and commit atomically. WPF shows the full result list without pagination. Release build and the complete test suite passed with zero warnings and errors and **409 tests passed**. Coverlet still reports the U+0001 Cobertura diagnostic, while the CI script completes and finds 110 reports. Existing vaults need no schema migration. [Usage and limits](docs/BATCH_ENTRY_OPERATIONS.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**21 December 2026 — Batch editing of selected entries.** WPF and Avalonia can apply a shared title, username, password, URL, notes, tags or Auto-Type setting to selected entries in the current result set. Each field has an explicit apply control. A checked blank value clears that field, while unchecked fields preserve each entry's current value, including mixed values. Only changed entries receive a history snapshot. The existing SQLite batch save checks expected revisions and commits the updates atomically. Custom fields, expiry, attachments and history remain untouched. Existing vaults need no schema migration. Release build and the complete test suite passed with zero warnings and errors and **408 tests passed**. Coverlet still reports the U+0001 Cobertura diagnostic, while the CI script completes and finds 110 reports. [Usage and limits](docs/BATCH_ENTRY_OPERATIONS.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**20 December 2026 — Batch entry operations.** WPF and Avalonia can select multiple entries from the current result page and move, trash, restore or permanently delete them together. SQLite applies moves, trash and restore in one transaction after checking every selected revision. A stale entry rolls back the complete operation. Permanent deletion uses the revision-bound batch path and asks for confirmation. WPF disables single-entry actions while multiple rows are selected. Existing vaults need no schema migration, and entry fields, attachments and history remain intact. The Release build passed without warnings and **403 tests passed**. Coverlet still reports the U+0001 Cobertura diagnostic, while the CI script completes and finds 110 reports. At that milestone, bulk field editing and selection across result pages remained open. [Usage and limits](docs/BATCH_ENTRY_OPERATIONS.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**20 December 2026 — Entry templates.** Select a templates group and create a new entry from a filtered template picker in WPF and Avalonia. The editor opens an independent draft with copied fields and attachments, fresh identifiers and no history. KDBX and KeePass XML preserve the group designation, including empty groups. Imports stage the setting with the entries and show an explicit replacement or invalid-reference notice. KeePass 2.62.1 opened the exported KDBX and resolved the designation to the expected group. Existing vaults need no migration. The Release build passed without warnings and **401 tests passed**. Coverlet still reports the U+0001 Cobertura diagnostic. [Usage and limits](docs/ENTRY_TEMPLATES.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**20 December 2026 — Auto-Type candidate selection.** When several entries match a target, WPF and Avalonia offer a filtered list with title, user name and entry identifier. An explicit selection is followed by destination confirmation and revision validation. More than 100 matches require selecting an entry manually. Passwords and sequence values are excluded from the picker. The Release build passed without warnings and **395 tests passed**. Coverlet still reports the U+0001 Cobertura diagnostic. [Usage and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**20 December 2026 — Auto-Type window associations.** WPF and Avalonia can edit and reorder window-title filters with per-window sequences. The first matching filter wins, with the entry default as fallback. KDBX and KeePass XML preserve supported associations. Global matching also considers filters, while ambiguous entries still stop for safety. Wildcards and bounded regular expressions are supported. KeePass 2.61.1 loaded and saved a synthetic KDBX association, which SQLitePass then imported successfully. The Release build passed without warnings and **392 tests passed**. Coverlet still reports the U+0001 Cobertura diagnostic. Filter placeholders and interactive selection remain open. [Usage and limits](docs/AUTOTYPE_ASSOCIATIONS.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

**20 December 2026 — Advanced entry search.** WPF and Avalonia now support field selection, quoted terms, exclusions, bounded regular expressions, case sensitivity and current-group scope. Passwords and protected custom values require explicit selection. Search combines with existing tag and expiry filters, and paged cursors remain bound to the query and vault snapshot. The Release build passed without warnings and all 388 tests passed. Coverlet still reports the U+0001 Cobertura diagnostic, while CI completes and finds 110 reports. Search profiles, XPath and history or attachment-content search remain open. [Usage and limits](docs/ADVANCED_SEARCH.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md).

The generic CSV milestone also isolates the logger regression test in a separate process. A Windows CI run exposed a race between desktop startup changing the global logging preference and the logger test. The isolated test retains the same assertions and uses a synthetic temporary log directory. The complete local suite passes 385/385.

**20 December 2026 — Generic CSV import.** WPF and Avalonia offer a configurable CSV importer alongside the existing KeePass and browser importers. It suggests encoding and syntax, lets users map columns to standard fields, groups or protected custom fields, and masks sample values until explicitly revealed. The source is checked again against the preview before import. Supported encodings are UTF-8, UTF-16 LE/BE and Windows-1252. The importer bounds file size, records, columns and cells. The Release build passed with zero warnings and errors and **385 tests passed**. Coverlet still logs the non-blocking U+0001 Cobertura diagnostic and CI finds 110 reports. [Generic CSV setup and limits](docs/GENERIC_CSV.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale).

**20 December 2026 — KeePass 2.x XML export.** WPF and Avalonia can export active entries and their group hierarchy as plaintext KeePass XML. The export includes standard and custom fields, tags, dates, attachments, up to 50 history items and the default Auto-Type sequence. It excludes the Recycle Bin and its descendants. Group settings, custom icons and Auto-Type window associations are omitted. The writer stages a private temporary file, limits output to 32 MiB and publishes atomically. Invalid XML characters and oversized data leave the destination unchanged. The UI warns before exporting and recommends encrypted KDBX for protected transfers. A synthetic export was independently imported by KeePass 2.61.1, which recovered the password, protected custom field, attachment and history. Release build passed with zero warnings and errors and **379 tests passed**. Coverlet still logs a Cobertura serialization diagnostic for U+0001, while CI completes and finds 110 reports. [Transfer privacy and limits](docs/DATA_PROTECTION.md#import-and-export-privacy) · [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale).

**20 December 2026 — KeePass 2.x XML import.** Added a KeePass XML 2.x import command to the WPF and Avalonia desktop interfaces. It imports group paths, standard and custom fields, tags, entry icon IDs, dates, attachments, up to 50 history items and the default Auto-Type sequence into the selected folder without changing the SQLite vault format. DTDs and external entities are disabled. The reader caps files at 32 MiB, entries at 100,000, groups at 10,000, nesting at 63 group levels and materialized attachments at 64 MiB total. It rejects encrypted protected values and invalid UTF-8. Recycle Bin contents, empty groups, group-level metadata, custom icons, window associations and history beyond the latest 50 items are not imported. KeePass XML is plaintext, so SQLitePass warns users to keep the source secure and delete it securely after import. `scripts/Invoke-Ci.ps1` passed with a Release build free of warnings and errors and **375 tests passed**. Coverlet still logs a Cobertura serialization diagnostic for U+0001, while the CI script finishes and finds 110 reports. [Import and export privacy](docs/DATA_PROTECTION.md#import-and-export-privacy) · [KeePass XML fixture provenance](SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale).

**20 December 2026 — KeePass-compatible password quality estimates.** SQLitePass now reports estimated strength in bits using the KeePass 2.62 pattern-combination estimator. The local evaluator recognizes popular-password substrings, case and leetspeak variants, repeated substrings, numeric sequences and constant-difference sequences. Values over 1,024 UTF-16 code units are left unestimated to protect UI responsiveness. Quality values are shown as estimated bits, while the visual bar saturates at 128 bits. The generator still presents candidates in generation order and advises against choosing one based on the estimate. The KeePass estimator source is distributed under GPL-2.0-or-later, and the separately shipped Mark Burnett password list is attributed under CC BY-SA 3.0. The Release build has zero warnings and errors, and the complete suite passes **365 tests**. [Generator quality details](docs/PASSWORD_GENERATOR.md#anteprima-e-qualità-stimata) · [third-party notices](docs/THIRD_PARTY_NOTICES.md) · [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — generator preview.** The password generator now shows up to 50 independent preview values, with a 1.5-second generation window after at least two candidates. Generation runs off the UI thread, and changing options cancels obsolete work. Selecting a value updates copy and entry-use actions. The average covers all samples from the generation window. Estimates remain rough 0–100 heuristics, and the UI cautions against choosing passwords by score. Preview values live only in the dialog and its controls are cleared when it closes. The Release build passed with zero warnings and errors, and all 364 tests passed. Coverlet still logs a Cobertura serialization diagnostic for U+0001, while the CI script completes and finds 110 reports. [Generator preview and estimation limits](docs/PASSWORD_GENERATOR.md#anteprima-e-qualità-stimata) and [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — KeePass character-set controls.** Added distinct generator options for the full KeePass special-character set, brackets, minus, underscore, space and Latin-1 Supplement. The previous SQLitePass common-symbol set stays separate, preserving saved profile behavior. The derive-from-previous-password profile now activates the corresponding ranges and keeps unclassified characters in its custom set. These are local profile settings and do not change the vault. The Release build passed with zero warnings and errors, and all 362 tests passed. Coverlet still logs a Cobertura serialization diagnostic for U+0001, while the CI script completes and finds 110 reports. [Generator behavior and compatibility](docs/PASSWORD_GENERATOR.md#profili) and [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — KeePass-derived password generation.** The entry editor now passes its current password to the generator, which offers a dynamic, initially selected profile that derives the character pool and output length from that password. Character categories follow KeePass, while unclassified characters remain literal. The derived meta-profile and source password are not persisted, and an accepted result remains a draft until the entry is explicitly saved. SQLitePass counts Unicode scalar values, so supplementary characters occupy one position compared with KeePass 2.x UTF-16 code-unit counting. The Release build passed with zero warnings and errors, and all 361 tests passed. Coverlet still logs a Cobertura serialization diagnostic for U+0001, while the CI script completes and finds 110 reports. [Generator behavior and limits](docs/PASSWORD_GENERATOR.md#profilo-derivato-dalla-password-precedente) and [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — Unique-character password generation.** Added a profile-persisted option that prevents repeated characters while retaining the selected mandatory character classes. Exact permutation counts and inclusion-exclusion keep sampling uniform across valid unique outputs, including overlapping classes and supplementary Unicode characters. Pattern mode applies the same no-repeat rule to placeholders and literals. The Release build passed with zero warnings and errors, and all 358 tests passed. Coverlet logged a Cobertura serialization diagnostic for U+0001, while the CI script completed and found 110 reports. No coverage-percentage gate is configured yet. [Generator behavior and limits](docs/PASSWORD_GENERATOR.md#caratteri-univoci) and [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — Explicit generator character exclusions.** Added a configurable list of characters that the generator must leave out. The exclusion applies to selected character sets, custom sets and KeePass patterns, is persisted in generator profiles and rejects settings that empty a required class or placeholder. Release build passed with zero warnings and errors, and all 354 tests passed. The option is available in all supported languages. See [generator exclusions and limits](docs/PASSWORD_GENERATOR.md#caratteri-da-escludere) and the [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — Automatic passwords for new entries.** A named generator profile can now be selected for new entries. SQLitePass generates the password when the new-entry editor opens, using the profile stored in local application settings. The setting is opt-in and remains outside the vault. Release build passed with zero warnings and errors, and all 350 tests passed. A previous-password profile and selected advanced controls remained open at this milestone. Passphrase generation is supplied by KeePass plugins and is outside built-in parity. See [generator profiles and automatic generation](docs/PASSWORD_GENERATOR.md#profili) and the [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — KeePass pattern generation.** Added the KeePass pattern placeholders, escaped literals, repetition, custom sets, set exclusions and optional character permutation. The generator can now use KeePass-style character-set selection from the deduplicated union. A separate option keeps the earlier requirement to include one character from each selected class. Profiles retain both modes. Release build passed with zero warnings and errors, and all 348 tests passed. Automatic generation for new entries and selected advanced controls remained open at this milestone. Passphrase generation is supplied by KeePass plugins and is outside built-in parity. See [pattern syntax and limits](docs/PASSWORD_GENERATOR.md#pattern-keepass) and the [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — Uniform password generation under class requirements.** Reworked composition so every valid output of a given length has the same probability, even when selected classes overlap. Lengths 6–64 use exact completion counts and cryptographic weighted selection. The supported Core range 65–1024 uses uniform draws with rejection of outputs missing a required class. Overlapping classes can be satisfied by the same character. Release build passed with zero warnings and errors, and all 311 tests passed. KeePass pattern rules remained open at this milestone. Passphrase plugins are outside built-in parity. See [sampler behavior and limits](docs/PASSWORD_GENERATOR.md#distribuzione-casuale) and [parity evidence](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — Password generator profiles.** Added named profiles stored in local application preferences and added a custom character-set field. Profiles persist the length and enabled character classes, normalize names without case sensitivity and limit the collection and custom-set size. Custom characters are generated as Unicode scalar values so supplementary characters remain intact. Existing vault files and schema are unchanged. Release build passed with zero warnings and errors, and all 306 tests passed. Advanced KeePass patterns, configurable mandatory rules and unbiased sampling remained open at this milestone. Passphrase plugins are outside built-in parity. See [generator behavior and limits](docs/PASSWORD_GENERATOR.md) and the [parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso).

**20 December 2026 — Local OTP QR image import.** Added a local image picker to both TOTP and HOTP setup dialogs. The reader accepts PNG, JPEG, BMP, GIF and WebP, requires one QR code and passes its contents through the existing strict `otpauth://` parser. Encoded file size is capped at 16 MiB, image dimensions at 8192 pixels per side and total pixels at 8 million. QR images are not uploaded or saved to the vault, and temporary pixel buffers are cleared after decoding. The SQLite vault format is unchanged. Release build passed with zero warnings and errors, and all 302 solution tests passed. [QR handling and limits](docs/OTP.md#configure-from-an-otpauth-uri) · [Parity evidence](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso)

**20 December 2026 — KeePass-compatible HOTP.** Added RFC 4226 HMAC-SHA-1 generation using KeePass `HmacOtp-*` fields and six-digit codes. The counter defaults to zero and advances in the same authenticated SQLite transaction that updates the encrypted entry and revision. Show, copy and `{HMACOTP}` Auto-Type each consume one counter value. Counter overflow and stale revisions fail without silently reusing or overwriting data. A simultaneous-generation test confirms that requests using one revision consume only one counter value. Release build passed with zero warnings and errors, and all 279 solution tests passed. [HOTP fields and update behavior](docs/OTP.md#configure-hotp) · [Parity evidence](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso)

**20 December 2026 — HOTP setup dialog.** Added a KeePass-compatible setup dialog for secret encoding and initial counter, with live RFC 4226 preview that does not consume the counter. Saving replaces recognized HOTP fields while preserving TOTP and unrelated custom fields. The vault format is unchanged. Release build passed with zero warnings and errors, and all 281 solution tests passed. [HOTP setup](docs/OTP.md#configure-hotp) · [Parity evidence](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso)

**20 December 2026 — `otpauth://` import.** Added strict import of TOTP and HOTP URIs in the setup dialogs, including Base32 secret, TOTP algorithm/digits/period and HOTP counter. Duplicate or unsupported parameters, invalid secrets, out-of-range values and type-specific parameters are rejected. Entry title and issuer metadata remain unchanged. QR image scanning is still outstanding. Release build passed with zero warnings and errors, and all 297 solution tests passed. [URI import behavior](docs/OTP.md#configure-from-an-otpauth-uri) · [Parity evidence](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso)

**20 December 2026 — TOTP setup and live display.** Added an entry-editor setup dialog for KeePass-compatible secret encodings, digit count, period and algorithm, with a live code preview and optional secret reveal. Existing `TimeOtp-*` values are replaced together while unrelated custom fields are preserved. Added a live code dialog with expiry countdown and copy action. Code display remains available when the platform clipboard is unavailable. The vault format is unchanged. The settings secret field and displayed code are cleared when their dialogs close, with the managed-string limitations described in the memory guide. Release build completed with zero warnings and errors, and all 258 solution tests passed. [Usage and memory handling](docs/OTP.md) · [Parity evidence](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso)

**20 December 2026 — KeePass-compatible TOTP.** Added RFC 6238 generation with KeePass `TimeOtp-*` custom fields, UTF-8/HEX/Base32/Base64 secret encodings, SHA-1/SHA-256/SHA-512, configurable length and period, `{TIMEOTP}` Auto-Type and timed clipboard copying. OTP reads decrypt only entry identifiers, revision and custom fields, then recheck revision and Recycle Bin state. Seeds must be marked protected. No vault schema change is needed. Release build passed with no warnings or errors and the solution test run passed all 255 tests. The feature remains partial because HOTP, a setup/preview dialog, and a code display with countdown are not included. [Usage and limitations](docs/OTP.md) · [Parity evidence](docs/audit/KEEPASS_PARITY.md#fase-3--generatore-e-automazioni-di-accesso)

**20 December 2026 — Encrypted KDBX export.** The active desktop app can export the complete SQLitePass vault to KDBX 4.1. The export preserves current entry and group data, protected custom fields, attachments, history and Recycle Bin entries. It asks for a password, a key file, or both, checks the password twice, writes through a private temporary file and atomically publishes the result. It rejects encrypted vault payloads above 128 MiB before loading entries, applies a 96 MiB conservative content estimate, and caps KDBX output at 128 MiB. A synthetic export was opened with KeePass 2.62 and its password and protected custom field were recovered. Release build passed with no warnings and all 238 tests passed. Checks against more KeePass releases and a broader exported fixture remain open before calling this capability complete. [Details and remaining checks](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale)

**20 December 2026 — KDBX 3 import.** Extended the existing read-only import path to KDBX 3.x while retaining the existing KDBX 4 path and SQLite vault format. Header validation limits AES-KDF work to 20 million rounds, checks cipher and protected-stream parameters, validates sequential hashed-block indices, and caps the KDBX 3 binary pool at 128 MiB after decompression. Tests cover new-vault import with an attachment, wrong credentials and excessive AES-KDF rounds. An encrypted KDBX 3.1 fixture produced by KeePass 2.62 verifies version and entry data independently. The Release solution test run passed all 239 tests. Import still reports the KDBX data that SQLitePass cannot preserve, and not every legacy stream algorithm or KeePass property is supported. [Import evidence and remaining gaps](docs/audit/KEEPASS_PARITY.md#fase-2--interoperabilità-bidirezionale)

Build `SQLitePass.slnx` with the SDK pinned in `global.json`, or run `scripts/Invoke-Ci.ps1` for the shared build, test and dependency checks. Launch from source with `dotnet run --project SQLitePass.Desktop`. See the [documentation index](docs/README.md) and [cross-platform guide](docs/CROSS_PLATFORM.md) for desktop capabilities and verification. The historical WPF application is retained in `SQLitePass.LegacyWpf.slnx`.

SQLitePass stores vault records in SQLite. Vault Format 2 combines AES-256-GCM authenticated encryption, Argon2id key derivation, authenticated integrity verification, validated backup recovery and session controls. These mechanisms reduce specific risks but do not establish immunity to data loss, endpoint compromise or hardware failure.

SQLitePass is designed around four primary goals:

- Confidentiality of stored credentials
- Integrity verification of vault contents
- Resistance to corruption and data loss
- Recoverability after failures

This project is open source and distributed under GPL-3.0.

> SQLitePass is not independently audited and does not claim formal certification. Security claims are limited to currently implemented and publicly reviewable source code.

---

# Security Highlights

## Cryptography

SQLitePass uses modern authenticated cryptography throughout the vault:

- AES-256-GCM authenticated encryption
- Argon2id memory-hard key derivation
- Random 96-bit encryption nonces
- 128-bit authentication tags
- Optional key file support
- Vault-specific encryption contexts (AAD)

Passwords, usernames, URLs, notes, attachments, custom fields and entry history are encrypted before being written to disk.

---

## Vault Integrity Verification

SQLitePass verifies more than confidentiality.

Every vault includes:

- authenticated metadata
- authenticated encrypted records
- authenticated manifest verification

Unauthorized modification of:

- entries
- groups
- hierarchy
- metadata
- database records

is detected during vault opening and validation.

Vault integrity failures place the vault into a protected state rather than silently continuing operation.

---

## Backup and Recovery

SQLitePass implements multiple recovery mechanisms:

- SQLite WAL durability
- Atomic online database snapshots
- Automatic verified backups
- Backup rotation
- Secondary backup destinations
- Pre-migration recovery snapshots
- Pre-rekey recovery snapshots

Backup files are validated before being published as recoverable backups.

Recovery validates integrity and authentication before creating a recovered vault at a new destination. The source vault and backup remain available.

---

## Secure Session Management

SQLitePass implements several protection mechanisms while a vault is unlocked:

- Automatic inactivity locking
- Lock on Windows session lock and supported Linux logind lock, suspend and Xfce Screensaver events
- Auto-Type interruption on focus changes
- Auto-Type cancellation during session locking and when the vault window is minimized
- Sensitive UI clearing on lock
- Credential generation invalidation during lock transitions

Sensitive dialogs, password controls and editable content are cleared when the session is locked.

After an unhandled dispatcher error, SQLitePass locks the active vault. The application exits if locking fails or no vault is open.

---

## Clipboard Protection

Clipboard operations are treated as sensitive actions.

SQLitePass:

- automatically clears copied secrets
- prevents accidental retention where supported
- requests exclusion from Windows Clipboard History
- requests exclusion from Windows cloud clipboard synchronization
- advertises a password-manager hint on Linux X11
- tracks clipboard ownership before clearing

Clipboard contents remain accessible to the operating system and other software while present.

SQLitePass blocks credential copying on Windows when clipboard roaming is enabled. On build 26300 it also blocks copying while Windows Clipboard History is enabled or cannot be checked; with both history and roaming confirmed disabled, the copy can proceed with per-item exclusions requested. On X11 it blocks copies when it detects incompatible clipboard managers or cannot query a configured D-Bus session. [Desktop clipboard behavior](docs/CROSS_PLATFORM.md#desktop-clipboard)

---

## Auto-Type Safety Limits

SQLitePass provides KeePass-style Auto-Type while attempting to minimize accidental credential disclosure.

Auto-Type:

- requires explicit target selection
- requires user confirmation
- validates the target process
- validates the window title
- checks the target before and after each injected input

Windows `SendInput` uses a global keyboard input stream, so a focus change can race with an input event. Linux Auto-Type uses X11 and requires an X11 or XWayland target on a trusted local display. Verify the destination before approving it. Window title and process name are insufficient to authenticate a website.

---

## Screen Capture Protection

When enabled, SQLitePass attempts to prevent screenshots and screen recording of sensitive windows through native Windows APIs:

- WDA_EXCLUDEFROMCAPTURE
- WDA_MONITOR fallback

This is best-effort protection and does not defend against:

- cameras
- memory inspection
- compromised operating systems
- privileged malware

---

## Secure Memory Handling

SQLitePass attempts to minimize retention of sensitive data by:

- clearing password controls
- clearing text controls
- clearing attachment buffers
- disposing encryption keys
- removing sensitive history data

Because SQLitePass runs on .NET, complete erasure of immutable managed strings cannot be guaranteed.

The entry grid avoids retaining passwords during ordinary navigation. The editor loads attachments and history on demand. Credential copying reads the selected field. [Memory handling](docs/MEMORY_HANDLING.md)

---

## Threat Model

SQLitePass is primarily designed to protect against:

- theft of vault files
- unauthorized database modification
- accidental corruption
- power-loss interruption
- software crashes
- accidental credential disclosure
- operational recovery failures

SQLitePass is not designed to protect against:

- administrator-level compromise
- kernel-level malware
- memory dumping by privileged attackers
- hardware keyloggers
- physical observation of credentials

---

SQLitePass has used Vault Format 2 since version 1.1.0.

Changes introduced in Format 2 include:

- full-vault authenticated encryption
- authenticated integrity manifests
- record revisions
- key epochs
- validated recovery workflows
- hardened import/export handling
- defensive clipboard behavior
- improved Auto-Type validation

See the [security policy](SECURITY.md) for limitations and vulnerability reporting.
