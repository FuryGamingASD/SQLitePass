# Piano verificabile delle Fasi 1–3

Base della revisione `dd9681e`, PR #237–#244 integrate. La matrice contiene le undici voci aggregate inizialmente aperte. Le chiusure riguardano il comportamento documentato e richiedono le prove indicate. Le prove esterne conservano il proprio esito effettivo.

Ordine vincolante: Fase 1, Fase 2, Fase 3. Multi-vault simultaneo, sincronizzazione, plugin, trigger e CLI sono sospesi. Il cambio vault di #244 mantiene una sola sessione. Ogni branch deve indicare prima della modifica la voce e le prove di chiusura. Una PR comprende l’intero sottosistema coerente.

## Fase 1

### 1. Tag, icone, gruppi e cronologia

- **Requisiti** — Tag propri ed ereditati, icone standard e personalizzate di voci e gruppi, metadati e navigazione di radice/Cestino, gerarchie eliminate, cronologia con ripristino e limiti per voce.
- **Prove presenti** — #235–#237, `RecycleHierarchyTests`, `KdbxImportTests`, `KdbxExportTests`, `KeePassXmlExportTests`, `VaultSecurityTests`, `ENTRY_HISTORY_RETENTION.md`. La misura KeePass vale per i nuovi vault KDBX, la misura JSON resta per quelli esistenti.
- **Esito** — Completa. L’inventario proietta solo gli UUID storici, la manutenzione protegge i riferimenti e le due UI ripristinano l’icona. KDBX valida anche gli snapshot.
- **Verifiche** — Esercitare inventario, rimozione manuale e per età, ripristino della revisione, round-trip KDBX/XML e rifiuto degli UUID mancanti. Verificare la pulizia delle proiezioni e l’assenza di lettura di password/allegati nell’inventario.
- **Definition of Done** — Tutti i riferimenti di voce, gruppi e revisioni impediscono la rimozione; le revisioni restano ripristinabili dopo riapertura e scambio. Test di regressione e sicurezza verdi, verifica KeePass reale per lo scambio, catalogo e scaletta aggiornati.
- **Dipendenze** — KeePass installato per il controllo indipendente; conservare la compatibilità Format 2.

### 2. Template e default

- **Requisiti** — Gruppo modelli univoco, creazione indipendente, default utente del vault e regole Auto-Type/ricerca ereditate dai gruppi, generatore automatico locale opzionale.
- **Prove presenti** — #238, `EntryDraftFactory`, `VaultEntryTemplates`, `EntryTemplateTests`, `VaultDefaultUserNameTests`, `AutoTypeAssociationStorageTests`, `Verify-KeePassRealInterop.ps1 -RequireTemplates`.
- **Esito** — Completa con #238. Precedenza dei valori del modello, inclusi quelli vuoti, nuovi UUID e regole ereditate sono verificati. La manutenzione per età e le impostazioni del database appartengono alla distinta voce “Impostazioni specifiche del database” del catalogo.
- **Verifiche** — Eseguire i test di creazione standard, modello, duplicazione, annullamento, revisioni obsolete e scambio KDBX/XML; verificare la precedenza del profilo automatico e l’assenza di generazione nei modelli.
- **Definition of Done** — Le due UI usano i contratti verificati, gli UUID sono nuovi, i valori vuoti restano vuoti e le regole del gruppo sono conservate nei formati supportati. Chiudere la casella dopo le prove di regressione e KeePass reale.
- **Dipendenze** — Profilo generatore locale e KeePass per il round-trip indipendente.

### 3. Ricerca e selezione

