# Piano verificabile delle Fasi 1–3

Base della revisione iniziale `dd9681e`, PR #237–#244 integrate. Le undici voci aggregate sono state riconciliate con #245–#256, fino a `main` `2a7dae7`. #237 e #238 sono riesaminate sulle prove integrate, senza riaprire requisiti già soddisfatti. La Fase 1 è completa per i requisiti automatizzabili; restano solo i controlli fisici di accessibilità descritti nella guida. #256 è integrata e i check Windows/Linux, Analyze C#, Semgrep e Assemble sono passati; CodeQL è neutro per la configurazione storica e l’attestazione è stata saltata dal workflow. Le prove esterne conservano il proprio esito effettivo.

Ordine vincolante: Fase 1, Fase 2, Fase 3. Multi-vault simultaneo, sincronizzazione, plugin, trigger e CLI sono sospesi. Il cambio vault di #244 mantiene una sola sessione. Ogni branch deve indicare prima della modifica la voce e le prove di chiusura. Una PR comprende l’intero sottosistema coerente.

## Fase 1

### 1. Tag, icone, gruppi e cronologia

- **Requisiti** — Tag propri ed ereditati, icone standard e personalizzate di voci e gruppi, metadati e navigazione di radice/Cestino, gerarchie eliminate, cronologia con ripristino e limiti per voce.
- **Prove presenti** — #235–#237 e #245; `VaultSecurityTests.HistoricalOnlyIconSurvivesMaintenanceRestoreAndInterchange`, `VaultSecurityTests.MissingHistoricalIconRejectsImportAndKdbxExport`, `AvaloniaVaultTests.SharedEditorRecoversAnEncryptedRevisionWithAttachmentAndCustomFields`, `RecycleHierarchyTests`, test KDBX/XML e `ENTRY_HISTORY_RETENTION.md`. Nel test d’inventario il riferimento corrente è vuoto e l’UUID esiste soltanto nello snapshot storico. Il report conta un riferimento, la rimozione manuale e il pruning per età lo saltano, KDBX/XML esportano e reimportano catalogo e riferimento. Il test UI ripristina la revisione e verifica l’icona recuperata.
- **Esito** — Completa. L’inventario usa una proiezione limitata a identità, gruppo, revisione e UUID delle icone. Non materializza password, allegati o campi personalizzati. L’import KDBX/XML valida anche gli UUID storici.
- **Verifiche** — Completate nei test citati: inventario con riferimenti solo storici, rimozione manuale e per età, ripristino UI, round-trip KDBX/XML, rifiuto degli UUID mancanti e proiezione senza password/allegati. KeePass 2.61.1.0 ha verificato il confine di navigazione gruppi/Cestino #237; l’icona storica è esercitata nei due serializer/importer automatizzati.
- **Definition of Done** — Soddisfatta da #245 e dalle verifiche rilanciate: tutti i riferimenti di voce, gruppi e revisioni impediscono la rimozione; le revisioni restano ripristinabili; test di regressione e sicurezza verdi; scambio KDBX/XML automatizzato; catalogo e scaletta aggiornati. KeePass 2.61.1.0 ha verificato la navigazione dei gruppi/Cestino #237; il caso di icona storica è verificato tramite i serializer/importer del repository.
- **Dipendenze** — KeePass installato per il controllo indipendente; conservare la compatibilità Format 2.

### 2. Template e default

