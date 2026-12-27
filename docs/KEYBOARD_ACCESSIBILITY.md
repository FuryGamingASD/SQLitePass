# Keyboard navigation and accessibility

Both desktop interfaces support `Ctrl+F` while a vault is unlocked. The shortcut moves focus to the entry search box and selects its current text so a new query can be entered immediately. It does not execute a search, change the query scope or materialize protected values.

Existing keyboard actions remain available: `F5` refreshes, `Ctrl+I` creates an entry, `Ctrl+G` creates a group, `Ctrl+L` locks the vault, `Ctrl+M` opens credential change, `Ctrl+W` opens the password generator and `Ctrl+H` toggles the password column. `Enter` opens the selected entry and `Delete` invokes the existing delete/trash action where enabled. Group rename uses `F2`.

Entry-grid column widths are local preferences keyed by the vault UUID. WPF and Avalonia normalize six bounded column weights, restore them after unlock and debounce writes to the application settings; malformed or oversized preference values are discarded by the existing settings normalization. The preference never enters SQLite Format 2 and never contains entry data.

The shortcut is implemented at the window level in WPF and Avalonia, but is ignored while the vault surface is locked or a guarded operation is active. It does not alter SQLite Format 2, saved preferences or the search grammar. Both workspaces assign localized accessible names to the search box, search/filter actions and sortable entry-column headers; WPF column-header peers derive their name from the localized header content, while Avalonia updates the names when the workspace language or scope changes. Screen-reader names and visible focus styles remain provided by the existing UI contracts; the complete Windows/Linux accessibility matrix, high contrast, DPI and external screen-reader verification remain open.