- **Requisiti** — Campi standard/custom/protetti espliciti, esclusioni, tag ereditati, gruppi e UUID, filtri di scadenza e Cestino, XPath/regex limitati, selezione multipla, pagine e controllo revisioni.
- **Prove presenti** — #239–#242, `AdvancedEntrySearchTests`, `QuickEntrySearchTests`, `EntryXPathFunctionTests`, `VaultFilterTests`, `EntryBatchEditTests`, `AvaloniaVaultTests.SharedDesktopBatchEditorKeepsSelectionAcrossPages`, script KeePass per XPath e campi.
- **Esito** — Completa per il contratto di ricerca bounded e selezione documentato. Cambio query/snapshot e lock invalidano la selezione, i conflitti annullano il batch. XPath usa una proiezione per voce con antenati, senza fratelli o altre voci. Regex non-backtracking rifiuta lookaround e backreference. Lo storico per ricerca a campi include i cinque campi standard, gli allegati testuali sono limitati a 4 MiB.
- **Verifiche** — Completare la matrice in `ADVANCED_SEARCH.md` con test esistenti e aggiungere solo i casi mancanti. Verificare pagine di ritorno, query modificata, lock, conflitto e pulizia dei dati esclusi dai risultati.
- **Definition of Done** — Ogni combinazione documentata ha evidenza automatica, input invalidi non rendono il vault read-only, le selezioni obsolete vengono invalidate e i batch sono atomici. Registrare esplicitamente le differenze XPath/regex e verificare i casi rappresentabili con KeePass.
- **Dipendenze** — KeePass per confronto dei casi compatibili. Il documento sintetico e i limiti anti-DoS restano attivi.

### 4. Tastiera e accessibilità

- **Requisiti** — Navigazione da tastiera, focus e selezione visibili, nomi accessibili localizzati, scorciatoie, colonne per vault, contrasto e DPI in entrambe le UI.
- **Prove presenti** — `AvaloniaWorkspaceTests`, `ImportAndSettingsTests.EntryColumnWidthsArePersistedOnlyForBoundedVaultKeys`, `SQLitePass.UI.Verification`, `KEYBOARD_ACCESSIBILITY.md`; 1.620 layout WPF simulati.
- **Esito** — Verifiche automatiche completate per nomi localizzati, focus, selezione, colonne e contrasto. Restano le prove fisiche con tecnologie assistive, contrasto e DPI nativi indicate nella guida.
- **Verifiche** — Test headless di focus/shortcut e nomi, verifier WPF, test localizzazione e persistenza. Matrice manuale Windows/Linux con procedura e risultato atteso in `KEYBOARD_ACCESSIBILITY.md`.
- **Definition of Done** — Tutte le verifiche automatizzabili passano, i difetti riprodotti sono corretti e la matrice distingue esiti simulati e prove fisiche ancora da eseguire.
- **Dipendenze** — Sessioni Windows/Linux con screen reader, impostazioni di contrasto e DPI reali.

## Fase 2

### 5. KDBX 3.x/4.x

Per il batch KDBX il perimetro di verifica comprende cinque punti finiti.

1. Verificare lettura e scrittura 3.1, 4.0 e 4.1 con AES-256, ChaCha20 e Twofish, AES-KDF e Argon2d/id v1.3, password e file chiave nei profili consentiti.
2. Rifiutare header duplicati o sconosciuti, lunghezze invalide e parametri KDF fuori limite prima della derivazione.
3. Preservare l’ordine dei valori protetti e rifiutare riferimenti binari invalidi e chiavi duplicate invece di perdere dati.
4. Classificare ogni proprietà del contratto dati come conservata, rifiutata o perdita riportata, comprese date allegati e storico oltre limite.
5. Eseguire fixture indipendenti, round-trip e prove di apertura con KeePass 2.60 e 2.61.1 disponibili, conservando i limiti di memoria e dimensione.

- **Requisiti** — Lettura/scrittura 3.1 e 4.x supportati, cifrari e KDF dichiarati, autenticazione, metadati e riferimenti, report delle perdite.
- **Prove presenti** — `SQLitePass.Kdbx`, `KdbxImportService`, `KdbxExportService`, `KdbxImportTests`, `KdbxExportTests`, fixture KeePass 2.62/2.61.1. AES-KDF, Argon2d/id e profili espliciti sono disponibili.
- **Residuo** — Inventariare ogni campo KDBX letto, conservato, rifiutato o ignorato, inclusi campi header/XML sconosciuti, date allegati e cronologia oltre limite. Verificare che ogni perdita abbia un codice di report e che KDF/cifrari sconosciuti siano rifiutati prima della derivazione.
- **Verifiche** — Round-trip 3.1/4.0/4.1 per profili supportati, fixture indipendenti, test di limiti KDF, autenticazione, corruzione e rifiuto senza modificare il vault.
- **Definition of Done** — Matrice dati completa con report o rifiuto per ogni perdita, test per ogni profilo e apertura con KeePass reale nelle due direzioni.
- **Dipendenze** — KeePass e fixture per ciascuna combinazione rappresentabile; nessuna promessa per algoritmi di plugin sconosciuti.

