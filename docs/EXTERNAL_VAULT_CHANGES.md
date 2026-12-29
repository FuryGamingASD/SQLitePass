# External vault changes

WPF and Avalonia watch the active SQLite database and its `-wal` and `-shm` sidecars. File-system notifications are hints. After a debounce, the client checks an authenticated snapshot through the normal storage read transaction. A timestamp-only change does not trigger a reload prompt when the authenticated snapshot is unchanged.

Each watcher and decision is bound to the owning vault window and session generation. A notification from vault A cannot refresh or prompt vault B. Locking or closing a session cancels its pending checks. If the path now identifies a different physical file, the provider fails closed, disposes its key material, and marks that session read-only. The UI then locks that session while leaving other windows active.

When another writer has changed the authenticated snapshot, the user can reload the vault or keep the current view. Reload replaces the in-memory view with the newest authenticated state. A dirty entry editor offers a separate choice. Reload discards that draft and opens the newest revision. Keep editing retains the draft for continued work. The existing revision check rejects a stale save, so keeping a draft does not overwrite the external revision and does not perform an automatic merge.

Integrity failures remain on the storage integrity path and leave the affected provider read-only. They are reported separately from expected file replacement or I/O races. A benign timestamp change does not make the vault read-only.

Synthetic automated coverage checks two-window isolation, writer notifications, timestamp-only changes, locking during a pending prompt, rereading after a declined reload, file replacement, integrity failure, and stale-editor reload/keep behavior. The final local run passed **1,038/1,038** Debug and Release tests and the WPF UI verifier rendered **1,620** layouts. SQLite Format 2 and its payload remain unchanged.

This batch does not add synchronization between copies, conflict history, remote providers, or a portable-copy flow for a live WAL database. The separate verified transfer and recovery work is tracked as Phase 4.3.
