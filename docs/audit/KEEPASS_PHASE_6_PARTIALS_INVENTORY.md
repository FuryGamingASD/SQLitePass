# Fase 6.5 · Inventario delle funzionalità parziali

**Inventario avviato da `f52eb29` · aggiornato dopo PR #284–#288, merge più recente `26e1032`; lotto F in PR #289 con CI verde.** Il baseline resta **33 complete, 14 parziali, 0 mancanti e 1 fuori ambito** su 48 marcature. I lotti A–E sono integrati. C aggiunge copia di un singolo campo personalizzato con picker senza valori, autenticazione e controllo revisione in WPF/Avalonia. D porta il generatore WPF alla preview multipla con servizio condiviso, qualità e profilo temporaneo derivato. E aggiunge un fixture login locale, test no-submit e regressioni URL per Cestino/destinazioni rifiutate. F allinea intestazioni ed escaping CSV al mapping KeePass e conserva gli alias in importazione. Le verifiche E2E con browser installati restano pendenti; nessuna installazione host/estensione è stata fatta. KeePass GUI CSV 2.61.1/2.62 non è osservata. La valutazione API Wayland non dichiara supporto nativo. Le Fasi 6.1 e 6.2 restano chiuse nel perimetro documentato. Per la 6.3 le sei aperture GUI KeePass restano pendenti. La 6.4 attende mandato e scelta del revisore.

Le prove automatiche e i riferimenti descrivono il baseline integrato in `26e1032`; la voce 4 include il lotto B, le voci 5, 6 e 14 includono il lotto C, la voce 7 include il lotto D, le voci 11–12 includono E, e la voce 13 include F locale. I criteri proposti mantengono autenticazione, controlli delle revisioni, sicurezza del Cestino, confini Core/storage/interchange e compatibilità Format 2. Una verifica esterna non sostituisce un requisito implementabile, e viceversa. Quando il catalogo usa un'espressione ampia come “altri oggetti”, “altre azioni” o “altri browser”, la scheda lascia esplicita la decisione di perimetro invece di assegnare un'interpretazione implicita.

## Inventario per voce

### 1 · Derivazione della chiave