### 6. XML KeePass 1.x/2.x

- **Requisiti** — Parsing limitato senza DTD, esportazione atomica, report delle perdite, gestione di gruppi, storico, icone e Cestino nel formato capace di rappresentarli.
- **Prove presenti** — `KeePassXmlImport`, `KeePassXml1Import`, `KeePassXmlExportService`, `KeePassXml1ExportService`, test XML e fixture file-based.
- **Residuo** — L’import XML attivo e quello del Cestino possono essere due transazioni. Rendere atomico l’intero import e verificare rollback, annullamento e conflitto. Rendere esplicite nel report le perdite dei campi non rappresentabili in XML 1.x.
- **Verifiche** — Fallimento nella seconda parte, collisioni di icone, file troncati, DTD, limiti, output preesistente e round-trip con KeePass.
- **Definition of Done** — Nessun import parziale pubblicato in caso di errore, nessuna perdita silenziosa e fixture 1.x/2.x con test di scambio e rollback.
- **Dipendenze** — File XML sintetici e KeePass reale per scambio indipendente. XML resta in chiaro e richiede conferma.

### 7. HTML, TXT e stampa

- **Requisiti** — Anteprima, campi e ambito espliciti, avviso e consenso per password in chiaro, output atomico e pulizia temporanei.
- **Prove presenti** — `VaultPrintReportTests`, `PRINT_REPORTS.md`, report Core, dialogo WPF e percorso spooler Avalonia.
- **Residuo** — Verificare annullamento/errore dello spooler, pulizia dei temporanei e parità di contenuto tra anteprima ed esportazione. Stampa fisica resta da verificare.
- **Verifiche** — Test automatici di rendering, escaping, destinazione preesistente, consenso e cleanup. Prova fisica su Windows e Linux con dati sintetici.
- **Definition of Done** — Tutti i percorsi automatici passano; esito della stampa fisica registrato per sistema, driver e stampante oppure indicato come pendente.
- **Dipendenze** — Stampante o spooler configurato per la prova fisica.

### 8. Adapter di importazione

- **Requisiti** — Inventario nominativo dei formati elencati da KeePass, mapping verificato, rifiuto degli input ambigui e conservazione protetta dei dati non mappati.
- **Prove presenti** — `VaultFileImport`, `ExternalImportAdapterTests`, `GenericCsvImportTests`, `EXTERNAL_IMPORT_ADAPTERS.md` e fixture sintetiche file-based. Inventario iniziale in fondo al documento.
- **Residuo** — Per ogni formato non coperto, identificare formato reale, fixture e mapping prima di implementare l’adapter. Verificare import generico CSV e percorsi nativi già presenti. Mantenere aperti i formati per cui mancano specifiche o fixture verificabili.
- **Verifiche** — Per ogni adapter aggiunto, fixture sintetica con origine documentata, campi/gruppi, dati non mappati, limiti, input corrotto e transazione annullata.
- **Definition of Done** — Ogni formato dell’inventario ha implementazione verificata o impedimento specifico documentato. Un formato non verificato resta aperto.
- **Dipendenze** — Specifiche e fixture legittime dei prodotti sorgente. Nessun recupero di credenziali reali.

## Fase 3

### 9. Auto-Type e TCATO

- **Requisiti** — Associazioni, precedenza, scelta dei match ambigui, placeholder e input sicuro, conferme e fallback TCATO.
- **Prove presenti** — `AutoTypeTests`, `AutoTypeAssociationStorageTests`, `AutoTypeCandidateChoiceTests`, `AUTOTYPE_ASSOCIATIONS.md`, verifiche Windows/X11 e contratti clipboard.
- **Residuo** — Verificare TCATO nativo su Windows e X11/XWayland, target e clipboard sostituiti durante l’operazione, fallback e ripristino. Le opzioni CMD shell/elevated/document restano rifiutate per policy. Wayland nativo richiede un backend separato verificabile.
- **Verifiche** — Test automatici di ambiguità, perdita focus, input non valido e lease; prove native con applicazione bersaglio sintetica, testo ricevuto e clipboard finale verificati.
- **Definition of Done** — Contratti supportati verificati su entrambe le piattaforme, limiti nativi e di policy specificati, eventuale backend Wayland mantenuto aperto finché verificato.
- **Dipendenze** — Sessione grafica Windows/X11 e compositor Wayland per il relativo backend.