- **Requisiti** — Gruppo modelli univoco, creazione indipendente, default utente del vault e regole Auto-Type/ricerca ereditate dai gruppi, generatore automatico locale opzionale.
- **Prove presenti** — #238; `EntryTemplateTests.DraftCopiesCompleteTemplateWithNewIdentitiesAndDoesNotSaveOnCancel`, `TemplateAndDuplicateDoNotReuseTheSourceKeePassUuid`, `NewDraftUsesOnlyTheSelectedGeneratorProfile`, `KdbxRoundTripPreservesTemplatesGroupAndXmlWritesItsUuid`, `VaultDefaultUserNameTests`, `AutoTypeAssociationStorageTests` e `Verify-KeePassRealInterop.ps1 -RequireTemplates`. KeePass 2.61.1.0 ha verificato gruppo e voce sintetica.
- **Esito** — Completa con #238. Il template prevale sui default anche quando un campo è vuoto; copie e template ricevono UUID nuovi; il profilo generatore automatico riguarda le nuove voci standard e non i template; i default Auto-Type e ricerca del gruppo restano ereditati. I residui database non bloccano questa voce: `MaintenanceHistoryDays` non è configurabile e la manutenzione per età usa una soglia immessa; `Color` e i cinque default `MemoryProtection` sono importati, preservati ed esportati ma non configurabili nelle UI. Il supporto di un KDF nativo oltre Argon2id resta nella voce distinta di derivazione della chiave. Riferimenti: catalogo e `VAULT_DEFAULTS.md`.
- **Verifiche** — Completate nei test citati: creazione standard, draft, annullamento, duplicazione, identità UUID, profilo generatore selezionato e round-trip KDBX/XML. Test mirato locale **17/17** per icone/storico/template/default; KeePass 2.61.1.0 ha verificato gruppo modello e voce sintetica nella PR #238.
- **Definition of Done** — Soddisfatta da #238: entrambe le UI usano i contratti verificati, gli UUID sono nuovi, i valori vuoti restano intenzionali e le regole di gruppo sono conservate nei formati supportati. Le impostazioni database residue restano nelle voci catalogo dedicate.
- **Dipendenze** — Profilo generatore locale e KeePass per il round-trip indipendente.

### 3. Ricerca e selezione

- **Requisiti** — Campi standard/custom/protetti espliciti, esclusioni, tag ereditati, gruppi e UUID, filtri di scadenza e Cestino, XPath/regex limitati, selezione multipla, pagine e controllo revisioni.
- **Prove presenti** — #239–#242, `AdvancedEntrySearchTests`, `QuickEntrySearchTests`, `EntryXPathFunctionTests`, `VaultFilterTests`, `EntryBatchEditTests`, `AvaloniaVaultTests.SharedDesktopBatchEditorKeepsSelectionAcrossPages`, script KeePass per XPath e campi.
- **Esito** — Completa per il contratto di ricerca bounded e selezione documentato. Cambio query/snapshot e lock invalidano la selezione, i conflitti annullano il batch. XPath usa una proiezione per voce con antenati, senza fratelli o altre voci. Regex non-backtracking rifiuta lookaround e backreference. Lo storico per ricerca a campi include i cinque campi standard, gli allegati testuali sono limitati a 4 MiB.
- **Verifiche** — La matrice conclusiva in `ADVANCED_SEARCH.md` associa già test a campi standard/custom/protetti, inclusioni ed esclusioni, filtri combinati, scadenze, tag esatti ereditati, gruppi/UUID, Cestino, XPath/funzioni KeePass/regex e input invalido, confronto KeePass, pagine e cursori, selezione tra pagine, Ctrl+A, query e snapshot cambiati, lock, pulizia e conflitti atomici. I test mirati rilanciati in questa riconciliazione passano **13/13**. Nessun test duplicato è stato aggiunto.
- **Definition of Done** — Soddisfatta per il contratto bounded documentato: ogni combinazione ha evidenza automatica, input invalidi non rendono il vault read-only, le selezioni obsolete vengono invalidate e i batch sono atomici. Differenze XPath/regex e confronto con KeePass per i casi rappresentabili sono registrati in `ADVANCED_SEARCH.md`.
- **Dipendenze** — KeePass per confronto dei casi compatibili. Il documento sintetico e i limiti anti-DoS restano attivi.

### 4. Tastiera e accessibilità

