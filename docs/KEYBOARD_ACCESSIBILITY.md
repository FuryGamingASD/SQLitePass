# Keyboard navigation and accessibility

With focus in the entry list, Ctrl+A selects the displayed entries in both clients. Avalonia retains selections from other pages of the same query. The existing clear-selection action removes the full selection. Text boxes retain their normal Ctrl+A behavior. Automated contracts cover the Avalonia key event, WPF selection and search-focus behavior, localized names, columns and simulated contrast/DPI layouts. The automated accessibility scope is complete. Native screen-reader and operating-system checks are recorded as external audit notes after the phase checklist in `docs/audit/KEEPASS_PARITY.md`.

Both desktop interfaces support `Ctrl+F` while a vault is unlocked. The shortcut moves focus to the entry search box and selects its current text so a new query can be entered immediately. It does not execute a search, change the query scope or materialize protected values.

The Phase 6.1 UI verification rendered 1,680 layouts in WPF and Avalonia, confirmed the trigger-rule accessible names and lifecycle assertions, and measured 105 contrast pairs with a minimum ratio above 4.5:1 in the simulated themes. These checks do not represent Narrator, NVDA, Orca, native high-contrast settings or native DPI behavior. Their status remains external in the [platform matrix](audit/KEEPASS_PHASE_6_PLATFORM_MATRIX.md).

Existing keyboard actions remain available: `F5` refreshes, `Ctrl+I` creates an entry, `Ctrl+G` creates a group, `Ctrl+L` locks the vault, `Ctrl+M` opens credential change, `Ctrl+W` opens the password generator and `Ctrl+H` toggles the password column. `Enter` opens the selected entry and `Delete` invokes the existing delete/trash action where enabled. Group rename uses `F2`.

Entry-grid column widths are local preferences keyed by the vault UUID. WPF and Avalonia normalize six bounded column weights, restore them after unlock and debounce writes to the application settings; malformed or oversized preference values are discarded by the existing settings normalization. The preference never enters SQLite Format 2 and never contains entry data.

The shortcut is implemented at the window level in WPF and Avalonia, but is ignored while the vault surface is locked or a guarded operation is active. It does not alter SQLite Format 2, saved preferences or the search grammar. Both workspaces assign localized accessible names to the search box, search/filter actions and sortable entry-column headers; WPF column-header peers derive their name from the localized header content, while Avalonia updates the names when the workspace language or scope changes. Accessible names and visible focus styles are covered by the automated checks below. The automated accessibility contract is complete; native Windows/Linux screen-reader, high-contrast and DPI checks remain external audit notes after the phase checklist.

## Matrice di accessibilità

| Verifica | Ambiente e procedura | Risultato atteso | Stato |
| --- | --- | --- | --- |
| Focus e scorciatoie | Test Avalonia headless e SessionVerification WPF, selezionare la ricerca con Ctrl+F e le righe con Ctrl+A | Focus e testo selezionati, nessuna selezione di credenziali fuori dalla lista | Automatizzata nei limiti del verifier |
| Nomi e lingue | LocalizationTests, WorkspaceAccessibleNamesFollowTheSelectedLanguage e verifier WPF nelle cinque lingue | Nomi presenti, traduzioni e parametri coerenti | Automatizzata |
| Colonne | ImportAndSettingsTests e verifier UI, modificare larghezze e riaprire il vault | Sei colonne ripristinate per il vault corretto | Contratto automatizzato |
| Contrasto e DPI | Verifier WPF, temi simulati e scale 100%, 125%, 150%, 200%; test contrasto Avalonia e colonne a 900/1100 DIP | Rapporto testo almeno 4,5:1 per le coppie verificate, layout entro i limiti verificati | Simulata |
| Lettore schermo Windows | Windows con Narrator o NVDA, navigare con Tab e Shift+Tab tra accesso, ricerca, griglia, editor e dialoghi | Nomi, ruoli, stato selezionato e ordine di focus annunciati, nessuna trappola | Nota esterna dopo le fasi |
| Lettore schermo Linux | Desktop Linux con Orca e AT-SPI, ripetere su X11 e sul compositor disponibile | Annunci coerenti e navigazione senza mouse, inclusa la chiusura del dialogo | Nota esterna dopo le fasi |
| Contrasto e scala nativi | Windows e Linux, attivare alto contrasto e scale disponibili, aprire ricerca, colonne e editor | Testo leggibile, focus visibile e controlli raggiungibili senza tagli | Nota esterna dopo le fasi |
| Blocco | Entrambe le piattaforme, aprire un editor e bloccare il vault | Dialoghi chiusi, focus alla schermata di accesso, dati sensibili rimossi | Test sessione automatizzati, annuncio del lettore da verificare |