### 10. OTP e scostamento temporale

- **Requisiti** — TOTP/HOTP conformi RFC, URI/QR, contatore atomico, visualizzazione e copia, misura verificabile dello scostamento senza rete automatica.
- **Prove presenti** — `TimeOtpServiceTests`, `HmacOtpServiceTests`, `OtpAuthUriParserTests`, `OtpQrImageDecoderTests`, `AvaloniaTimeOtpDialogTests`, `OTP.md`.
- **Residuo** — Progettare confronto esplicito con un riferimento UTC fornito dall’utente, mostrarne differenza e incertezza, senza leggere segreti né contattare servizi. Definire limiti e comportamento per input non valido.
- **Verifiche** — Clock iniettato, differenze positive/negative, confini del periodo, input UTC invalido e test che la generazione predefinita resta invariata.
- **Definition of Done** — Indicazione locale verificabile con test deterministici, nessuna richiesta di rete e nessuna modifica implicita dell’orologio o del segreto.
- **Dipendenze** — L’utente deve disporre di un riferimento temporale affidabile per una misura reale.

### 11. Contratto Core browser

- **Requisiti** — Origine canonica, identità estensione, tab, TTL, conferma e ricontrollo prima della consegna. Il riempimento diretto completo resta una voce distinta del catalogo.
- **Prove presenti** — `BrowserFillAuthorization`, `BrowserOrigin`, `BrowserNativeMessageProtocol`, relativi test e `BROWSER_ORIGIN_CONTRACT.md`.
- **Residuo** — Verificare il contratto di richiesta/risposta e il collegamento al record autenticato, prevenire riuso e cambio origine/tab. Definire esplicitamente i requisiti esterni per estensione, host, packaging e percorso credenziali.
- **Verifiche** — Test di origine diversa, tab diversa, scadenza, replay, conferma negata e payload malformato. Nessuna credenziale nei messaggi di controllo o nei log.
- **Definition of Done** — Contratto Core bounded e testato con threat model aggiornato. Il catalogo del riempimento diretto resta mancante fino a integrazione reale e verifica browser.
- **Dipendenze** — Estensione e host nativi, permessi, packaging e revisione del protocollo per il riempimento effettivo.

## Inventario iniziale degli adapter

Fonte [KeePass Import / Export](https://keepass.info/help/base/importexport.html). Il catalogo effettivo va ricontrollato quando cambia la versione di riferimento. Le varianti CSV generiche richiedono mapping esplicito.

- Coperti con percorsi specifici o generici verificati: KeePass 1.x XML/CSV, KeePass 2.x XML, 1Password CSV, 1Password Pro/1PW TSV, Bitwarden JSON, CodeWallet TXT, Dashlane CSV, Enpass JSON, Google Chrome CSV, Keeper CSV, LastPass CSV, Mozilla Bookmarks JSON, Firefox Password Exporter CSV, Norton Identity Safe CSV, Password Safe XML.
- Da classificare con specifiche e fixture: KeePass 1.x KDB, Alle meine Passworte, Any Password, DataVault, DesktopKnox, FlexWallet, Handy Safe, Handy Safe Pro, Kaspersky Password Manager, KeePassX, Key Folder, mSecure, Network Password Manager, nPassword, PassKeeper, Passphrase Keeper, Password Agent, Password Depot, Password Exporter nelle varianti diverse dal CSV coperto, Password Keeper, Password Memory, Password Prompter, Password Saver, Passwords Plus, Passwort.Tresor, Personal Vault, PINs, Revelation, RoboForm, SafeWallet, Security TXT, SplashID, Steganos Password Manager, Sticky Password, True Key, TurboPasswords, VisKeeper, Whisper 32, ZDNet Password Pro.
- KeePass CSV e il CSV generico hanno parser propri. Le varianti non coperte restano da verificare con fixture dedicate. Nessun prodotto viene dichiarato completo per sola somiglianza del formato.