- **Requisiti** — Navigazione da tastiera, focus e selezione visibili, nomi accessibili localizzati, scorciatoie, colonne per vault, contrasto e DPI in entrambe le UI.
- **Prove presenti** — `AvaloniaWorkspaceTests`, `ImportAndSettingsTests.EntryColumnWidthsArePersistedOnlyForBoundedVaultKeys`, `SQLitePass.UI.Verification`, `KEYBOARD_ACCESSIBILITY.md`; 1.620 layout WPF simulati.
- **Esito** — Verifiche automatiche completate per nomi localizzati, focus, selezione, colonne e contrasto. Restano le prove fisiche con tecnologie assistive, contrasto e DPI nativi indicate nella guida.
- **Verifiche** — I test mirati rilanciati per workspace, localizzazione e persistenza colonne passano **19/19**; il verifier desktop rende **1.620** layout in memoria senza mostrare finestre o inviare input. La matrice manuale distingue Windows con Narrator/NVDA, Linux con Orca/AT-SPI, alto contrasto e scala/DPI nativi, con procedura e risultato atteso in `KEYBOARD_ACCESSIBILITY.md`.
- **Definition of Done** — Soddisfatta per i controlli automatizzabili: i difetti riprodotti sono corretti e la matrice distingue gli esiti simulati dalle prove fisiche ancora da eseguire. Le sessioni reali screen reader, alto contrasto e DPI non sono dichiarate superate.
- **Dipendenze** — Sessioni Windows/Linux con screen reader, impostazioni di contrasto e DPI reali.

## Fase 2

### 5. KDBX 3.x/4.x

**Contratto documentato completato per i residui implementabili enumerati.** KDBX 3.1, 4.0 e 4.1 supportano i profili della [guida](../KDBX_INTEROPERABILITY.md). `PreviousParentGroup` è preservato nei tre profili e da solo non forza 4.1. KDBX 4.1 conserva `QualityCheck=False` per voci correnti e storiche e i timestamp degli item `Meta/CustomData`; 3.1/4.0 rifiutano downgrade che perderebbero questi campi. I timestamp sotto CustomData di gruppi o voci e i campi/attributi XML sconosciuti sono conteggiati senza valori; KDBX 3 non rappresenta `PublicCustomData` e l’export viene rifiutato se lo perderebbe. Le date proprie dei binary non fanno parte del modello supportato. Header/KDF invalidi sono rifiutati prima della derivazione; l’ordine dei valori protetti, i riferimenti binary e le regole di gruppo sono verificati. La voce atomica import/export resta parziale per queste proprietà non rappresentate e i produttori/versioni non ancora verificati.

**PR** #248, #255 e #256 (`2a7dae7`). **Prove** — 63 combinazioni di versione, cifrario, KDF e credenziali, test di corruzione e limiti, fixture KeePass indipendenti e apertura dei tre export con KeePass 2.60 e 2.61.1. `KdbxExportTests` verifica le nuove proprietà con storico, i rifiuti di downgrade e la compatibilità KDBX 4.0 di `PreviousParentGroup` da solo. KeePass 2.61.1.0 apre il fixture sintetico 4.1 e conferma i valori, compreso il timestamp metadata. Suite Debug **1,003/1,003** e CI Windows/Linux, Analyze C#, Semgrep e Assemble superati; CodeQL neutro e attestazione saltata dal workflow.

**Policy cambio master key completata con #255.** Le due UI configurano per-vault `MasterKeyChangeRec`, `MasterKeyChangeForce` e `MasterKeyChangeForceOnce`. La valutazione usa il tempo UTC trascorso da `MasterKeyChanged`; un obbligo richiede il rekey prima dell’accesso e l’annullamento mantiene il vault bloccato. Il rekey aggiorna la data e cancella il flag monouso. KDBX e XML conservano i campi; Format 2 non cambia. `MasterKeyForceOnceUsesKeePassBooleanTextEncoding` e `Verify-KeePassRealInterop.ps1 -RequireMasterKeyPolicy` verificano `True` con KeePass 2.61.1.0. La distinta voce database resta parziale per requisiti puntuali: configurazione UI di `MaintenanceHistoryDays` e valore iniziale della manutenzione per età; colore database `Color`; cinque default `MemoryProtection`; selezione/documentazione di un KDF nativo oltre Argon2id. I marker `MemoryProtection` sono metadata d’interchange e non protezione equivalente delle stringhe in memoria. Cipher e compressione KeePass sono opzioni KDBX, mentre SQLitePass usa AES-256-GCM e storage SQLite nativi. [Guida](../VAULT_DEFAULTS.md), [matrice](KEEPASS_DATA_CONTRACT_MATRIX.md).

### 6. XML KeePass 1.x/2.x

