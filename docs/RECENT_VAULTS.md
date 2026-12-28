# Recent vaults

The login screen lists up to ten recently opened vault paths. Choose a path to switch the login target, then authenticate normally. SQLitePass keeps one active vault per window.

Open **Manage recent vaults** to remove individual paths or clear the list. Clearing requires confirmation. Changes remain in the dialog until **Save** and are discarded with **Cancel** or when the window closes. Removing a path never deletes, opens or modifies the vault or its backups. A path can be entered or browsed again after removal.

When the selected path is removed, the next most recent path becomes the login target. Clearing the list clears the remembered target. An independently typed path remains available after removing a different item. Windows compares paths without case sensitivity; other platforms compare them with case sensitivity.

The list is a local application preference. Individual removals are applied to the latest settings under the existing settings lock, preserving unrelated preferences and concurrently added paths. Clearing the list removes all paths present at save time. No vault schema migration is required.
