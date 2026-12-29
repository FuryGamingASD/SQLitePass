# Recent vaults

The login screen lists up to ten recently opened vault paths. Choose a path to switch the login target, then authenticate normally. Both desktop clients can keep more than one vault window open at the same time.

Open **Manage recent vaults** to remove individual paths or clear the list. Clearing requires confirmation. Changes remain in the dialog until **Save** and are discarded with **Cancel** or when the window closes. Removing a path never deletes, opens or modifies the vault or its backups. A path can be entered or browsed again after removal.

When the selected path is removed, the next most recent path becomes the login target. Clearing the list clears the remembered target. An independently typed path remains available after removing a different item. Windows compares paths without case sensitivity; other platforms compare them with case sensitivity.

The list is a local application preference. Individual removals are applied to the latest settings under the existing settings lock, preserving unrelated preferences and concurrently added paths. Clearing the list removes all paths present at save time. No vault schema migration is required.

## Switching from an open vault

Choose **File → Switch Vault** to lock the current vault and return to the login screen. The next recent path is selected when available. Browse to another file or enter a path if the list has no alternative. Each vault requires its own credentials. Cancelling leaves the workspace locked. Passwords, revealed values and the previous vault session are cleared before the new login.

## Opening another vault window

Choose **File → Open Vault in New Window** to start a separate login without locking the current window. Each window has its own authenticated storage session, search, selection, editor, watcher, lock state and pending operations. A failed or cancelled login does not alter another unlocked window. **Lock Vault** affects the current session. **Lock All Vaults** locks every open SQLitePass vault window.

SQLitePass keeps a cross-process file lease while a window owns a vault session. The lease identifies the canonical path and physical file, so a second window or SQLitePass process cannot open the same database through a hard-link alias. On Linux the physical identity includes device, mount ID, inode and birth time. If the filesystem does not report birth time, the lease holds a read-only handle to prevent inode reuse. Windows file identities include creation time. A copied database at a distinct path can be open at the same time, including when both copies carry the same `VaultId`, entry UUIDs and revisions. Column widths and group expansion preferences are keyed by local path identity. Existing preferences keyed by `VaultId` are used as a fallback when a path-specific preference has not yet been saved. SQLite Format 2 is unchanged.

The multi-window session, same-file exclusion, copied-vault identity and cross-process lease behavior are covered by automated Core, Avalonia and WPF verification. PR #263 passed both Linux x64 and Windows CI runs, including the Linux XWayland verification. These checks use synthetic vaults and do not claim native screen-reader, high-contrast or DPI hardware coverage.

The most recently activated unlocked vault window owns the shared global Auto-Type hotkey and direct-browser pipe. A global Auto-Type request searches every unlocked vault session. Its candidate list identifies the vault path and entry, and an ambiguous result requires an explicit selection. The target window and process are rechecked after selection and confirmation. Execution reloads the chosen entry at its captured revision in the selected session. Locking or closing that session cancels the request. The browser pipe remains single-owner and never searches another open vault. Switching vaults continues to lock the current window before returning to login.