**Perimetro finito del batch XML** — Un’unica transazione per gruppi e voci attivi e del Cestino, rollback su errore o annullamento, controllo delle revisioni e collisioni delle icone. Verificare parser 1.x/2.x con DTD vietate e limiti, report delle perdite 1.x, export atomico con destinazione preesistente, fixture indipendenti e consenso per dati in chiaro nelle due UI. Chiudere solo dopo test di rollback, file troncati e round-trip.

- **Requisiti** — Parsing limitato senza DTD, esportazione atomica, report delle perdite, gestione di gruppi, storico, icone e Cestino nel formato capace di rappresentarli.
- **Prove presenti** — `KeePassXmlImport`, `KeePassXml1Import`, `KeePassXmlExportService`, `KeePassXml1ExportService`, test XML e fixture file-based.
- **Completato** — Import attivo e Cestino in una transazione, revisioni controllate, rollback su annullamento ed errore di commit. Report delle proprietà non rappresentate e delle revisioni oltre il limite. Scambio reale KeePass 2.61.1 e 839 test Debug/Release. [Guida](../KEEPASS_XML_INTEROPERABILITY.md).
- **Verifiche** — Fallimento nella seconda parte, collisioni di icone, file troncati, DTD, limiti, output preesistente e round-trip con KeePass.
- **Definition of Done** — Nessun import parziale pubblicato in caso di errore, nessuna perdita silenziosa e fixture 1.x/2.x con test di scambio e rollback.
- **Dipendenze** — File XML sintetici e KeePass reale per scambio indipendente. XML resta in chiaro e richiede conferma.

### 7. HTML, TXT e stampa

**Perimetro finito** — Verificare anteprima ed esportazione dalle stesse opzioni, consenso password nelle due UI, sostituzione atomica dei file e pulizia dei temporanei su successo, errore e annullamento. Esercitare il percorso spooler con un esecutore controllabile e registrare separatamente le prove fisiche disponibili. Non inviare dati reali alla stampa.

- **Requisiti** — Anteprima, campi e ambito espliciti, avviso e consenso per password in chiaro, output atomico e pulizia temporanei.
- **Prove presenti** — `VaultPrintReportTests`, `PRINT_REPORTS.md`, report Core, dialogo WPF e percorso spooler Avalonia.
- **Completato automaticamente** — Rendering bounded, consenso, protezione dei file SQLite e pulizia su errore/annullamento verificati. Le prove con stampanti fisiche restano pendenti.
- **Verifiche** — Test automatici di rendering, escaping, destinazione preesistente, consenso e cleanup. Prova fisica su Windows e Linux con dati sintetici.
- **Definition of Done** — Tutti i percorsi automatici passano; esito della stampa fisica registrato per sistema, driver e stampante oppure indicato come pendente.
- **Dipendenze** — Stampante o spooler configurato per la prova fisica.

### 8. Adapter di importazione

- **Perimetro** — I 61 provider con import abilitato in KeePass 2.62, inclusi KDB, KDBX Repair e le due applicazioni Windows senza file. CSV generico e formati già presenti restano disponibili.
- **Implementazione** — `KeePassImportProfiles`, `VaultFileImport`, `KdbxReader.ReadForRecovery` e `WindowsSourceReader`. I dati passano alla transazione esistente dopo revisione. KDBX Repair si ferma al primo blocco non verificabile. Nessuna modifica al formato SQLite.
- **Prove** — 45 profili file e fixture di confronto con KeePass 2.61.1, test di input malformati e annullamento, KDB AES/Twofish e file chiave, recupero KDBX 3/4, verifica UIA nativa su finestra sintetica. Le due UI condividono il percorso assistito Windows.
- **Esito** — Implementazione e verifiche automatiche completate nel lotto #251. Restano esclusivamente le prove con PassKeeper 1.2 e Steganos 2007 originali. Le procedure e i risultati attesi sono in [inventario](../KEEPASS_IMPORT_INVENTORY.md). La voce di catalogo resta parziale fino alla verifica esterna.
- **Definition of Done** — Confermare con i due prodotti sorgente campi e gruppi, password protette, annullamento e assenza di modifiche alla sorgente. Registrare versione e risultato. I limiti di recupero e i dati non applicati restano documentati.
- **Dipendenze** — Windows con i due prodotti e archivi sintetici. Le prove esterne non impediscono di iniziare la Fase 3.