- **Requisito KeePass** — derivazione configurabile e calibrabile per il database, con lettura e scrittura dei profili KDBX supportati. [Impostazioni database](https://keepass.info/help/v2/dbsettings.html) · [KDBX 4](https://keepass.info/help/kb/kdbx_4.html).
- **Presente** — i vault SQLitePass usano Argon2id configurabile in creazione e rotazione. Il boundary KDBX importa/esporta AES-KDF e Argon2d/Argon2id v1.0 e v1.3 entro limiti bounded. La rotazione applica i parametri selezionati.
- **Prove e file** — `SQLitePass.Core/Crypto/KdfParameters.cs`, `KdfCalibrationService.cs`, `CryptoEngine.cs`, `SQLitePass.Core/Services/KdbxImportService.cs`, `KdbxExportService.cs`, `KdfCalibrationTests`, `KdbxImportTests.ImportsAndExportsBothKeePassArgon2Versions`, `KdbxExportTests.UsesTheKeePassArgon2idKdfIdentifier`, matrice 3 profili × 2 versioni nel [rapporto KDBX](KEEPASS_PHASE_6_KDBX_REPORT.md).
- **Differenza residua** — la frase catalogo “altri KDF KeePass” non identifica un algoritmo ulteriore da aggiungere. È distinto il KDF nativo Format 2, attualmente Argon2id, dai KDF KDBX già accettati. Non c'è evidenza di un altro algoritmo integrato KeePass 2.62 oltre AES-KDF e Argon2.
- **Limiti e verifica esterna** — l'adozione di un nuovo KDF nativo può richiedere metadata autenticati, migrazione o una nuova versione del payload. Le aperture KeePass desktop 2.61.1/2.62 dei profili 3.1/4.0/4.1 restano pendenti in 6.3. La matrice automatica KeePassLib/Core è già stata eseguita e non va ripetuta senza una modifica.
- **Criterio oggettivo** — inventario degli algoritmi richiesti dalla versione KeePass in perimetro, test import/export per ciascuno, parametri malformati e limiti di risorse rifiutati prima della materializzazione, creazione/rekey/riapertura autenticata. Ogni eventuale modifica nativa deve preservare Format 2 o avere migrazione e rollback verificati.
- **Dipendenza, priorità e lotto** — priorità alta per la decisione di perimetro, non per aggiungere un algoritmo senza necessità dimostrata. Lotto A, insieme alle impostazioni database e ai default di protezione.

### 2 · Impostazioni specifiche del database

- **Requisito KeePass** — configurare metadata e default del database, incluse pulizia della cronologia per età, colore database e default di protezione in memoria.
- **Presente** — nome, descrizione, parametri Argon2id, nome utente, default Auto-Type radice, limiti cronologia, manutenzione per età, policy cambio master key, `MaintenanceHistoryDays`, `Color` e i cinque flag globali `MemoryProtection` sono esposti o gestiti in WPF/Avalonia. Il dialogo precompila l’età e mantiene l’override esplicito. I default standard si applicano alle nuove voci compatibili. I valori vengono salvati da uno snapshot autenticato con controllo di revisione.
- **Prove e file** — `SQLitePass.Core/Models/VaultMetadata.cs`, `VaultDefaultsSnapshot.cs`, `SqliteStorageProvider.LoadVaultDefaultsSnapshotAsync`, `SQLitePass.Desktop/VaultWindow.Settings.cs`, `VaultDefaultsWindow.axaml.cs`, `SQLitePass.UI/Dialogs/VaultDefaultsDialog.xaml.cs`, `AvaloniaSettingsTests`, `AvaloniaHistoryMaintenanceTests.HistoryMaintenanceDialogDefaultsValidatesAndAcceptsAge`, `VaultSecurityTests.VaultDefaultsRejectsAStaleAuthenticatedMetadataRevision`, `NewStandardEntryDraftUsesTheVaultKeePassMemoryProtectionDefaults`, `HistoryMaintenanceZeroDaysRemovesPastRevisions`, `VaultMasterKeyChangePolicyTests`, test di template e test KDBX/XML. Debug/Release **1.135/1.135**, UI Verification Debug/Release **1.680**. Coverlet JSON **22.430/30.954 linee (72,5%)**, **14.105/23.936 branch raggiungibili (58,9%)**.
- **Differenza residua** — decisione separata su un eventuale KDF nativo oltre Argon2id. Non introdurre un algoritmo in assenza di un requisito KeePass 2.x aggiuntivo documentato.
- **Limiti** — default globali KeePass e protezione effettiva del processo .NET non sono equivalenti. I dati dei template, inclusi i vuoti intenzionali, devono prevalere sui default. I metadata opzionali vanno aggiunti senza alterare i vault Format 2.
- **Verifiche esterne** — round-trip KeePass desktop per i metadata che il profilo KDBX rappresenta. Il controllo GUI 6.3 verifica soltanto i valori effettivamente presenti nel fixture e non sostituisce test automatici per ogni setting.
- **Criterio oggettivo** — impostazioni valide e persistenti dopo chiusura/riapertura e rekey, test WPF/Avalonia, default applicati solo a nuove voci, draft da template invariato, soglia di manutenzione precompilata e override esplicito funzionante, KDBX/XML round-trip con test dei valori assenti.
- **Dipendenza, priorità e lotto** — priorità alta, indipendente dal mandato 6.4. Lotto A.

### 3 · Protezione selezionabile di altri campi e oggetti

- **Requisito KeePass** — `MemoryProtection` database-level per i cinque campi standard, con marker `ProtectInMemory` per campi personalizzati e binary. [Sicurezza](https://keepass.info/help/base/security.html) · [Database settings](https://keepass.info/help/v2/dbsettings.html).
- **Presente** — i cinque default globali si configurano in entrambe le UI e si applicano a nuove voci standard. I marker dei campi standard/custom sono scambiati da KDBX/XML. Il flag binary `Protected` dell’allegato è modificabile nei due editor e preservato da KDBX come protezione per la memoria del processo KeePass; è distinto dai cinque default e non garantisce protezione nel runtime .NET di SQLitePass. Template, campi vuoti intenzionali e voci preesistenti restano invariati. SQLitePass cifra il payload a riposo separatamente da questi marker.
- **Prove e file** — `SQLitePass.Core/Models/PwEntry.cs`, `EntrySerialization.cs`, `EntryBatchEditPatch.cs`, `EntryDraftFactory.cs`, `KdbxImportService.cs`, `KdbxExportService.cs`, `KeePassXmlImport.cs`, `KeePassXmlExportService.cs`, `EntryBatchEditTests.StandardFieldProtectionBatchSetsMarkersAndRejectsUnknownFlagsBeforeMutation`, `CustomFieldSetCanExplicitlyChangeProtectionOnExistingValues`, `EntryEditorCanChangeTheKeePassAttachmentProtectionMarker`, round-trip KDBX/XML, test template e `SQLitePass.UI.Verification`.
- **Differenza residua** — la voce storica “altri oggetti” non nomina ulteriori tipi oltre ai campi e binary modellati da KeePass. Il committente deve confermare se intende altro; non va inventato un marker su strutture senza un corrispondente KeePass.
- **Limiti** — i marker di interchange non garantiscono azzeramento di stringhe immutabili gestite da .NET. La protezione a riposo del vault resta attiva e non può essere indebolita per simulare la semantica in-memory di KeePass.
- **Verifiche esterne** — confrontare impostazioni e campi protetti con KeePass 2.61.1/2.62 per i profili eseguibili. La GUI KeePass è la verifica pendente di 6.3.
- **Criterio oggettivo** — per campi standard/custom e binary, test UI, serializzazione autenticata, import/export e riapertura distinguono marker persistito, cifratura a riposo e limiti del runtime. Eventuali nuovi oggetti richiedono un corrispondente campo KeePass e una decisione esplicita prima di implementare.
- **Dipendenza, priorità e lotto** — dipende dalla decisione D2 in chiusura. Lotto A insieme ai default database.

### 4 · Ricerca globale e avanzata

- **Requisito KeePass** — ricerca a termini, esclusioni, campi, regex e XPath sul DOM XML KeePass del database, con contesto di gruppi e voci. [Ricerca KeePass](https://keepass.info/help/base/search.html).
- **Presente** — WPF e Avalonia espongono campi standard, gruppo, percorso, UUID, icone, colori, date, URL override, dati personalizzati e impostazioni dei gruppi. XPath 1.0 applica i campi selezionati a una proiezione limitata alla voce corrente e agli antenati. Password, valori protetti, cronologia e dati degli allegati richiedono selezione esplicita. Regex usa `NonBacktracking` e timeout di 200 ms. Test permanenti esercitano nove esempi della guida KeePass, inclusi `kp:string-compare` e i casi di icona, date, custom field, allegato, colore, tag, cronologia e note gruppo.
- **Prove e file** — `SQLitePass.Core/Services/EntrySearchMatcher.cs`, `EntryXPathContext.cs`, `EntryXPathMatcher.cs`, `SQLitePass.Core/Models/EntrySerialization.cs`, `SQLitePass.Core/Database/VaultBrowsing.cs`, entrambe le finestre `AdvancedSearchDialog`, `AdvancedEntrySearchTests`, `EntryXPathFunctionTests`, `LocalizationTests`, `AvaloniaVaultTests` e verifier UI. La prova `SearchOnlyPasswordOverrideUrlAndCustomDataAreRemovedFromNonGridResults` è stata prima eseguita sul comportamento precedente e ha riprodotto il ritorno della password; la pulizia è ora verificata per password, override URL e dati personalizzati. `SearchProfilesPreserveNewFieldFlagsAndLegacyDefaults` verifica il matching in modalità semplice dei sette campi aggiuntivi.
- **Differenza residua** — XPath non vede gruppi fratelli o altre voci nello stesso documento. Conteggi, posizioni e assi basati su questi nodi possono differire dal DOM completo KeePass. Il motore regex rifiuta lookaround e backreference.
- **Limiti tecnici, sicurezza e formato** — documento per voce, catena fino a 64 livelli, 16.384 valori, 8.388.608 unità UTF-16 di testo totale, 6.291.456 unità UTF-16 per valore, 256 revisioni, 256 campi personalizzati e 4 MiB di byte per allegato. I contenuti binari selezionati entrano in XPath come Base64. Il superamento dei limiti produce errore di input senza rendere il vault in sola lettura. I dati temporanei di ricerca vengono rimossi prima del risultato. Il vault non cambia e Format 2 rimane compatibile.
- **Verifiche esterne** — restano sei prove KeePass desktop su 2.61.1 e 2.62 con KDBX 3.1, 4.0 e 4.1. `Verify-KeePassSearchFieldsInterop.ps1` e `Verify-KeePassXPathInterop.ps1` richiedono KeePass.exe e dati sintetici. Le prove GUI non sono state eseguite in questa sessione.
- **Criterio oggettivo** — copertura automatica dei nove esempi ufficiali, proiezione con selezione esplicita, limiti rifiutati, dati di ricerca non restituiti, dialoghi WPF/Avalonia e localizzazioni; esecuzione dei due verifier su entrambe le versioni desktop in 6.3. La differenza sui fratelli resta esplicitamente fuori dalla compatibilità dichiarata finché non viene fornita una decisione precisa.
- **Dipendenza, priorità e lotto** — priorità media dopo il lotto A. Lotto B, separato da clipboard e drag. Le prove Core e UI del lotto sono automatizzabili; la matrice KeePass GUI resta esterna.

### 5 · Clipboard multi-campo

- **Requisito KeePass** — copiare i campi entry selezionabili nel clipboard e consentire flussi temporanei di utilizzo. KeePass documenta copia di campi oltre username e password. [Using stored passwords](https://keepass.info/help/base/usingpws.html).
- **Presente** — WPF e Avalonia copiano titolo, username, password, URL e note con timeout configurabile e lease fail-closed. OTP, generatore e Auto-Type hanno flussi distinti.
- **Prove e file** — `SQLitePass.Desktop/VaultWindow.Clipboard.cs`, `SQLitePass.UI/Services/ClipboardCoordinator.cs`, `SQLitePass.Desktop/Services/SessionClipboard.cs`, `AvaloniaWorkspaceTests.ClipboardLeaseOwnershipMovesBetweenVaultWindowsWithoutClearingNewerText`, casi clipboard in `AvaloniaVaultTests`, `NativeClipboardVerification` e verifier WPF.
- **Differenza residua** — la copia di un campo personalizzato è ora disponibile con scelta esplicita e lettura singola, verificando anche l'ascendenza autenticata per respingere discendenti del Cestino in una sessione concorrente. I campi personalizzati non sono trascinabili dalla griglia e OTP resta un'azione clipboard separata. Il catalogo non tratta quei flussi come drag.
- **Limiti** — Windows rifiuta lease non sicuri e conserva i vincoli sui formati supportati. Linux X11 rileva i manager noti e fallisce chiuso. L'app non può controllare cronologia, sincronizzazione o consumer non riconosciuti.
- **Verifiche esterne** — sessioni Windows e Linux desktop reali, ricezione e scadenza con manager clipboard, conservazione di contenuti esterni e prove su applicazioni riceventi. La matrice sintetica propone Notepad/LibreOffice Writer e GNOME Text Editor/Kate nei rispettivi display path. La CI attuale copre i probe specifici Windows/X11/XWayland, non ogni manager.
- **Criterio oggettivo** — lista dei comandi supportati, test per campo e client, nessuna cancellazione di clipboard sostituita da terzi, ripristino/cleanup secondo contratto, fail-closed invariato e target sintetici verificati.
- **Dipendenza, priorità e lotto** — priorità alta per i campi segreti. Lotto C insieme al drag e alla protezione dalla cattura, mantenendo i criteri separati per ciascuna superficie.

### 6 · Trascinamento esterno dei campi

- **Requisito KeePass** — trascinare i campi di una voce verso altre finestre. [Using stored passwords](https://keepass.info/help/base/usingpws.html).
- **Presente** — titolo, username, password, URL e note partono dalle celle visibili della griglia. La password richiede rivelazione esplicita e non è trascinata mascherata. L'identificatore interno mantiene lo spostamento verso gruppi. Custom fields e OTP hanno un'azione di copia, non sono inclusi nel drag.
- **Prove e file** — `SQLitePass.Desktop/VaultWindow.DragDrop.cs`, `SQLitePass.UI/MainWindow.xaml.cs`, `docs/EXTERNAL_FIELD_DRAG.md`, i test desktop coprono l'interazione interna, mentre non è presente un ricevente di terze parti persistente nella suite.
- **Differenza residua** — va misurato il percorso verso applicazioni riceventi per tutti i cinque campi drag ammessi. La copia custom-field non aggiunge una cella visibile e OTP è effimero, quindi restano azioni clipboard distinte.
- **Limiti** — i consumer OS possono trattenere plaintext. SQLitePass non può revocare un payload già consegnato. Wayland nativo resta non supportato e non va trattato come XWayland.
- **Verifiche esterne** — matrice di receiver Windows e Linux/X11/XWayland con valori sintetici, inclusi toolkit diversi e passaggio password solo dopo reveal. I receiver proposti sono elencati in `docs/EXTERNAL_FIELD_DRAG.md`. Wayland richiede una decisione e un backend verificabile.
- **Criterio oggettivo** — test di consegna per ogni campo ammesso, payload privo di campi aggiuntivi, lock/sessione obsoleta rifiutati, reveal richiesto per password, drop interno invariato, limiti dei receiver documentati.
- **Dipendenza, priorità e lotto** — dipende dalla lista di campi e receiver D4. Lotto C.

### 7 · Generatore di password

- **Requisito KeePass** — profili, set/caratteri, pattern, generazione automatica per nuove voci, profilo derivato, qualità stimata e preview di più risultati. [Password generator](https://keepass.info/help/base/pwgenerator.html) · [qualità stimata](https://keepass.info/help/kb/pw_quality_est.html).
- **Presente** — Core condivide profili, pattern, campionamento uniforme, unicità, esclusioni, profilo temporaneo derivato e preview bounded fino a 50 risultati o al timeout dopo almeno due. WPF e Avalonia offrono selezione multipla, qualità individuale e media. Il profilo derivato usa la password corrente dell'editor e non viene persistito senza salvataggio esplicito.
- **Prove e file** — `SQLitePass.Core/Services/PasswordGenerator.cs`, `PasswordGeneratorPreview.cs`, `PasswordPatternGenerator.cs`, `SQLitePass.Tests/PasswordGeneratorPreviewTests.cs`, `PasswordPatternGeneratorTests.cs`, `AvaloniaPasswordGeneratorTests`, `SQLitePass.UI/Dialogs/PasswordGeneratorDialog.xaml.cs`, `SQLitePass.Desktop/PasswordGeneratorDialog.axaml.cs`, `SQLitePass.UI.Verification/GeneratorVerification.cs`.
- **Differenza residua** — le passphrase offerte da plugin KeePass non fanno parte del generatore integrato. Le differenze di distribuzione e selezione restano descritte nel manuale del generatore.
- **Limiti** — qualità è una stima e non certifica resistenza. La generazione deve restare su RNG crittografico. Le preferenze di profilo non devono contenere password generate.
- **Verifiche esterne** — confronto dei comportamenti osservabili del generatore KeePass 2.61.1/2.62 con fixture sintetiche. Non è necessario ripetere la matrice KDF.
- **Criterio oggettivo** — stesso servizio Core bounded in WPF/Avalonia, annullamento dei calcoli obsoleti, qualità compatibile col contratto documentato, scelta esplicita del risultato e test UI/Core per profili, derivazione, pattern, distribuzione e nuova voce/template.
- **Dipendenza, priorità e lotto** — priorità media. Lotto D con Auto-Type, TCATO e invocazione globale, in un batch coerente sulle operazioni di accesso.

### 8 · Auto-Type

- **Requisito KeePass** — sequenze, associazioni finestra, placeholder, tasti, ritardi, scelta tra candidati e modalità di esecuzione dei comandi. [Auto-Type](https://keepass.info/help/base/autotype.html) · [placeholder](https://keepass.info/help/base/placeholders.html).
- **Presente** — sequenze/ereditarietà, campi custom e group context, placeholder documentati, picker bounded, codici tasto, escape, modificatori, process/window checks, conferma, timeout e target recheck. `{CMD}` è limitato al processo diretto allowlisted `M=C`.
- **Prove e file** — `SQLitePass.Core/Services/AutoTypeService.cs`, `SQLitePass.Desktop/VaultWindow.AutoType.cs`, input Windows/X11 e `NativeAutoTypeVerification`, `AutoTypeTests`, `AutoTypeAssociationStorageTests`, `AutoTypeCandidateChoiceTests`, `AutoTypeCandidateAggregatorTests`.
- **Differenza residua** — KeePass shell/elevated/document command modes non sono supportati. La policy corrente vieta shell, elevazione e apertura documenti. Il catalogo non rileva altri placeholder KeePass 2.x fuori dal contratto bounded.
- **Limiti** — eseguire shell o processi privilegiati amplia in modo sostanziale la superficie di comando e non è compatibile con le istruzioni attuali. Conservare conferma e verifiche del target.
- **Verifiche esterne** — la GUI KeePass 2.61.1/2.62 resta parte delle sei prove KDBX per i dati di sequenza. La compatibilità di input nativo è distinta dai test unitari.
- **Criterio oggettivo** — mantenere test di accettazione/rifiuto per ogni placeholder e command mode, nessun invio dopo lock, target cambiato o record in Cestino, test nativi Windows e Linux supportato. Le modalità vietate restano rifiutate e documentate finché la policy non cambia.
- **Dipendenza, priorità e lotto** — sicurezza alta. Lotto D con generatore, TCATO e hotkey. Nessuna implementazione delle modalità vietate sotto la policy corrente.

### 9 · Offuscamento Auto-Type a due canali

- **Requisito KeePass** — ricostruire il testo intrecciando clipboard e input tastiera tramite `DataTransferObfuscation`. [TCATO](https://keepass.info/help/v2/autotype_obfuscation.html).
- **Presente** — Windows usa un lease clipboard con owner della finestra, supporta solo formati testuali, imposta i flag di privacy, pulisce il frammento e ripristina la clipboard se conserva la proprietà. X11/XWayland richiede selection vuota e assenza di manager noto, verifica proprietario/transfer identity e usa KDE sensitive-data hint. Fallback tastiera standard.
- **Prove e file** — `SQLitePass.Core/Services/AutoTypeObfuscationSplit.cs`, `SQLitePass.Desktop/Services/WindowsSensitiveClipboard.cs`, `X11SensitiveClipboard.cs`, `NativeAutoTypeVerification.cs`, casi TCATO di `AutoTypeTests`, verifier Windows/XWayland/Clipman.
- **Differenza residua** — altri desktop e Wayland nativo non hanno backend, la gara X11 tra controllo iniziale e assegnazione è documentata. KeePass desktop non è stato provato. Il portal RemoteDesktop consente input tastiera autorizzato ma non espone l'identità della finestra destinataria necessaria ai controlli attuali.
- **Limiti** — X11 non offre compare-and-set atomico della selezione. Manager non identificati restano un rischio esplicito. Non bloccare l'UI su D-Bus.
- **Verifiche esterne** — test KeePass GUI 2.61.1/2.62, sessioni X11/XWayland reali con manager assente e presente. La disponibilità del portal va provata su compositor e versioni precisi. Nessun input diretto non autorizzato è candidato.
- **Criterio oggettivo** — acquisizione sessione, testo sintetico ricevuto, clipboard ripristinata o selezione finale vuota in base al backend, sostituzione esterna mai cancellata, fallback sicuro e prova di sessione acquisita.
- **Dipendenza, priorità e lotto** — priorità alta. Lotto D con Auto-Type.

### 10 · Hotkey globale Auto-Type

- **Requisito KeePass** — invocare l'Auto-Type globale per il target attivo e scegliere tra candidati compatibili. [Auto-Type](https://keepass.info/help/base/autotype.html).
- **Presente** — WPF Windows e Avalonia Windows/X11 registrano `Ctrl+Alt+A`. Il proprietario attivo aggrega vault sbloccati, disambigua UUID/revisioni uguali e ricontrolla target, sessione e revisione.
- **Prove e file** — `SQLitePass.Desktop/Services/WindowsAutoTypeHotkey.cs`, `X11GlobalAutoTypeHotkey.cs`, `AutoTypeCandidateAggregatorTests`, `NativeWorkspaceVerification`, `MultiVaultVerification`.
- **Differenza residua** — backend Wayland nativo non implementato. La GlobalShortcuts portal è una via possibile per la hotkey con interazione del desktop, ma non è stata integrata o verificata. Il listener X11 rifiuta display remoti e fallisce chiuso se il grab non è disponibile.
- **Limiti** — backend global shortcut dipende da ambiente/compositor e autorizzazioni. Non deve esporre voci tra sessioni bloccate o vault non posseduti.
- **Verifiche esterne** — test di hotkey su desktop Windows e X11 reale. Per Wayland servono prove portal su GNOME/KDE versionati e una matrice compositor/backend. La CI XWayland non prova Wayland nativo.
- **Criterio oggettivo** — in ogni backend dichiarato supportato, hotkey acquisita o fallimento osservabile, una sola invocazione, scelta non ambigua, ricontrollo sessione/revisione e lock indipendente fra vault.
- **Dipendenza, priorità e lotto** — dipende dalla decisione D5. Lotto D.

### 11 · Riempimento diretto browser

- **Requisito di prodotto** — riempire campi web con autorizzazione esplicita, origine esatta e nessun submit. Il direct fill è un'aggiunta SQLitePass, separata dal broker non-segreto Core #254 e dalle sequenze Auto-Type KeePass.
- **Presente** — Avalonia, estensione Chromium MV3 e host nativo Chrome/Edge su Windows/Linux. L'utente avvia, sceglie una voce e conferma nell'app, origine/tab/entry/revision vengono ricontrollati. Il form riempie solo controlli visibili, enabled e non ambigui e non invia.
- **Prove e file** — `SQLitePass.Desktop/VaultWindow.BrowserFill.cs`, `BrowserDirectFillPipeServer.cs`, `BrowserDirectFillProtocol.cs`, `BrowserDirectFillProtocolTests`, `BrowserDirectFillPipeServerTests`, `BrowserFillAuthorizationBrokerTests`, test UI dialogo, `browser/extension/test/secure-fill.test.js` e `browser/e2e/synthetic-login.html`.
- **Differenza residua** — E2E Chrome/Edge installati, install/upgrade del host/estensione e distribuzione store non eseguiti. Il fixture localhost è sintetico e il test Node non è una prova browser. Firefox, Safari e il client WPF non sono supportati.
- **Limiti e decisione** — mantenere un perimetro esplicito per browser, OS, client e modalità di distribuzione. Un contratto Core senza segreti non prova il riempimento diretto. Non pubblicare host o estensioni senza autorizzazione.
- **Verifiche esterne** — Chrome e Edge installati su Windows e Linux, permessi, connessione host, form omonimi, redirect, cambio tab/origine, lock, installazione/aggiornamento. La procedura sintetica è in `docs/BROWSER_FORM_FILL.md`; nessuna combinazione è stata osservata in questo lotto. Firefox/Safari e WPF richiedono decisione e lotti separati.
- **Criterio oggettivo** — matrix E2E per ogni browser dichiarato, nessun invio automatico, rifiuto di origine/tab/revisione cambiati, lock chiude host e buffer ripuliti, procedura install/upgrade documentata.
- **Dipendenza, priorità e lotto** — dipendenza da D6 per l'ampiezza oltre Chrome/Edge Avalonia. Lotto E con URL overrides. Nessuna confusione con #254.

### 12 · Override URL

- **Requisito KeePass** — override per voce e schema, placeholder URL e scelta di handler/browser. L'originale ammette anche `cmd://` e protocolli applicativi. [URL KeePass](https://keepass.info/help/base/autourl.html).
- **Presente** — override per-entry e schema in settings locali, placeholder `{BASE}` e componenti, riferimenti e contesto gruppo risolti nello stesso snapshot autenticato. L'apertura chiede conferma.
- **Prove e file** — `SQLitePass.Core/Services/EntryUrlService.cs`, `UrlSchemeOverrides.cs`, `SQLitePass.Core/Database/VaultBrowsing.cs`, `SQLitePass.Desktop/VaultWindow.EntrySurface.cs`, `EntryUrlServiceTests`, `EntryUrlStorageTests`, test di impostazioni Avalonia e round-trip KDBX/XML.
- **Differenza residua** — handler `cmd://` e browser executable placeholders restano esclusi. Test permanenti verificano rifiuto di `cmd://`, file/javascript, FTP, credenziali incorporate, revision stale e gruppi Cestino. La policy impone HTTP/HTTPS e conferma.
- **Limiti** — i parametri possono contenere dati sensibili e l'app ricevente può conservarli. Non salvare credenziali dentro regole globali. La sicurezza attuale vieta di rilassare il filtro di scheme per inseguire la compatibilità KeePass.
- **Verifiche esterne** — KeePass GUI 2.61.1/2.62 per i round-trip del campo, e browser HTTP/HTTPS per le destinazioni ammesse. Le prove con applicazioni `cmd://` sono fuori dall'attuale policy.
- **Criterio oggettivo** — placeholder supportati espansi su snapshot autenticato, target mostrato prima dell'apertura, non-HTTP/S o credenziali rifiutati, regressioni di reference e Cestino, round-trip e manuale browser sulle sole destinazioni consentite.
- **Dipendenza, priorità e lotto** — sicurezza alta, nessun requisito per comandi sotto AGENTS. Lotto E insieme al direct fill.

### 13 · Export CSV KeePass

- **Requisito KeePass** — esportazione CSV interoperabile. L'help KeePass documenta colonne `Account`, `Login Name`, `Password`, `Web Site`, `Comments`. [Import/export](https://keepass.info/help/base/importexport.html).
- **Presente** — export streaming atomico e confermato. Le intestazioni standard sono `Account`, `Login Name`, `Password`, `Web Site`, `Comments`, nell'ordine KeePass documentato. `Group` porta il percorso quando selezionato. `SQLitePassCustomFields` include campi custom e marker di protezione con opt-in. L'export non include allegati/history.
- **Prove e file** — `SQLitePass.Core/Services/CsvFileExport.cs`, `ImportExportService.cs`, `KeePassCsvExportOptions.cs`, `CsvFileExportTests` verifica header, mapping standard, quoting, backslash, Unicode, newline, colonne optional, estensione custom, cancel e replace failure. Il test nuovo è stato eseguito in rosso sul codice precedente. L’importer SQLitePass conserva i vecchi alias.
- **Differenza residua** — la procedura automatica prova file e mapping internamente; l’importazione nel prodotto KeePass 2.61.1/2.62 non è osservata. `Group` e `SQLitePassCustomFields` sono colonne aggiuntive rispetto al profilo standard cinque-campi. Il custom extension può essere ignorato o conservato come singolo campo dal consumer.
- **Limiti** — CSV è plaintext. Allegati e history non hanno una rappresentazione nel profilo CSV dichiarato, `SQLitePassCustomFields` è un'estensione specifica e può essere ignorata da altre app.
- **Verifiche esterne** — importare CSV sintetici in KeePass 2.61.1 e 2.62 e controllare tutte le colonne essenziali, Group e custom extension come campo ignorato o conservato. Non riaprire KDBX matrix per questa prova.
- **Criterio oggettivo** — importer KeePass GUI accetta l'export nei due prodotti, mapping esplicito/standard documented, escaping multilinea/virgolette/Unicode, export atomico, consenso plaintext, destinazione protetta e colonne custom opt-in. Nessuna promessa per attachment/history.
- **Dipendenza, priorità e lotto** — priorità media. Lotto F dedicato all'export CSV e alla compatibilità CSV dichiarata.

### 14 · Protezione dalla cattura dello schermo

- **Requisito KeePass/di prodotto** — impedire o ridurre la cattura di finestre e dialoghi che mostrano segreti, nei limiti del backend e del sistema operativo.
- **Presente** — Windows chiama `SetWindowDisplayAffinity` con `WDA_EXCLUDEFROMCAPTURE` e ripiega su `WDA_MONITOR`. La preferenza viene applicata alle finestre WPF protette e alle finestre Avalonia gestite da `DesktopSession`. Il probe nativo controlla il flag della finestra principale e del dialogo impostazioni, abilitato e disabilitato. Linux non ha un backend.
- **Prove e file** — `SQLitePass.UI/Services/WindowSecurityService.cs`, `SQLitePass.Desktop/Services/DesktopSession.cs`, `SettingsDialog.xaml.cs`, `SettingsWindow.axaml.cs`, `VaultWindow.axaml.cs`, `NativeDesktopSessionVerification.VerifyCaptureAsync` e UI Verification per il picker custom WPF. La CI Windows del lotto C ha verificato il flag su vault e dialogo impostazioni. Non è stato acquisito uno screenshot e il test API non stabilisce il comportamento di ogni recorder.
- **Differenza residua** — screenshot/registrazioni reali Windows e backend Linux. La documentazione Mutter pubblica non espone un opt-out per finestra lato applicazione. Plasma 6.6 ha esclusione delle registrazioni con regole utente, ma la documentazione KWin esaminata non espone un setter app-level. Non basta per dichiarare un backend Linux.
- **Limiti** — il best-effort Windows non garantisce protezione da camera esterna, privilegi elevati o ogni API di cattura. X11 e i compositor Linux hanno capacità differenti. Un backend va dichiarato solo dopo test reali e senza promettere una garanzia assoluta.
- **Verifiche esterne** — screenshot/recorder Windows in una sessione desktop isolata, con toggle attivo/disattivo e valori sintetici. Per GNOME e KDE acquisire screenshot e stream reali su versioni precise e verificare l'effetto delle impostazioni utente. Nessun output di cattura è stato osservato in questo lotto.
- **Criterio oggettivo** — per ogni OS supportato, test enabled/disabled su finestra principale e dialoghi sensibili, cattura confrontata con il contenuto atteso, errori di API registrati senza dati e dichiarazione del limite backend. Linux resta non supportato se il backend non soddisfa queste prove.
- **Dipendenza, priorità e lotto** — priorità alta per la comunicazione onesta della protezione. Lotto C con clipboard e drag per ridurre le superfici di esposizione, mantenendo un gate OS specifico.

## Lotti esecutivi proposti

L'ordine è per rischio e dipendenze. I lotti comprendono un intero sottosistema e le rispettive verifiche, senza suddivisione in correzioni isolate.

| Ordine | Lotto | Voci | Risultato e chiusura proposta | Blocco separato |
| --- | --- | --- | --- | --- |
| A | Impostazioni e protezione del vault | 1–3 | **Integrato in PR #284, merge `a98ac32`.** UI e persistenza per `MaintenanceHistoryDays`, `Color`, cinque default `MemoryProtection`, marker binary, creazione, template, rekey, riapertura e KDBX/XML. | Decisione su KDF nativo oltre Argon2id e significato di “altri oggetti”; GUI KeePass 6.3 esterna |
| B | Contratto di ricerca bounded | 4 | **Integrato in PR #285, merge `2ba3815`.** XPath rispetta la selezione dei campi, con proiezione autenticata, limiti misurabili, pulizia dei dati temporanei, test dei nove esempi ufficiali e copertura WPF/Avalonia. Debug/Release 1.139/1.139, build Release senza warning, UI Verification 1.740 per configurazione, Coverlet JSON valida 22.566/31.121 linee e 14.211/24.118 branch raggiungibili. Il contesto per voce esclude fratelli e altre voci. | Confine XPath DOM/sibling e comparazione GUI con KeePass 2.61.1 e 2.62 |
| C | Superfici di trasferimento e cattura | 5, 6, 14 | **Integrato in PR #286, merge `46abb0c`.** WPF/Avalonia copiano un campo custom selezionato con autenticazione, revisione e ascendenza Cestino verificate; test di proiezione, stale revision, gruppo riciclato senza cambio revisione, picker e flusso UI. Standard-field drag mantiene il reveal della password. Windows CI verifica il capture-affinity flag su vault/settings, senza acquisire screenshot. Debug/Release 1.141/1.141, UI Verification 1.740 per configurazione, Coverlet 22.739/31.311 linee e 14.255/24.214 branch raggiungibili. | Receiver esterni e capture output reali non eseguiti. Linux non ha backend di cattura. KeePass GUI esterna |
| D | Generazione e input desktop | 7–10 | **Integrato in PR #287, merge `4aed63b`.** Preview multi-risultato bounded e stima di qualità condivise tra Core/WPF/Avalonia, profilo temporaneo derivato dal draft WPF. I controlli Auto-Type, TCATO e hotkey Windows/X11 restano invariati. Debug/Release 1.144/1.144, build Release senza warning, UI Verification 1.740 per configurazione, Coverlet 22.775/31.314 linee e 14.315/24.224 branch raggiungibili. | KeePass GUI; compositor/portal Wayland nativi; command modes vietati da AGENTS |
| E | Browser e navigazione URL | 11–12 | **Integrato in PR #288, merge `26e1032`.** Test URL per Cestino, schemi non ammessi e credenziali incorporate; fixture login sintetico localhost e controllo no-submit. Debug/Release 1.146/1.146, estensione Node 9/9. | E2E Chrome/Edge installati e lancio URL non osservati; perimetro Firefox/Safari/WPF e pubblicazione restano decisioni separate |
| F | Export CSV | 13 | **PR #289 con CI verde.** Cinque intestazioni ufficiali, escape KeePass per quote/backslash, alias CSV storici importabili, gruppo opzionale ed estensione custom opt-in. Test permanente rosso prima del fix, 58/58 mirati, Debug/Release 1.147/1.147, build Release zero warning, UI 1.740 e Coverlet JSON valida. Un failure I/O transitorio nel test storage Windows è passato al rerun. | KeePass GUI 2.61.1/2.62 non osservata; allegati/history non hanno campo CSV e l’estensione custom può essere ignorata |

I lotti A–E sono integrati; F è verificato localmente e attende PR/CI. Il Final Release Gate locale è passato nel perimetro previsto. Le 14 voci parziali restano tutte visibili nel catalogo fino all’integrazione delle relative prove e alla riconciliazione dei criteri. Un requisito si chiude solo dopo i criteri della rispettiva voce e il processo PR/CI/merge previsto in `AGENTS.md`. La 6.4 rimane in attesa di autorizzazione e non blocca la preparazione tecnica.

## Decisioni da chiedere al committente

1. Confermare se il vault nativo SQLitePass debba offrire un KDF nativo diverso da Argon2id, dopo l'elenco degli algoritmi KeePass inclusi nel perimetro. I profili KDBX già supportati restano separati.
2. Nominare esattamente gli “altri oggetti” per la protezione selezionabile. Il marker va applicato solo a strutture che KeePass modella come protette.
3. Confermare il confine XPath atteso, inclusi eventuali gruppi fratelli o voci diverse dalla corrente. La proiezione completa del database non è implicita per ragioni di privacy e memoria.
4. I campi personalizzati hanno ora una copia esplicita e revisionata; gli OTP restano flussi clipboard temporanei e il drag resta limitato alle cinque celle standard. Restano da approvare i sistemi/versioni dei riceventi esterni proposti in `docs/EXTERNAL_FIELD_DRAG.md` e l'eventuale richiesta futura di drag per custom fields o OTP.
5. Confermare se Wayland nativo è un requisito di piattaforma per TCATO e hotkey globale. Sotto il backend attuale resta non supportato. Lo scope di shell/elevated/document Auto-Type non è aperto finché AGENTS mantiene il divieto.
6. Definire il perimetro browser oltre Chrome/Edge Avalonia: Firefox, Safari, client WPF e pubblicazione agli store. Nessuna pubblicazione è autorizzata da questo piano.
7. La revisione API non ha trovato un opt-out per finestra lato applicazione nell'API Mutter pubblica. Plasma 6.6 offre regole utente per escludere una finestra dalle registrazioni, senza un setter app-level trovato nella documentazione KWin esaminata. Se la cattura Linux deve essere implementata, indicare le versioni di GNOME/KDE e i tool di screenshot/recording del criterio. Il best-effort Windows va mantenuto.

L'allineamento CSV può iniziare con l'audit esterno sintetico del mapping senza una decisione di sicurezza. La prova GUI KeePass per CSV è distinta dalle sei combinazioni KDBX di 6.3.

## Verifiche esterne residue

### KeePass desktop · Fase 6.3

Ambiente verificato il **30 dicembre 2026 alle 13:47 UTC**. La sessione Windows è interattiva, SessionId 1. Non è presente un’installazione KeePass o un processo `KeePass`, e non esiste `KeePass.exe` nel `PATH`. Gli archivi portatili ufficiali 2.61.1 e 2.62 sono stati scaricati dalla pagina KeePass, verificati per dimensione e SHA-256 e estratti in directory temporanee. Il tentativo dello strumento UI di avviare entrambi i binari è stato rifiutato dalla policy del prodotto prima dell’apertura di una finestra. KeePassXC non è un sostituto della prova richiesta.

| Profilo prodotto da SQLitePass | KeePass 2.61.1 | KeePass 2.62 |
| --- | --- | --- |
| KDBX 3.1 | Non eseguita | Non eseguita |
| KDBX 4.0 | Non eseguita | Non eseguita |
| KDBX 4.1 | Non eseguita | Non eseguita |

Procedura per un operatore Windows in una sessione controllabile, senza installare KeePass:

1. Checkout dello SHA candidato e restore locked con SDK 10.0.404. Build `SQLitePass.InteropVerifier` Release. Creare un nuovo vault e tre nuovi export con una password sintetica fornita esclusivamente via stdin. Usare `create-export <vault.sqlite> <nuovo-file.kdbx> --interop-payload --templates`, aggiungendo `--kdbx31` per 3.1, `--kdbx40` per 4.0 e nessun profilo aggiuntivo per 4.1. Ogni versione/profilo usa un file nuovo.
2. Eseguire i binari `KeePass-2.61.1/KeePass.exe` e `KeePass-2.62/KeePass.exe` estratti dagli archivi ufficiali verificati. Per ciascuna delle sei coppie, aprire il file export in KeePass desktop, autenticare con la password sintetica, controllare gruppi, Cestino, template, allegati, cronologia, campi protetti, riferimenti, configurazione OTP, sequenza di gruppo e icona 4.1. Registrare errori e avvisi. Evitare screenshot con valori. Se l’avvio viene bloccato dall’ambiente, non forzare policy e lasciare la combinazione pendente.
3. Se si salva il file, usare una copia nuova e verificare il risultato con il percorso di reimport Core. Annotare SHA codice, versione KeePass, profilo, SHA-256 file, esito, data, operatore e riferimento a evidenza redatta. Non allegare vault, password o log grezzi.
4. Non ripetere le letture KeePassLib/Core 6×2 già valide. Lasciare pendenti solo le combinazioni senza prova osservabile.

### Revisione indipendente · Fase 6.4

Il dossier resta in attesa della scelta e autorizzazione del committente. Non è stato incaricato un revisore, non è stato inviato materiale e non è stata sostenuta una spesa. La preparazione dei lotti e le verifiche automatiche possono proseguire senza anticipare tale incarico.

### Altre verifiche esterne note

- Browser Chrome/Edge installati, lifecycle host/estensione e installazione/upgrade pubblici per il direct fill. Nessun browser store è stato contattato o pubblicato.
- WebDAV con server reale, per versioni, lock class 2, ETag e concorrenza. È separato dalle prove offline di `WebDavVaultProviderTests`.
- Lettori di schermo e accessibilità native Windows/Linux, alto contrasto/DPI e session lock reali. La matrice UI simulata non vale come prova fisica.
- Stampanti fisiche Windows/Linux, e prodotti sorgente originali PassKeeper 1.2 e Steganos 2007.
- Clipboard manager, riceventi drag, cattura schermo Linux e Wayland nativo secondo i confini dichiarati per i rispettivi lotti.

## Ripristino della copertura Coverlet

Quattro esecuzioni Release Windows basate su `d8b0295` hanno completato **1.130/1.130** test ciascuna e prodotto ciascuna un report JSON valido dopo la deduplicazione delle copie byte-identiche. Ogni report contiene sei moduli e 284 file sorgente. L'ultima misura è **22.276/30.699 linee (72,6%)** e **13.992/23.810 branch raggiungibili (58,8%)**. Le quattro misure hanno variato tra 22.267–22.278 linee e 13.992–14.015 branch. Il confronto delle linee coperte mostra variazioni nei rami di timeout/annullamento CLI, retry di contesa backup, normalizzazione qualità password e gestione dell'errore della preview. I conteggi per esecuzione restano misure Windows tracciabili, non una baseline cross-platform o una soglia. La variazione va investigata prima di una baseline.

La serializzazione JSON aggira il carattere XML di controllo `0x01` che interrompeva il formatter Cobertura per nomi generati Avalonia/XAML. Il lotto 6.5 cambia `scripts/Invoke-CoreTests.ps1` a `--collect 'XPlat Code Coverage;Format=json'`, aggrega linee univoche per modulo/file/numero e branch raggiungibili, deduplica i report byte-identici e fallisce se il test runner non produce un report nuovo o se il JSON è malformato. I test rimangono invariati e nessuna esclusione, filtro o gate percentuale viene introdotto. Il JSON resta nell'albero `artifacts/verification` archiviato da CI e non entra nei commit. Il confronto delle linee coperte ha localizzato variazioni in percorsi di timeout/annullamento CLI, retry per contesa di lease di backup, casi limite di normalizzazione qualità password e gestione dell'errore della preview. Sono percorsi sensibili a tempi o casi sintetici variabili, non report malformati. La loro variazione resta visibile e non viene assorbita in una baseline.

La misurazione finale locale del lotto A dopo la proiezione minima esegue **1.135/1.135** test e legge un nuovo report JSON valido con 6 moduli e 285 file sorgente. Risultato **22.430/30.954 linee (72,5%)** e **14.105/23.936 branch raggiungibili (58,9%)**. Rispetto all’ultimo report del baseline su `d8b0295`, il documento sorgente aggiunto e il delta di linee/branch vengono mostrati, senza percentuale minima: le linee passano da 72,6% a 72,5% e i branch da 58,8% a 58,9%. È una misura dello stesso runner Windows sul branch, non una baseline cross-platform. Prima della baseline attendibile servono artifact CI Windows/Linux e controllo della stessa aggregazione sui due report. Il run è archiviato in `artifacts/verification/phase6-5-a-coverage-projection-final-20261230-01` e non viene committato.

La misurazione locale del lotto C usa `scripts/Invoke-CoreTests.ps1` su Release e produce un JSON Coverlet valido con **22.739/31.311 linee (72,6%)** e **14.255/24.214 branch raggiungibili (58,9%)** nel run `artifacts/verification/phase6-5-c-coverage-20261230-02`. Rispetto al report B documentato sulla stessa workstation, le linee coperte aumentano di 173 su 190 linee totali aggiunte e i branch coperti di 44 su 96 branch raggiungibili aggiunti. Due run locali del lotto C hanno misurato rispettivamente 22.730/31.292 linee e 14.270/24.208 branch nel run `...-01`, quindi 22.739/31.311 linee e 14.255/24.214 branch nel run `...-02`. La variazione tra run è +9 linee coperte su +19 totali e -15 branch coperti su +6 totali. Entrambi sono report Windows validi; la variazione conferma che il delta è descrittivo e non una baseline cross-platform o un gate percentuale. Il report JSON e i risultati TRX restano artefatti ignorati.

La misura locale del lotto D usa lo stesso script in Release e produce JSON valido: **22.775/31.314 linee (72,7%)** e **14.315/24.224 branch raggiungibili (59,1%)** nel run `artifacts/verification/phase6-5-d-coverage-20261230-01`. Rispetto al run C 2 cambiano di +36 linee coperte/+3 linee totali e +60 branch coperti/+10 totali. È una differenza descrittiva della copertura del candidato su Windows. Non è una baseline cross-platform, soglia o gate. Sono stati mantenuti tutti i moduli e i branch raggiungibili senza filtri o esclusioni.

La misura locale del lotto E usa PowerShell 7 e lo stesso collector JSON in Release. Il nuovo report è valido: **22.771/31.314 linee (72,7%)** e **14.319/24.224 branch raggiungibili (59,1%)** nel run `artifacts/verification/phase6-5-e-coverage-20261230-01`. Il report include tutti i moduli e i branch raggiungibili, senza esclusioni, filtri o gate. La suite collegata passa **1.146/1.146**. Rispetto al run D i numeri descrivono questa esecuzione Windows e non sono una soglia di regressione.

La misura locale del lotto F usa lo stesso collector JSON in Release. Il report è valido: **22.778/31.324 linee (72,7%)** e **14.311/24.222 branch raggiungibili (59,1%)** nel run `artifacts/verification/phase6-5-f-csv-coverage-20261230-01`. La suite collegata passa **1.147/1.147**. Non sono stati esclusi moduli o branch raggiungibili, e non è stata applicata una soglia. Le differenze rispetto al run E dipendono da questa esecuzione Windows e non sono un gate di regressione cross-platform.

Per la chiusura di ogni lotto restano necessari report reali Windows e Linux CI archiviati come artifact quando previsti dalla CI, suite invariata e confronto manuale dell'aggregazione con il modello Coverlet. La misura Windows del lotto D è locale, ripetibile e tracciabile, ma non sostituisce il risultato del branch PR e non viene presentata come misura cross-platform.
