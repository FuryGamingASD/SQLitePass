# External vault changes

SQLitePass keeps the active workspace read-only in memory while it is being displayed, but another SQLitePass process or another supported writer can change the vault file. The desktop clients now monitor the vault database and its `-wal`/`-shm` artifacts and debounce notifications before checking the authenticated snapshot stamp.

The snapshot check runs through the normal authenticated read transaction. It therefore verifies the manifest before accepting a new snapshot; an integrity failure keeps the existing storage read-only path and is not treated as a harmless reload. A notification never copies data over the vault and never merges records automatically.

When a different authenticated snapshot is observed, WPF and Avalonia offer an explicit reload. Accepting it discards only the current in-memory list/selection and rereads the vault. Declining leaves the current view visible and tells the user to reload before editing. Existing entry/group revision checks remain the final write guard, so a stale confirmation cannot silently overwrite a concurrent edit.

The monitor is stopped when the vault is locked or the window is closed. File watcher events are only hints: SQLite WAL activity is rechecked through the authenticated snapshot, and transient file-system notifications are debounced. The current batch does not implement UUID/revision merge, conflict history, remote providers, or support for copying an active WAL database as a portable vault.