## Fase 3

### 9. Auto-Type e TCATO (#252)

- **Requisiti** — Associazioni, precedenza, scelta dei match ambigui, placeholder, input sicuro, conferme e fallback TCATO.
- **Prove** — `AutoTypeTests`, `AutoTypeAssociationStorageTests`, `AutoTypeCandidateChoiceTests`, `WindowsAutoTypeClipboardFormatTests` e verifica desktop nativa in `NativeAutoTypeVerification`.
- **Esito** — Contratti Windows e X11/XWayland coperti dal gate nativo. Il verificatore conta i trasferimenti reali, verifica il testo ricevuto e la pulizia, sostituisce la clipboard prima e durante l’incolla e controlla fallback, interruzione e conservazione della sostituzione. Windows verifica il ripristino del testo precedente.
- **Definition of Done** — Test unitari e gate desktop Windows, X11 e XWayland superati, inclusi focus, associazioni e ambiguità. I formati non testuali restano rifiutati. Le limitazioni di policy CMD restano attive.
- **Dipendenze** — Sessioni grafiche isolate. Wayland nativo richiede un backend separato verificabile e resta tracciato nel catalogo. L’invocazione tra vault resta sospesa con la Fase 4.

### 10. OTP e scostamento temporale (#253)

- **Esito** — Completa la misura locale con riferimento UTC registrato dall’utente. Il risultato è riferimento meno ora locale, con incertezza di riferimento, risoluzione e durata di acquisizione. Il campione scade dopo cinque minuti; il confronto rileva salti dell’orologio oltre un secondo.
- **Prove** — `OtpClockComparisonTests` e `AvaloniaOtpClockDialogTests` coprono scostamenti positivi e negativi, sintassi UTC, limiti, scadenza, cambi dell’orologio e confini TOTP. I test RFC e HOTP esistenti restano attivi.
- **Definition of Done** — Test deterministici superati, dialogo raggiungibile da entrambe le UI, nessun accesso a rete o segreti, nessuna modifica al clock o alla generazione predefinita.
- **Dipendenze** — Per una misura reale l’utente deve disporre di un riferimento UTC affidabile e stimarne l’incertezza. [Procedura](../OTP.md).

### 11. Contratto Core e riempimento diretto browser

- **Requisiti** — Conservare il broker non-segreto #254. Per il percorso diretto richiedere gesto esplicito dall’estensione, origine HTTP(S) canonica e allowlistata, tab positiva, conferma locale, binding alla voce e alla revisione, rifiuto di replay e ricontrollo tab/origine dopo la conferma. La discovery deve usare proiezioni minime senza password. La lettura delle credenziali deve avvenire nella transazione autenticata con revision/origin/group recheck; buffer temporanei puliti. Il DOM può riempire solo campi visibili, abilitati e non ambigui nel frame principale, con abbinamento username/password dello stesso form. Nessun submit, host permission persistente o logging dei segreti. Il lock deve chiudere il pipe.
- **Prove presenti** — `BrowserFillAuthorizationBroker`, `BrowserFillAuthorization`, `BrowserOrigin`, `BrowserNativeMessageProtocol`, `BrowserDirectFillProtocol`, host nativo, pipe locale, dialogo Avalonia, manifest MV3 e test unit/integration/DOM. Il checkout corrente distribuisce un solo client Avalonia e non contiene un client WPF autonomo. Vedi [guida](../BROWSER_FORM_FILL.md), [contratto](../BROWSER_ORIGIN_CONTRACT.md) e modello di minaccia.
- **Esito** — Broker Core #254 completo. Il percorso diretto è implementato in modo parziale per Chrome/Edge e client Avalonia su Windows/Linux. Non sono stati pubblicati host o estensioni.
- **Verifiche** — 77 test .NET browser e 8 test Node superati; suite Debug e Release 1.020/1.020. Coperti payload e argomenti host malformati, origine/tab discordanti, frame e campi DOM ambigui, `new-password`, rimozione dell’accesso temporaneo, local confirmation, trasporto nel pipe e cleanup.
- **Definition of Done del batch** — I requisiti automatizzabili sopra sono coperti, i due installer e il packaging dell’app includono host/estensione, i target win-x64/linux-x64 pubblicano self-contained e la documentazione definisce fiducia, limiti e installazione. La voce rimane parziale fino a sessioni end-to-end con Chrome ed Edge installati su Windows e Linux supportato e verifica di install/upgrade. Firefox/Safari e distribuzione store restano fuori da questo batch.
- **Dipendenze** — Sessioni isolate Chrome/Edge reali su Windows/Linux supportato per avvio da popup, installazione host, installazione/reload extension, handshake, conferma, riempimento, rifiuto origin/tab cambiati, lock del vault e upgrade senza perdita di registrazione. Il risultato va registrato nella guida. Il machine environment usato in questo batch non ha browser Chrome/Edge rilevati.

## Riepilogo delle dipendenze esterne residue

| Voce | Verifica automatizzabile conclusa | Dipendenza esterna esatta |
| --- | --- | --- |
| 4 Accessibilità | Sì | Windows con Narrator o NVDA; Linux con Orca/AT-SPI; verifica di alto contrasto e scala/DPI nativi su entrambi i sistemi. Procedura e risultati attesi in `KEYBOARD_ACCESSIBILITY.md`. |
| 7 Report e stampa | Sì | Prova di stampa con dati sintetici su stampante/spooler Windows e Linux, registrando sistema, driver, destinazione e risultato in `PRINT_REPORTS.md`. |
| 8 Adapter | Sì | Import di archivi sintetici prodotti da PassKeeper 1.2 e Steganos Password Manager 2007 originali, verificando campi, gruppi, password, annullamento e immutabilità della sorgente. Procedura in `KEEPASS_IMPORT_INVENTORY.md`. |
| 9 Auto-Type/TCATO | Sì per Windows e X11/XWayland supportati | Interoperabilità con altre versioni KeePass e ulteriori desktop X11; Wayland nativo richiede un backend separato e non è dichiarato supportato. |
| 11 Browser diretto | Sì per l’MVP automatizzabile Avalonia; no per interoperabilità reale | Il checkout non contiene un client WPF separato. Chrome/Edge sono installati nell’ambiente corrente, ma restano sessioni reali su Windows/Linux supportato, install/upgrade di host ed estensione, inclusa verifica lock/reconnect. Firefox/Safari e pubblicazione store non fanno parte del target corrente. |

## Inventario iniziale degli adapter

Fonte [KeePass Import / Export](https://keepass.info/help/base/importexport.html). Il catalogo effettivo va ricontrollato quando cambia la versione di riferimento. Le varianti CSV generiche richiedono mapping esplicito.

- Coperti con percorsi specifici o generici verificati: KeePass 1.x XML/CSV, KeePass 2.x XML, 1Password CSV, 1Password Pro/1PW TSV, Bitwarden JSON, CodeWallet TXT, Dashlane CSV, Enpass JSON, Google Chrome CSV, Keeper CSV, LastPass CSV, Mozilla Bookmarks JSON, Firefox Password Exporter CSV, Norton Identity Safe CSV, Password Safe XML.
- Da classificare con specifiche e fixture: KeePass 1.x KDB, Alle meine Passworte, Any Password, DataVault, DesktopKnox, FlexWallet, Handy Safe, Handy Safe Pro, Kaspersky Password Manager, KeePassX, Key Folder, mSecure, Network Password Manager, nPassword, PassKeeper, Passphrase Keeper, Password Agent, Password Depot, Password Exporter nelle varianti diverse dal CSV coperto, Password Keeper, Password Memory, Password Prompter, Password Saver, Passwords Plus, Passwort.Tresor, Personal Vault, PINs, Revelation, RoboForm, SafeWallet, Security TXT, SplashID, Steganos Password Manager, Sticky Password, True Key, TurboPasswords, VisKeeper, Whisper 32, ZDNet Password Pro.
- KeePass CSV e il CSV generico hanno parser propri. Le varianti non coperte restano da verificare con fixture dedicate. Nessun prodotto viene dichiarato completo per sola somiglianza del formato.
