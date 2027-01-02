# SQLitePass — handoff

## Stato post-merge PR #312 e #313

PR #312 è stata integrata in `main` al merge `8085bee773d9cff4c799fe9f06b04244e263cebb`. Verify post-merge `53233027693` ha completato Linux, CodeQL e Semgrep con esito positivo. Windows ha rilevato una collisione Avalonia headless in `KdfSettingsDialogRunsLocalCalibrationBeforeApplyingParameters`, causata da `MachinePolicyTests` fuori dalla collection serializzata. PR #313 ha applicato `[Collection("Avalonia headless")]`, è stata integrata in `main` al merge `aa7c78512303330c7b54da0fe7cad3956b2dc2e9` e i workflow post-merge Verify `53236027964`, CodeQL `53236028089` e Semgrep `53236028003` sono riusciti. Il test mirato passa 14/14 e le suite Debug/Release passano 1.192/1.192. Il totale del catalogo resta 39/8/0/1.

## Aggiornamento corrente · affidabilità del verifier WPF direct-fill

Sul worktree locale `C:\Users\vboxuser\AppData\Local\Temp\SQLitePass-phase6-browserlock-aa7c785`, basato su `main` `aa7c785`, ho aggiunto un controllo negativo permanente per il probe pipe. Prima della modifica ha riprodotto il falso positivo: con il client ancora collegato all’unica istanza `NamedPipeServerStream`, il timeout della seconda connessione veniva contato come pipe arrestata. Il verifier usa ora `WaitNamedPipeW`, distingue `ERROR_FILE_NOT_FOUND` da `ERROR_SEM_TIMEOUT`, segnala come inconcludenti gli altri errori e rilascia il client originale prima di provare l’arresto dopo il lock. La cancellazione del test principale si propaga e non è assimilata al timeout di lettura. Il JSON del run finale ha tutte le asserzioni vere, compresa `BusySingleInstancePipeWasNotReportedStopped`; SHA-256 `EBF5FA2F65C82BCF7629050DD9029ABF38137070D13CC19BBE8024C0DE816819`. UI Verification Release rende 1.860 casi, Node passa 51/51, Debug/Release passano 1.192/1.192 e i build Release shared, Legacy WPF e UI Verification passano con `--warnaserror`, zero avvisi. Sono evidenze sintetiche WPF; nessuna prova live browser è stata ripetuta e la voce 11 resta parziale. Format 2, permessi e conteggio 39/8/0/1 sono invariati.

Il lavoro WPF è separato dal batch ordine/XPath già integrato in #312 e dalla correzione di serializzazione test #313. Non ho eseguito `stash pop` e lo stash `4448435d211af21e5434f9dd8498de91d4ec66ee` resta disponibile. Le undici righe permanenti del registro sottostante sono mantenute. Prossimo passaggio: completare verifica diff e documenti del lotto, aprire la PR per il verifier e attendere tutti i check prima del merge.

## Lotto Review311 prima dell’integrazione

**Lavoro locale sul branch `codex/phase6-mixed-entry-order`, basato su `main` merge `6f95fd50793019efe5d528ca4f61eb56e73246de` dopo PR #311.** Ho aggiunto i test indipendenti Review311 prima del fix. Quattro degli otto casi sono falliti, dimostrando che un ordine esplicito scritto prima nel batch non avanzava la prenotazione automatica dello stesso gruppo. Il fix mantiene prenotazioni per gruppo nella transazione e avanza quella interessata dopo gli ordini espliciti. Review311 passa 8/8; quattro test permanenti aggiuntivi coprono gruppi intercalati, rollback/retry dopo inserimento intermedio, riapertura, XPath, export KDBX, limite Int32 e fallback legacy. Debug e Release passano **1.192/1.192**. I build Release shared e Legacy WPF passano con `--warnaserror`, zero avvisi. Nessuna modifica di Format 2 o migrazione. Le undici righe permanenti restano sotto. Il catalogo è invariato a **39/8/0/1**. La voce 4 resta parziale, con KeePass GUI 0/6. PR #312 è stata poi integrata in main al merge 8085bee; la CI post-merge ha rilevato la collisione headless descritta nell’aggiornamento corrente.

## PR #309 · conferma URL override WPF/Avalonia

**PR #309 integrata in `main` al merge `016c672`.** Il preview del consenso mostra l’URL assoluto espanso e il flusso condiviso passa al launcher lo stesso `Uri` dopo il consenso e il ricontrollo di sessione, voce selezionata e revisione. Dieci regressioni Core includono annullamento senza apertura, cambio stato mentre il prompt è aperto, cancellazione, launcher non disponibile, URL ordinario, destinazioni non HTTP/HTTPS e ricezione del path esatto da un server loopback sintetico; un test headless Avalonia copre preview, consenso, annullamento e pulizia. Il dialogo WPF è dedicato e usa la protezione cattura configurata. Il verifier UI controlla preview esatta, conferma/annullamento, affinità cattura attiva/disattiva e pulizia dopo la chiusura; il gate verifica tutti i risultati. I test mirati URL passano **15/15**; Debug e Release **1.180/1.180**, i due build Release `--warnaserror` hanno zero avvisi e UI Verification rende **1.860** casi. Il test di loopback usa `HttpClient`, non il gestore desktop. La preview può contenere dati sensibili. La voce 12 resta parziale dopo l’osservazione live del prompt e launcher WPF in Chrome sul main corrente, in attesa del round-trip KeePass GUI del campo e della sessione Avalonia live; KeePass GUI resta 0/6, CSV desktop non eseguito e 6.4 attende mandato.

**PR #308 integrata in `main` al merge `5199165`.** Il verifier WPF sintetico controlla lock mentre picker e conferma sono aperti, chiusura dei dialoghi, frame credenziali assente, arresto pipe e riconnessione su nuova sessione. Debug/Release passano **1.169/1.169**, build shared e Legacy WPF passano con `--warnaserror`, UI Verification rende **1.860** casi. CI della PR e Verify/CodeQL/Semgrep post-merge sono verdi. Le verifiche install/upgrade con installer e browser live non sono state eseguite e item 11 resta parziale.

## Lotto #308 integrato · lifecycle WPF direct-fill dopo lock

**Verifier sintetico sul candidato `1f725d3`.** La UI Verification Release ora prova il lock mentre il picker e la conferma sono aperti. Controlla che ogni dialogo si chiuda, che non venga restituito un frame credenziali completo, che la pipe si fermi e che una nuova sessione sintetica accetti una riconnessione controllata. Un timeout di lettura o byte di un frame parziale fanno fallire il test. La scadenza del probe di pipe fermata è distinta dalla cancellazione del test principale. Il release artifact gate convalida tutte le asserzioni in `browser-lock-results.json`. UI Verification ha reso **1.860** casi e il run sintetico è passato. Nessuna prova browser live o installer è stata ripetuta; la voce 11 resta parziale.

## Lotto #307 integrato · ordine transazionale e perimetro XPath

**Lotto Review306 su base `ec3c085`.** I test permanenti iniziali sono stati eseguiti sul codice precedente e hanno confermato quattro difetti sostanziali nell’ordine assegnato prima del commit e nella contaminazione XPath della vista normale da voci sotto il Cestino. Le verifiche `CurrentGroup` e `EnableSearching` sono state mantenute coerenti con il contratto di contesto completo della vista e filtro successivo dei risultati. Ora l’ordine viene pubblicato sul modello solo dopo il commit confermato. La proiezione XPath viene raccolta in streaming con budget attivi; la vista normale esclude l’intero sottoalbero riciclato mediante ascendenza autenticata e la vista Cestino è separata. Dieci regressioni passano, compresi rollback, retry con inserimento intermedio, riapertura, `position()`, export KDBX, predicati, conteggi, gruppi e limiti. Debug/Release passano **1.169/1.169** e i build Release shared e Legacy WPF passano con `--warnaserror`, zero avvisi. Nessun formato/schema/migrazione o riordinamento distruttivo è stato introdotto. 6.3 resta 0/6 GUI, l’import CSV desktop non è stato eseguito e 6.4 non ha mandato. Il catalogo resta **39/8/0/1**.

**1 gennaio 2027 · [PR #305](https://github.com/FuryGamingASD/SQLitePass/pull/305), commit `801492a`.** La decisione del committente sul contesto XPath è risolta a favore del documento KeePass completo del vault. La ricerca usa una proiezione bounded costruita nella lettura autenticata, supporta `position()` e gli assi tra voci e gruppi fratelli, e associa i risultati senza mostrare gli ID interni al documento XPath. Il campo facoltativo `KeePassSortOrder` è cifrato nel payload Format 2. Gli archivi precedenti restano leggibili senza migrazione e usano `CreatedAt` più UUID autenticati come fallback. Test permanenti includono regressione inizialmente rossa, gruppi e voci fratelli, append e move singoli/batch, chiusura/riapertura e round-trip KDBX/XML 1.x/2.x. Il primo run completo ha rivelato che un’aspettativa nuova usava un XPath globale senza restringere il gruppo. Dopo aver corretto il test per verificare il secondo elemento nel gruppo previsto, Debug e Release passano **1.159/1.159**; il build Core Release `--warnaserror` ha 0 warning ed errori. La voce 4 resta parziale fino alle sei prove GUI KeePass, ancora 0/6. Il totale del catalogo resta 39/8/0/1.

**1 gennaio 2027 · Browser Windows live · candidato `3224f7f5d798167a34f619d7454600ab2becfb5f`.** Chrome 159 ha mostrato i campi sintetici compilati dopo conferma WPF, con `Submit attempts: 0`. L’utente attesta il fill anche in Edge 159 e Firefox 162. Le sessioni hanno usato host staged, estensione unpacked e vault sintetico locale. Versioni, eseguibili, SHA e livello di osservazione sono nella [guida browser](docs/BROWSER_FORM_FILL.md). Restano installazione/aggiornamento tramite installer, Linux e lifecycle live completo. La voce 11 resta parziale, il catalogo resta **39 complete, 8 parziali, 0 mancanti e 1 fuori ambito**, 6.3 resta **0/6 GUI** e 6.4 attende mandato.

## Stato operativo · Fase 6

**31 dicembre 2026 · WPF [PR #301](https://github.com/FuryGamingASD/SQLitePass/pull/301) · integrata in `main` al merge `24ff7d18ee4da1e43ac051a7996953fab91d86d3`.** L’integrazione direct-fill WPF con trasporto condiviso, picker e seconda conferma è implementata. Debug e Release passano **1.156/1.156**, Browser .NET **86/86**, Node **51/51** e UI Verification rende **1.860** casi, incluso il lock mentre il picker è aperto. Un profilo Chrome 159 ha osservato il worker aggiornato compilare i campi sintetici senza submit. I check PR Windows/Linux sono verdi; la CI post-merge [Verify 53053690442](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53053690442), [CodeQL 53053690517](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53053690517) e [Semgrep 53053690426](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53053690426) è verde. Il fill WPF live del candidato `3224f7f` è stato osservato poi in Chrome e attestato dall’utente in Edge/Firefox. La voce 11 resta parziale per installazione/aggiornamento, Linux e lifecycle live completo. Vedi il [dossier](docs/audit/KEEPASS_PHASE_6_REVIEW_DOSSIER.md).

**1 gennaio 2027 · [PR #303](https://github.com/FuryGamingASD/SQLitePass/pull/303), integrata al commit `19e1b37`.** Un profilo Chrome sintetico aveva restituito l’errore generico di host non disponibile dopo la conferma dell’utente. Il processo WPF aveva caricato il binario precedente. Il test UI riproduceva un timeout di cinque secondi prima del fix e passa dopo che `MainWindow_Loaded` attiva l’ownership desktop. Node passa **51/51**, Browser .NET **86/86**, il progetto di test passa **1.156/1.156** in Debug e Release, e UI Verification Release rende **1.860** casi. I build delle soluzioni aggregate segnalano localmente un errore indipendente in `SQLitePass.Desktop` per `net10.0-windows10.0.17763.0`, con conflitto `WindowsBase` v4/v10 e riferimento mancante a `PresentationFramework` in `VaultWindow.Transfer.cs`. Nessun fill live è stato ripetuto con quel candidato. La voce 11 rimane parziale.

**1 gennaio 2027 · correzione lifecycle login WPF · [PR #304](https://github.com/FuryGamingASD/SQLitePass/pull/304), codice `0d939bf`.** La prova sintetica e la segnalazione dell’utente hanno riprodotto il dialogo aperto dopo autenticazione e trasferimento della lease. Un secondo tentativo veniva quindi respinto come vault già aperto. Il percorso di successo ora rimuove il blocco di chiusura dopo l’autenticazione e il trasferimento, poi imposta il risultato modale. Il verifier permanente passa e controlla chiusura, trasferimento della lease e rifiuto della sessione duplicata. Format 2, autenticazione, controlli delle revisioni e permessi browser non cambiano. Il successivo fill WPF live è stato osservato in Chrome e attestato dall’utente in Edge/Firefox, con i limiti descritti nella guida browser.

| Casella | Stato | Risultato da registrare |
| --- | --- | --- |
| 6.1 · Piattaforme | CI verde · PR #279 | Matrice su `2c97e93`, Verify Windows/Linux 52707223533 e 52707228719, suite Debug/Release 1.123/1.123, UI 1.680. Limiti esterni e release-only registrati |
| 6.2 · Storage | PR #280 e #291 verificate | [90/90 casi su Windows](docs/audit/KEEPASS_PHASE_6_STORAGE_REVIEW.md). La causa di SQLite Error 10 resta aperta. Alla ricorrenza acquisire il codice esteso e lo stato di DB/WAL/SHM nello stesso run |
| 6.3 · KDBX | Aperta · KeePassLib e Core verificati, GUI 0/6 | [Matrice, procedura e versioni osservate](docs/audit/KEEPASS_PHASE_6_KDBX_REPORT.md). Preflight 2026-12-31 23:23 UTC: `KeePass.exe` 2.62.0.0 in `C:\Program Files\KeePass Password Safe 2\KeePass.exe`, SHA-256 `AFB89B74AE1B8519F483D600095F4DF8D86628178AF6ACDC5F2B23888C89C3F3`. L’installer `C:\Users\vboxuser\Downloads\KeePass-2.61.1-Setup.exe` riporta 2.61.1.0, SHA-256 `9923A8B228FE3D8FBE46979991F45D7E0D63F649766596DA191EB879B293D38D`; non è stato avviato. Nessun binario è stato usato per prove GUI |
| 6.4 · Revisione indipendente | Dossier pronto, incarico da autorizzare | Il committente conferma candidato, revisore indipendente, perimetro e condizioni. Servono rapporto e gestione dei rilievi |
| 6.5 · Riconciliazione finale | Aperta · 39 complete, 8 parziali, 0 mancanti e 1 fuori ambito | [Matrice delle 14 voci iniziali](docs/audit/KEEPASS_PHASE_6_PARTIALS_INVENTORY.md). Sei chiuse nei rispettivi perimetri. Restano le voci 1, 4, 5, 6, 11, 12, 13 e 14. La voce 4 ha contesto XPath multi-voce autenticato. Review306 e Review311 coprono proiezione della vista, ordine batch esplicito/automatico, rollback/retry, riapertura, XPath e KDBX. PR #312 è integrata al merge `8085bee`, PR #313 al merge `aa7c785`; i workflow post-merge sono verdi e Debug/Release passano 1.192/1.192. Il verifier WPF ora verifica anche che la pipe single-instance occupata non sia classificata come arrestata; la voce 11 resta parziale. La voce 4 resta parziale con GUI KeePass 0/6. Il WPF live è stato osservato in Chrome con submit count zero e attestato in Edge con submit count zero; Firefox è attestato senza contatore registrato. Lo smoke test isolato dello script installer Windows è passato. Restano install/upgrade browser-managed, Linux, lifecycle live completo e aperture KeePass GUI. Le voci restano parziali |

**Prossima azione concreta** — completare il lotto del probe pipe WPF sul worktree da `aa7c785`, aprire una PR draft, attendere tutti i check, poi segnare ready e squash-merge solo con esito verde. Verificare anche la CI post-merge e riallineare `main` prima del prossimo lotto. Non riaprire i fill positivi già osservati e non promuovere voci senza le verifiche esterne richieste. Le altre attività implementabili di Fase 6 proseguono dopo il lotto secondo il piano. Le sei aperture KeePass GUI e l’import CSV desktop non sono stati eseguiti in questa sessione. 6.4 attende mandato. Receiver clipboard/drag, acquisizioni reali, prove browser live mancanti e le verifiche KeePass di OverrideURL restano distinte. Mantieni le otto voci parziali e non iniziare la Fase 7.

Se un ambiente è indisponibile, documenta il limite una sola volta e continua sulle altre voci implementabili. Distingui sempre una prova non eseguita da una regressione. Conserva separatamente le verifiche di clipboard, trascinamento, URL, cattura e accessibilità.

**Correzioni verificate sul candidato 6c5d31e** — Il vecchio test WPF ripetuto due volte conserva il marker in tutti e tre gli scenari in ciascun ciclo. Il verifier permanente copre sei scenari di modifica e chiusura. In quel candidato le build Release erano senza avvisi, Debug e Release passavano 1.154/1.154, UI rendeva 1.740 layout e Node passava 11/11. Il nuovo [Verify](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52931038232) include [Auto-Type nativo](docs/audit/KEEPASS_PHASE_6_AUTOTYPE_REVIEW.md). Gli esiti locali sono archiviati in `artifacts/verification/phase6-review-6c5d31e` sulla macchina della verifica, esclusi da Git.

**Follow-up browser PR #296** — Il test del worker riproduce Chrome che espone entrambi i namespace e falliva sul codice precedente. Il test host riproduce il timeout di connessione con pipe assente. Dopo i fix, Node 12/12, host mirato 8/8, suite Debug/Release 1.155/1.155 e due build Release `--warnaserror` passano. Il profilo Chrome 159 temporaneo ha osservato la doppia conferma, i campi sintetici, submit count zero e una negazione dopo lock. I check PR Verify Windows/Linux/Assemble, Analyze C# e Semgrep sono passati. Verify, CodeQL e Semgrep post-merge sono riusciti. Edge, Firefox, Linux, install/upgrade e contesti live cambiati restano da verificare. Nessuna voce del catalogo viene promossa sulla sola base dello smoke test.

**Prove ripetute su `a46d96d`** — La prova indipendente passa da 4/8 a 8/8. Nei quattro cambi di scheda il risultato è `page-changed`, senza chiamate a `executeScript` né modifiche ai campi. I 39 test permanenti del ciclo di vita sono inclusi nei 51 test Node. Browser .NET 19/19, Debug e Release 1.155/1.155 ciascuno, due build Release senza avvisi. Risultati locali in `artifacts/verification/phase6-review-a46d96d`, esclusi da Git. Nessuna prova del worker aggiornato su browser installati.

**WPF direct fill e Chrome aggiornato · candidato `9bdf3fa`.** Il relay current-user è stato spostato nel progetto condiviso `SQLitePass.BrowserIntegration`. WPF avvia un solo server per il proprietario attivo e sbloccato, lo arresta prima della chiusura del vault, usa un picker con selezione esplicita e richiede una seconda conferma locale. `BrowserFillAuthorizationBroker` conserva verifica di contesto, origine, revisione e sessione. La cancellazione chiude il picker aperto e il test pipe verifica che non vengano restituite credenziali. Il verifier verifica dialoghi e layout sintetici. Chrome 159 su `e92014d` ha riempito la pagina `127.0.0.1:51327` con soli dati sintetici, submit count zero e reload pulito. I dettagli, inclusi SHA e hash artefatti, sono nel [dossier](docs/audit/KEEPASS_PHASE_6_REVIEW_DOSSIER.md) e nella [guida](docs/BROWSER_FORM_FILL.md). Nessun install/upgrade, Edge, Firefox, Linux o fill WPF live è stato osservato.

Conserva i criteri delle otto parziali e le undici righe permanenti. Nessuna nuova migrazione o estensione di perimetro implicita. Non ripetere la matrice KeePassLib già valida senza modifiche pertinenti. Per il prossimo intervento sui test WAL, verifica direttamente che il checkpoint sia occupato al segnale e includi un caso di controllo con lettore rilasciato. La sola presenza del processo figlio non basta. Mantieni aperte 6.3–6.5 fino alle rispettive prove. Senza mandato non affidare incarichi, inviare materiale o impegnare spese. Nessuna pubblicazione o Fase 7.

I resoconti che seguono conservano i conteggi al momento di ciascun lotto. Per lo stato attuale usa la tabella sopra.

## Lotto A 6.5 · integrato in PR #284

- Modifiche complete nel branch di lavoro `codex/phase6-5-a-vault-settings-protection`. Le due UI configurano manutenzione, colore, cinque default standard e protezione degli allegati. Core usa snapshot autenticato e controllo revisioni; scritture parziali non cancellano metadata KeePass non passati. Format 2 rimane invariato.
- Test di regressione permanenti per overwrite metadata, snapshot stale, default nuovi, template, manutenzione zero giorni, rekey/riapertura e marker attachment. Debug e Release passano **1.135/1.135**; entrambe le build Release passano con zero warning/errori. UI Verification Debug e Release passano, **1.680** layout ciascuna, nei run `artifacts/verification/phase6-5-a-settings-final-label-debug-20261230-01` e `artifacts/verification/phase6-5-a-settings-final-label-release-20261230-01`. Coverlet JSON valida **22.430/30.954 linee (72,5%)** e **14.105/23.936 branch raggiungibili (58,9%)**, senza esclusioni o gate, nel run `artifacts/verification/phase6-5-a-coverage-projection-final-20261230-01`.
- Un primo full Release run ha fallito nella rimozione della directory di un test checkpoint WAL perché il file era ancora aperto. Il caso isolato è passato; il cleanup di `TestVault` ora prova accesso esclusivo per un massimo di cinque secondi prima di rimuovere la directory e fallisce con diagnostica se il file resta aperto. Le suite complete Debug e Release successive sono entrambe passate, insieme ai due verifier UI. `git diff --check` passa sul worktree corrente e verrà ripetuto prima del commit documentale finale.
- Catalogo e inventario mantengono le 14 voci visibili e il conteggio **33 complete, 14 parziali, 0 mancanti e 1 fuori ambito**. Le lacune implementabili dei setting sono risolte nel branch, ma non cambiano conteggi prima di CI e riconciliazione. Il KDF nativo e l’interpretazione residua di “altri oggetti” restano decisioni separate.
- Nessuna verifica GUI KeePass viene dichiarata: le sei combinazioni KDBX desktop sono ancora non eseguite. 6.4 continua in attesa di autorizzazione per il revisore. Nessun materiale inviato e nessuna spesa.

## Lotto B 6.5 · ricerca avanzata · PR #285 integrata

- Partenza da `a98ac32` dopo il merge #284. La ricerca XPath usa la selezione campi esplicita, con proiezione autenticata limitata alla voce e agli antenati. Sono presenti sette campi aggiuntivi nelle finestre WPF/Avalonia e traduzioni in de/en/es/fr/it. Nessun cambiamento a Format 2 o allo schema.
- Prove permanenti coprono i nove esempi del supporto ufficiale KeePass, i limiti optional-subtree e il rifiuto input senza sola lettura. Il test aggiunto per le ricerche non-grid è stato eseguito prima del fix e ha fallito mostrando `Synthetic search password`; dopo la correzione verifica rimozione di password, override URL e dati custom e conserva `HasPassword`. La ricerca rapida legacy mantiene la lettura esplicita verificata dai test precedenti.
- Debug e Release passano **1.139/1.139**. Entrambe le build Release passano con `--warnaserror`, zero avvisi/errori. UI Verification finale rende **1.740** layout in Debug e Release, senza mostrare finestre né inviare input desktop. Il primo run UI Debug aveva usato un eseguibile non aggiornato e riportato 1.680; dopo la build Debug dedicata il run finale ha riportato 1.740.
- `scripts/Invoke-CoreTests.ps1` ha prodotto un JSON Coverlet valido: **22.566/31.121 linee (72,5%)** e **14.211/24.118 branch raggiungibili (58,9%)**, senza esclusioni o gate. `ExpectedTests=1139` e `ExpectedUiCases=1740` sono allineati. `git diff --check` passa e gli artefatti di verifica generati non sono inclusi nel change set.
- Un primo full Debug con la pulizia estesa anche alla ricerca rapida ha fallito due verifiche esistenti che usano `LoadEntryPageAsync` come lettura esplicita. Il fix limita la nuova proiezione restrittiva alla ricerca avanzata esplicita. Il rerun completo è passato. I verifier KeePass desktop 2.61.1/2.62 × KDBX 3.1/4.0/4.1 restano 0/6 osservati. Il contesto XPath non contiene fratelli o altre voci, quindi non dichiara equivalenza col DOM completo. 6.4 resta in attesa di mandato. Non iniziare la Fase 7.

## Lotto C 6.5 · clipboard, drag e cattura · PR #286 integrata

- Partenza da `2ba3815`, PR #285. I campi personalizzati sono selezionabili in WPF e Avalonia attraverso una finestra che mostra soltanto nomi e marker `IsProtected`. Dopo la scelta, il Core rilegge soltanto un valore tramite autenticazione, revisione e verifica dell'ascendenza autenticata del gruppo nella stessa transazione. Una cartella spostata nel Cestino viene rifiutata anche se la revisione della voce è invariata. WPF usa `ClipboardCoordinator`; Avalonia usa il lease di sessione. Format 2 e schema restano invariati.
- Test permanenti verificano la proiezione dei soli nomi, la proiezione di un unico valore, l'assenza di password e altri valori, marker protetti, rifiuto della revisione stale, consenso di selezione e copia sintetica in entrambe le UI. La suite Debug e Release passa **1.141/1.141**. Le due build Release passano con `--warnaserror`, zero avvisi. UI Verification Release rende **1.740** casi e non mostra finestre né invia input.
- La misura Coverlet JSON è **22.739/31.311 linee (72,6%)** e **14.255/24.214 branch raggiungibili (58,9%)** nel run `artifacts/verification/phase6-5-c-coverage-20261230-02`. Rispetto al report B documentato sono aumentate di 173 le linee coperte e di 44 i branch coperti. Nessun filtro, esclusione o gate percentuale è stato introdotto. `ExpectedTests=1141` e `ExpectedUiCases=1740` sono allineati.
- I cinque campi standard restano drag-gated dalla rivelazione per la password. Custom fields e OTP restano azioni clipboard, non payload drag. Il TOTP scade al limite più vicino tra timeout configurato e validità del codice. Il probe nativo Windows ha verificato in CI `SetWindowDisplayAffinity` su vault e Settings, ma non esegue screenshot né registrazioni. La matrice dei receiver Windows/Linux è proposta e non eseguita; GNOME e KDE non hanno un backend SQLitePass dichiarato. KeePass GUI resta 0/6 e 6.4 continua in attesa del mandato.
- La [guida transfer/capture](docs/EXTERNAL_FIELD_DRAG.md) registra receiver proposti, stato osservato e valutazione GNOME/KDE. PR #286 è integrata a `46abb0c`; i check Windows/Linux/Assemble, Analyze C# e Semgrep sono passati. Le 14 marcature restano **33/14/0/1**. Nessuna voce viene promossa senza i criteri e le prove esterne pertinenti.

## Lotto D 6.5 · generatore, Auto-Type e Wayland · PR #287 integrata

- Partenza da `46abb0c`, branch `codex/phase6-5-d-generator-autotype-wayland`. Il Core offre un servizio condiviso per preview bounded di più password, selezione esplicita, qualità individuale nelle UI e media del gruppo. WPF deriva un profilo temporaneo dalla password corrente del draft dell'editor; non attiva `UseForNewEntries` e non lo salva automaticamente. Formato vault e Format 2 invariati.
- Tre test Core permanenti controllano limite e forma dei risultati, qualità aggregata, deadline, cancellazione e bounds. Il verifier WPF controlla preview multipla, selezione, clearing su errore, derivazione dal draft e mancata persistenza automatica.
- Debug e Release passano **1.144/1.144**. Le build Release shared e Legacy WPF passano con `--warnaserror`, zero avvisi/errori. UI Verification Debug e Release rendono **1.740** casi ciascuna. Coverlet JSON valida **22.775/31.314 linee (72,7%)** e **14.315/24.224 branch raggiungibili (59,1%)** nel run `artifacts/verification/phase6-5-d-coverage-20261230-01`, senza filtri, esclusioni o gate percentuale. Rispetto al lotto C run 2 la misura varia di +36 linee coperte/+3 linee totali e +60 branch coperti/+10 totali; non è una soglia di regressione.
- Auto-Type, TCATO, hotkey, fallback da tastiera, target/session/revision checks e policy dei command mode restano invariati. La valutazione delle API XDG GlobalShortcuts e RemoteDesktop non implementa un backend né dichiara supporto nativo Wayland. La CI XWayland non costituisce prova Wayland.
- PR #287 è integrata al commit `4aed63b`; i check Windows/Linux/Assemble, Analyze C# e Semgrep sono passati. Le evidenze locali Debug/Release e UI sono registrate sopra. Receiver, screenshot, KeePass desktop GUI 0/6 e revisione indipendente restano separati.

## Lotto E 6.5 · browser e navigazione URL · PR #288 integrata

- Partenza dal merge #287 su `4aed63b`, branch `codex/phase6-5-e-browser-url`. Il direct-fill esistente mantiene origine, tab, conferma, revisione, lock e no-submit. Nuovi test persistenti verificano rifiuto dopo lo spostamento di un antenato nel Cestino senza rendere read-only il vault, rifiuto di credenziali incorporate e schemi non HTTP, e fixture localhost a due campi sintetici con contatore submit zero.
- I test mirati URL passano 6/6, suite estensione Node 9/9, suite Debug e Release 1.146/1.146. Coverlet JSON valida **22.771/31.314 linee (72,7%)** e **14.319/24.224 branch raggiungibili (59,1%)** nel run `artifacts/verification/phase6-5-e-coverage-20261230-01`, tramite PowerShell 7, senza filtri né soglia. `ExpectedTests=1146`. Format 2 e schema restano invariati. PR #288 è integrata a `26e1032`; CI Windows/Linux/Assemble, Analyze C# e Semgrep sono passate. CodeQL e attestazione release sono state saltate per la configurazione preview/non-release.
- Non sono stati avviati Chrome o Edge, né installati/registrati host o estensioni. La fixture e i test Node non costituiscono prova E2E browser. Le verifiche installate e il lancio URL restano aperti, insieme a KeePass desktop 0/6 e revisione 6.4. PR #288 è integrata; il lotto F prosegue nella PR #289.

## Lotto F 6.5 · export CSV KeePass · PR #289 con CI verde

- Partenza dal merge #288 su `26e1032`, branch `codex/phase6-5-f-csv`. Il test permanente `KeePassCsvExportUsesOfficialHeaderNamesAndPreservesFieldMapping` è stato eseguito prima del fix e ha fallito sulle intestazioni `Title`/`Username`/`URL`/`Notes`. L’export usa ora `Account`/`Login Name`/`Web Site`/`Comments`, mantiene `Password`, e scrive i campi con quoting KeePass per quote e backslash. L’importer mantiene i vecchi alias.
- Test mirati CSV dopo il fix **58/58** e test nuovo singolo **1/1**. Debug e Release **1.147/1.147**. Build Release shared e Legacy WPF passano con `--warnaserror`, zero warning/errori. UI Verification Release rende **1.740** layout in `artifacts/verification/phase6-5-f-csv-ui-20261230-01`. `scripts/Invoke-CoreTests.ps1` valida **22.778/31.324 linee (72,7%)** e **14.311/24.222 branch raggiungibili (59,1%)** nel run `artifacts/verification/phase6-5-f-csv-coverage-20261230-01`, senza esclusioni o gate. `ExpectedTests=1147`, `Format 2` invariato.
- Il primo Verify Windows ha segnalato una sola failure transitoria preesistente in `VaultSecurityTests.AbruptExitAtCommitBoundaryReopensToTheLastConfirmedState` al boundary `before-commit` (`SQLite Error 10: disk I/O error`). Il rerun del job Windows è passato e una seconda suite Windows ha passato tutti i test; Linux, Assemble, Analyze C# e Semgrep sono passati. CodeQL e attestazione release sono stati saltati per preview/non-release. Non sono state modificate le prove storage. La verifica manuale nelle GUI KeePass 2.61.1 e 2.62 resta esterna e non osservata. La procedura sintetica è in `docs/CSV_EXPORT.md`. Allegati e cronologia non sono rappresentati dal profilo CSV, e la colonna custom è un’estensione specifica con opt-in. Mantieni la voce parziale fino alle verifiche richieste. `git diff --check` passa; PR #289 attende ready, merge con squash e riallineamento `main`.

## Preparazione 6.5 e prove esterne · `d8b0295`

- L’[inventario 6.5](docs/audit/KEEPASS_PHASE_6_PARTIALS_INVENTORY.md) copre tutte le 14 marcature e collega implementazione, file/test, differenze, limiti, verifiche esterne, criteri, dipendenze e sei lotti di sottosistema. Nessuna voce è promossa e il conteggio resta 33/14/0/1.
- Verifica aggiornata il 31 dicembre 2026 alle 12:31 UTC: KeePass Password Safe 2.62 è installato (file `KeePass.exe` 2.62.0.0), ma non è in esecuzione e il comando non è nel `PATH`. KeePass 2.61.1 non risulta installato. Il tentativo di avviare l’app ufficiale installata tramite lo strumento UI è stato bloccato dalla policy del prodotto prima di mostrare una finestra; non è stato provato un altro metodo di avvio. Restano valide le evidenze archiviate sugli hash degli archivi portatili ufficiali 2.61.1/2.62, ma nessuna GUI è stata osservata e KeePassXC non è sostitutivo. KDBX 3.1/4.0/4.1 × KeePass 2.61.1/2.62 resta 0/6 osservata.
- La 6.4 rimane in attesa di mandato. Non è stato incaricato un revisore, non è stato inviato materiale e non è stata sostenuta una spesa. La preparazione tecnica non dipende da tale incarico.
- `scripts/Invoke-CoreTests.ps1` richiede JSON Coverlet, valida un report nuovo e aggrega linee univoche e branch raggiungibili. Quattro esecuzioni Release Windows hanno superato 1.130/1.130 ciascuna; la misura varia di poche righe e branch in percorsi temporizzati o guidati da casi sintetici. Nessuna esclusione, filtro o percentuale minima è applicata. Serve la verifica CI Windows/Linux prima di stabilire una baseline. `ExpectedTests=1130` non cambia.

## Evidenza automatizzata della Fase 6.3 · KDBX

La PR #281 corregge il nome dell’elemento XML dei tombstone. KeePass usa `DeletedObject`; SQLitePass emette ora questo nome e continua a leggere `Object` dagli export SQLitePass precedenti. Fixture producer KeePass 2.62 per KDBX 3.1 e 4.0 e KeePass 2.61.1 per 4.1 sono state importate in nuovi vault autenticati. KeePassLib 2.61.1.0 e 2.62.0.0 hanno letto tutti e tre i producer e i tre profili esportati da SQLitePass. Il Core ha reimportato gli export. Sono verificati attachments, history, campi protetti OTP, reference template, sequenza di gruppo, tombstone, Cestino, template negli export e custom icon 4.1.

- Suite completa Debug **1.130/1.130** e Release **1.130/1.130**. Build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` passano con `--warnaserror`, zero avvisi. Test mirati KDBX **8/8**. `ExpectedTests=1130`. Format 2 invariato.
- Hash fixture, hash degli export sintetici temporanei, versioni e limiti sono nel [rapporto](docs/audit/KEEPASS_PHASE_6_KDBX_REPORT.md). Gli export di verifica contengono solo dati sintetici e non sono stati committati.
- Nessuna verifica GUI registrata. La prova manuale riguarda esclusivamente file sintetici separati dai vault personali.
- Il catalogo resta **33 complete, 14 parziali, 0 mancanti e 1 fuori ambito**. Nessuna voce parziale è promossa. 6.4 richiede mandato e autorizzazione per incaricare un revisore indipendente. La Fase 7 non è iniziata.

## Chiusura della Fase 6.1 · 30 dicembre 2026

La [PR #279](https://github.com/FuryGamingASD/SQLitePass/pull/279) completa la matrice automatizzata su `2c97e93`. I run [Verify 52707223533](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707223533) e [52707228719](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707228719) sono verdi per Windows x64, Linux x64 e candidate assembly. La CLI ha superato la prova su pipe inattiva in entrambi i job. Il verifier delle estensioni ha superato la deadline dopo ACK su Windows e Linux. Il candidato Windows ha passato clipboard e Auto-Type nativi, inclusi alias Enter. Linux ha passato clipboard manager retention/guard di Xfce Clipman e le verifiche XWayland per clipboard, tray, Auto-Type e trasporto logind isolato.

- SDK 10.0.404 e restore locked. Build Release shared e Legacy WPF con `--warnaserror`, 0 warning ed errori. Debug e Release **1.123/1.123**. UI verifier **1.680** layout, prove trigger WPF e 10 asserzioni di isolamento multi-vault. Le verifiche simulate non sostituiscono le verifiche OS native.
- Installazione e upgrade da pacchetti pubblici sono stati saltati per identità preview. Narrator/NVDA, Orca/AT-SPI, contrasto/DPI nativi, Win+L in VM interattiva e session lock logind reale restano esterni e non dichiarati superati. Wayland nativo resta non supportato. La matrice completa distingue ogni limite e collega le prove archiviate.
- Format 2 e `user_version=2` invariati. `ExpectedTests=1123` allineato. Le **14 funzionalità parziali** restano visibili, senza promozioni di stato basate sulla sola matrice di piattaforma.

Su `955a789`, il run push 52705490351 è passato mentre il run PR 52705517826 ha fallito il controllo di ripristino clipboard TCATO su Windows. La verifica del candidato su `2c97e93` ha eseguito la lettura clipboard su un thread STA e separato i tre controlli diagnostici. Entrambi i run finali sopra indicati sono passati. La correzione riguarda il verifier nativo, e non cambia la policy o l’implementazione Auto-Type.

La matrice di #279 copre gli scenari automatici. Restano esterni i controlli desktop e di accessibilità descritti nel rapporto.

## Chiusura della Fase 6.2 · 30 dicembre 2026

La [PR #280](https://github.com/FuryGamingASD/SQLitePass/pull/280) completa la robustezza storage su `d343944e7438e3082c222605c8b6022cb4f1cc77`. Verify [52718624776](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52718624776) è verde per Windows x64, Linux x64 e Assemble. I job hanno superato 1.126/1.126 test Release e hanno archiviato i benchmark sintetici. Debug e Release locali passano 1.126/1.126. Il verifier UI non è stato rilanciato perché 6.2 modifica solo TestHost, test e script, senza cambiare rendering o hook desktop.

- Due fixture fisse coprono 96 voci con allegato da 128 KiB e un record storico per voce, e 10.000 voci senza allegati/storico. Sono misurati apertura, snapshot completo, overview, ricerca paginata, memoria gestita, annullamento, salvataggio, recovery copy e riapertura. I valori sono una singola osservazione su Windows, non soglie prestazionali; gli artefatti Windows/Linux riportano le proprie misure.
- Test di processo verificano il confine prima del commit, dopo un commit nel WAL con un lettore precedente, e un checkpoint `RESTART` bloccato da un lettore. Un test preesistente termina il processo prima della pubblicazione della copia. Integrità SQLite, autenticazione, Format 2, contenuti confermati e revisione restano controllati. Alias, copie indipendenti, writer concorrenti e revisioni stale sono coperti dai test permanenti esistenti.
- Il primo Verify 52716837264 ha fallito Windows nel controllo d’integrità dopo l’uccisione del figlio che tratteneva anche il lettore. Il lettore ora resta nel processo xUnit, il writer si interrompe nel figlio e il test lo rilascia prima della riapertura. La coppia commit prima/dopo passa otto ripetizioni locali Release e il Verify 52718624776 è verde in entrambi i sistemi.
- Format 2 e `user_version=2` sono invariati. `ExpectedTests=1126`. Il catalogo conserva **33 complete, 14 parziali, 0 mancanti e 1 fuori ambito**. Coverlet non produce Cobertura perché il serializer rifiuta il carattere XML `0x01`; la stessa condizione era presente nel baseline #279. Non esiste un gate percentuale e nessuna percentuale è dichiarata.
- La terminazione di processi non simula perdita di alimentazione o guasti del kernel, del controller o dei supporti. La prova KeePass reale appartiene a 6.3. La revisione esterna 6.4 resta soggetta al mandato e all’autorizzazione previsti dal piano. Nessun lavoro della Fase 7 è avviato.

## Chiusura della Fase 5 · 30 dicembre 2026

La [PR #277](https://github.com/FuryGamingASD/SQLitePass/pull/277) è integrata in `f3b4c37792a5591deeb6f97853a6f731d14ebc84`. La [verifica indipendente](docs/audit/KEEPASS_PHASE_5_REVIEW.md) ha superato **4/4** casi dopo il primo rapporto #276. I test su Windows hanno confermato il diniego della policy nel processo CLI, l’uscita a pipe aperta anche nel pacchetto autonomo, le due notifiche con audit separati e la chiusura dopo ACK entro il limite con pulizia dello staging.

- SDK 10.0.404, restore locked e build Release shared e Legacy WPF con `--warnaserror` senza errori o avvisi. Debug e Release **1.123/1.123** ciascuna. Verifier UI con 1.680 layout, 105 coppie di contrasto e dieci controlli multi-vault. Prova separata WPF sulle regole in `trigger-rules-results.json`. Verifier Windows delle estensioni superato. Verify, CodeQL e Semgrep riusciti su main. Linux verificato tramite CI.
- Aggiornati README, CHANGELOG, HANDOFF, guide CLI, trigger, estensioni e CI, catalogo, roadmap, scaletta, matrice di compatibilità, rapporto e registro Fase 5 e nuovo piano Fase 6. Solo documentazione. Nessuna modifica di Format 2 o delle soglie di `scripts/Verify-ReleaseArtifacts.ps1`. I casi indipendenti temporanei non incrementano la suite.

| Casella | Stato | Condizione per passare alla successiva |
| --- | --- | --- |
| 5.1 · API per estensioni | #273 e #277 verificate | Timeout Windows di 5 secondi dopo ACK, risposte autorizzate e negate, pulizia dello staging |
| 5.2 · Trigger | #274 e #277 verificate | 14 casi Core, lock isolato e copie concorrenti. Gestione delle regole in WPF e Avalonia |
| 5.3 · CLI/API | #275 e #277 verificate | 15 casi CLI, codice 10 con policy non valida, pipe vuota e riga incompleta con scadenza |
| 5.4 · Compatibilità d’uso | #275 e #277 verificate | [Matrice](docs/audit/KEEPASS_AUTOMATION_COMPATIBILITY.md) con quattro flussi e limiti. Nessuna compatibilità binaria promessa |

Il [registro 5.1–5.4](docs/audit/KEEPASS_PHASE_5_PLAN.md) conserva le dipendenze. Le priorità delle note storiche valgono per i rispettivi commit.

## Chiusura della Fase 4 · 29 dicembre 2026

La [PR #271](https://github.com/FuryGamingASD/SQLitePass/pull/271) è integrata in `8f7cd5eac86e6ca79af3be14858d03988957cd72` dopo #268, #269 e la riconciliazione #270. [Revisione indipendente](docs/audit/KEEPASS_PHASE_4_PLAN.md) superata **5/5**. Verificati audit dopo rekey, conflitti tra Cestino e modifiche ai discendenti, nuova scelta `UseSource` su destinazione modificata, ETag WebDAV e ripetizione `KeepDestination` con snapshot invariato e una sola decisione. La suite permanente prova anche la riapertura.

- Copia pulita del commit, SDK 10.0.404, restore locked e build Release shared e Legacy WPF con `--warnaserror` senza errori o avvisi. Debug e Release **1.083/1.083** ciascuna. Verifier UI **1.680** layout e **10/10** controlli multi-vault. Check richiesti superati e workflow Verify, CodeQL e Semgrep verdi su main.
- Copia isolata per le prove aggiuntive, **43/43** inclusi 25 test merge, 13 WebDAV e cinque indipendenti in variante estesa. Simulazione offline separata superata. `ExpectedTests=1083` resta corretto. La prova su server WebDAV reale resta aperta.
- Aggiornati solo README, CHANGELOG, HANDOFF, guide `MULTI_VAULT_MERGE.md` e `WEBDAV_REMOTE_VAULTS.md`, `THREAT_MODEL.md`, matrice dati, catalogo, roadmap, scaletta, registro Fase 4 e nuovo piano Fase 5. Corrette la marcatura 4.5 e la ripartizione Navigazione (4 complete e 3 parziali). Nessuna nuova funzione di Fase 5, nessun cambio a Format 2.

## Vincoli da conservare

1. Verificare su ogni nuovo main le dipendenze in [5.0](docs/audit/KEEPASS_PHASE_5_PLAN.md). Nessuna ulteriore PR di ricognizione della Fase 4 se non emerge una regressione.
2. Preservare il flusso #244, gli stash esistenti e gli altri worktree. Non applicare, riscrivere o eliminare gli stash.
3. Mantenere SQLite Format 2 e la distinzione fra broker Core #254 e direct fill #258. Conservare separata l’interoperabilità manuale con server WebDAV reali.
4. Eseguire i lotti in ordine e rispettare [AGENTS.md](AGENTS.md) per sicurezza, test, documentazione e merge. Non spuntare voci sulla sola base del piano.

## Esito del controllo di ingresso 4.0

- Commit esaminato `d7252f0`, dopo PR #262. La working copy iniziale era pulita su `main`; sono stati conservati gli stash `3ca52ce` e `d4f4f13` e non sono stati modificati gli altri worktree.
- Le 24 caselle dei contratti delle Fasi 1–3 restano complete nel perimetro documentato. Non è stato trovato un difetto riproducibile o un requisito implementabile aperto in quelle fasi. Le verifiche esterne di accessibilità, browser installati, stampa e prodotti KeePass originali restano separate.
- La prima riga eseguibile era 4.1. Sono state introdotte sessioni WPF/Avalonia indipendenti, lease fisico del vault, lock singolo/globale e proprietà univoca delle integrazioni desktop. Il formato Format 2 non è stato modificato.
- Verifica locale 4.1: suite Debug e Release **1.031/1.031**, build Release shared e Legacy WPF con zero warning/errori, UI verifier **1.620** layout, `git diff --check` superato. L’artefatto finale `artifacts/verification/phase4-4_1-ci-closeout-20261229-012325` include `multi-vault-results.json`, con tutte le dieci asserzioni sintetiche vere, compreso il rifiuto cross-process sullo stesso file. I due run CI [52415371244](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52415371244) e [52415378013](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52415378013) hanno superato Linux x64 e Windows, incluso XWayland su Linux. Le identità Linux usano device, mount ID, inode e birth time, con handle mantenuto solo quando birth time manca; Windows include la data di creazione. Le verifiche native di screen reader, contrasto e DPI restano fuori da questa prova sintetica.

## Revisione precedente della Fase 1–3 · PR #261

- [Scaletta](docs/audit/KEEPASS_PARITY.md) con 4/4, 8/8 e 12/12 caselle verificate nel perimetro documentato. Dopo la chiusura del catalogo per 4.1, [KEEPASS_FEATURE_CATALOG.md](docs/audit/KEEPASS_FEATURE_CATALOG.md) conta **28 complete, 15 parziali, 4 mancanti, 1 fuori ambito**. Riconciliati README, CHANGELOG, guida vault e report KEEPASS_* in docs/audit.
- SDK 10.0.404, restore locked e build Release shared e WPF senza avvisi. **1.024/1.024** in Debug e in Release. Ripetuti anche 126 casi mirati delle righe 1–10, 77 browser .NET e 8 Node. Verifier WPF **1.620** layout in memoria in `artifacts/verification/parity-review-20261228-220322474` nel worktree di verifica. Nessun artefatto da committare. `ExpectedTests` e `ExpectedUiCases` già allineati.
- Ripetuti il verifier Windows UIA sintetico e i confronti con KeePass 2.61.1.0 su 45 profili, XML 1.x/2.x e tre fixture KDBX. [CI del commit](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52382019929) con prove desktop Windows, Linux e XWayland. Nessuna prova fisica di accessibilità, stampa o browser installato dichiarata superata.
- Per l’ambiente di sviluppo servono .NET, Git e gh. Le prove dell’estensione usano Node, quelle indipendenti Windows PowerShell e KeePass. Solo dati sintetici. Nessuna pubblicazione di host o estensioni.

## Archivio tecnico della PR #261

Le note fino alla tabella permanente documentano le prove precedenti. L’ordine di lavoro è definito in apertura.

## Completed Work & Key Files

- `SQLitePass.Kdbx/Crypto/Argon2Kdf.cs`, `SQLitePass.Kdbx/Kdbx/KdbxHeader.cs`, `SQLitePass.Core/Models/KdbxExportOptions.cs` and `SQLitePass.Core/Services/KdbxImportService.cs` support KDBX Argon2 v1.0 and v1.3 for both Argon2d and Argon2id. Import/export limits and the v1.3 default remain in force.
- `SQLitePass.Tests/KdbxImportTests.cs` covers all four algorithm/version combinations and rejects unsupported versions. `SQLitePass.InteropVerifier/Program.cs` can create synthetic KDBX 4.1 exports with `--argon2-v10` for independent KeePass verification.
- `scripts/Verify-KeePassImportProfiles.ps1`, `scripts/Verify-KeePassXmlInterop.ps1` and `SQLitePass.WindowsImport.Verification` have passed against KeePass 2.61.1.0 or synthetic native UI Automation. The 45 file profiles, XML 1.x/2.x and Windows-assisted import contracts are recorded in the corresponding guides.
- README, CHANGELOG, `docs/KDBX_INTEROPERABILITY.md`, `docs/KEEPASS_XML_INTEROPERABILITY.md`, `docs/KEEPASS_IMPORT_INVENTORY.md`, the four phase/catalog reports, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, `scripts/Verify-ReleaseArtifacts.ps1` and this handoff record the closed Phase 1/2 contracts, evidence and marginal notes.
- Browser direct fill spans `browser/extension/`, `SQLitePass.BrowserNativeHost/`, `SQLitePass.Core/Services/BrowserDirectFillProtocol.cs`, shared `SQLitePass.BrowserIntegration` transport and the Avalonia/WPF clients. Its catalog item remains partial pending installed-browser and lifecycle checks. Do not publish host or extension artifacts.

## Architectural Decisions & Trade-offs

La rappresentazione nativa resta SQLite e KDBX/XML rimangono boundary di import/export. Argon2 v1.3 resta il default di export; v1.0 è configurabile per interoperabilità e viene testato con entrambi i tipi di Argon2 entro i limiti esistenti. Non è stato modificato lo schema SQLite né il payload Format 2. L’export KDBX 3.1 continua a rifiutare opzioni incompatibili invece di perdere dati.

Il closeout delle tre voci Phase 2 riguarda i contratti implementabili documentati. KDBX mantiene limiti e report delle proprietà non rappresentabili. XML 1.x non ha campi per gruppi vuoti/impostazioni, Cestino, tag, allegati, Auto-Type e cronologia. I 61 provider KeePass 2.62 sono inventariati e mappati, con 45 profili file verificati con KeePass 2.61.1.0. Le prove con PassKeeper 1.2 e Steganos 2007 originali non sono state eseguite perché i prodotti non sono installati.

Il direct-fill browser resta parziale per installazione/aggiornamento dell’host, Edge/Firefox/Linux e lifecycle live, compresa l’osservazione WPF. La pagina web approvata può leggere le credenziali inserite e software eseguito dallo stesso utente OS può collegarsi al pipe. Firefox è supportato dal codice, mentre Safari, store e Wayland nativo non sono coperti. Nessun artefatto browser è stato pubblicato. Alla #261 entrambi gli stash erano preservati e la Fase 4 era sospesa.

## Verification & Test Results

Verifiche locali della chiusura interoperabilità Fase 2:

```powershell
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.InteropVerifier/SQLitePass.InteropVerifier.csproj --no-restore --verbosity minimal
dotnet run --project SQLitePass.WindowsImport.Verification -c Release --no-restore --verbosity minimal
git diff --check
```

Esiti: suite Debug e Release **1.024/1.024**; entrambe le build Release hanno **0 warning e 0 errori**; InteropVerifier compilato senza warning/errori; verifier Windows UIA sintetico superato. `scripts/Verify-KeePassImportProfiles.ps1` ha verificato i 45 profili file con KeePass **2.61.1.0**. `scripts/Verify-KeePassXmlInterop.ps1` ha verificato XML 1.x/2.x nelle due direzioni. L’interoperabilità KDBX indipendente ha confermato import ed export Argon2 v1.0 con KeePass 2.61.1.0. I file e i vault erano sintetici e temporanei.

CI PR #261 sull’head aggiornato `e8b8d9aa7517e9390e7217c5ad393f4d168287c4`: Windows, Linux x64, Analyze C#, Semgrep e Assemble superati. Riepilogo CodeQL neutro e attestazioni release saltate. CI post-merge sul commit `0902c514eb521fd08a405f266524dd2471a27808`: Verify Linux/Windows/Assemble, CodeQL e Semgrep tutti superati.

Verifiche del batch Fase 1 accessibilità:

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj --no-restore --verbosity minimal --filter "FullyQualifiedName~LocalizationTests|FullyQualifiedName~AvaloniaWorkspaceTests|FullyQualifiedName~EntryColumnWidths"
dotnet run --project SQLitePass.UI.Verification -c Release --no-restore -- artifacts/verification/accessibility-parity-20261229
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
git diff --check
```

Esiti: test mirati **19/19**, UI verifier **1.620** casi, suite Debug **1.020/1.020**, `git diff --check` superato. `ui-render-results.json` indica `WindowsShown=false`, `SendInputUsed=false`, `NativeDpiValidated=false`, `NativeAssistiveTechnologyValidated=false`, `NativeHighContrastValidated=false` e `HighContrastPaletteSimulated=true`. Questi test sono in aggiunta alle verifiche Phase 2 sopra riportate.

Comandi eseguiti per il batch browser precedente:

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj --no-restore --verbosity minimal --filter "FullyQualifiedName~Browser"
node --test browser/extension/test/*.test.js
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.UI.Verification -c Release --no-restore --warnaserror
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/browser-direct-fill-post-e2e-check-20261228
dotnet publish SQLitePass.BrowserNativeHost/SQLitePass.BrowserNativeHost.csproj -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=true -warnaserror
dotnet publish SQLitePass.BrowserNativeHost/SQLitePass.BrowserNativeHost.csproj -c Release -r linux-x64 --self-contained true -p:RestoreLockedMode=true -warnaserror
git diff --check
```

Esiti locali: browser .NET **77/77**, Node **8/8**, Debug **1.020/1.020**, Release **1.020/1.020**, build Release shared e `LegacyWpf.slnx` con **0 warning/0 errori**, UI verifier **1.620** layout, publish self-contained win-x64 e linux-x64 superati. CI PR #258: Windows, Linux x64, Analyze C#, Semgrep SAST/OSS e Assemble passati; CodeQL neutro e attestazione release skipped per la configurazione storica/non-release. Il primo build `LegacyWpf.slnx` locale è fallito per `SQLitePass.WindowsImport.Verification/obj/project.assets.json` assente. Il restore locked sopra lo ha risolto e il build ripetuto è passato. La verifica E2E non è completata: Chrome è installato, ma il selettore nativo della cartella non era controllabile e nessuna estensione è stata caricata. Le registrazioni temporanee Chrome/Edge sono state rimosse e il server sintetico è stato fermato. L’output di pubblicazione e i file sintetici sotto `artifacts/verification/browser-direct-fill-e2e-win-20261228` restano artefatti locali ignorati da Git.

## Known Issues, Risks & Open Questions

Il catalogo del batch Fase 5 conta **33 complete, 14 parziali, 0 mancanti e 1 fuori ambito**. Restano esterne le sessioni native screen reader/contrasto/DPI, stampanti reali, PassKeeper e Steganos originali, ulteriori produttori KDBX/XML, ambienti browser/Wayland non verificati e l’interoperabilità con server WebDAV reali. Browser E2E non completato: il selettore nativo cartelle ha impedito il caricamento dell’estensione; le registrazioni temporanee sono state ripristinate e il server sintetico è stato fermato. La pagina web approvata può leggere le credenziali inserite e software eseguito dallo stesso utente OS può collegarsi al pipe. Nessun browser o artefatto è stato pubblicato. Un arresto forzato della recovery può lasciare il candidato cifrato nello staging univoco senza pubblicare la destinazione. Lo stdin inattivo è coperto su Linux e Windows dopo #277. L’audit con un server WebDAV reale resta aperto.

## PRIORITÀ E STATO DEL PIANO KEEPass

Le quattro righe di Fase 1, le quattro di Fase 2 e le tre di Fase 3 rappresentano i requisiti residui originari. Per la riga 11 distinguere sempre Core e riempimento diretto. Le altre tredici caselle della scaletta erano già completate alla base `dd9681e`. Il controllo 4.0 è passato; 4.1–4.5 sono integrate. La 4.5 è stata introdotta nella PR #267 e corretta nella PR #269, integrata in `60f90be27457790b968cc6084050614a46146d02`. Il follow-up d’idempotenza della PR #271 mantiene 25/25 test di merge e porta le suite complete Debug/Release a **1.083/1.083**. Le due build Release su `8f7cd5e` passano senza avvisi e il verifier UI ha reso 1.680 layout. Format 2 è invariato. I controlli manuali con un server WebDAV reale restano separati e sono descritti nel registro 4.5. Le caselle 6.1 e 6.2 sono integrate. La 6.3 resta aperta per la prova desktop dopo #281. Il catalogo dopo #293 conta **39 complete, 8 parziali, 0 mancanti e 1 fuori ambito**.

**Checkpoint del lotto corrente · base main dopo PR #311 · merge `6f95fd5`.** Il fix d’ordine misto è sul branch `codex/phase6-mixed-entry-order`. Review311 era rosso 4/8 prima del cambiamento, ora passa 8/8. Le suite Debug/Release passano 1.192/1.192 e i due build Release sono senza warning. Questa è evidenza locale pre-PR, non CI di PR o post-merge. Le altre indicazioni di questo registro mantengono le loro evidenze e dipendenze documentate. Argon2id resta l’unico KDF nativo Format 2. KeePass GUI resta 0/6; 6.4 attende il mandato.

| Voce | Stato e requisiti esatti | Prove, PR e dipendenze esterne |
| --- | --- | --- |
| 1 Gruppi, icone e cronologia | Completa. Il test d’icona storica parte con il riferimento corrente vuoto e controlla ReferenceCount, rimozione manuale, pruning per età e export/import KDBX/XML. Il test UI ripristina la revisione e verifica l’icona assegnata. | #235–#237, #245; `VaultSecurityTests.HistoricalOnlyIconSurvivesMaintenanceRestoreAndInterchange`, `AvaloniaVaultTests.SharedEditorRecoversAnEncryptedRevisionWithAttachmentAndCustomFields`; KeePass 2.61.1.0 verifica navigazione/Cestino (#237), mentre il test specifico dell’icona storica verifica i boundary KDBX/XML automatizzati. Test locale mirato 17/17. |
| 2 Template e default | Completa. I valori del modello, inclusi campi vuoti intenzionali, prevalgono sui default; template/duplicati usano UUID nuovi; il generatore automatico riguarda le nuove voci standard; i default Auto-Type/ricerca si ereditano dal gruppo. `MaintenanceHistoryDays`, soglia manutenzione, `Color`, cinque default `MemoryProtection` e altri KDF sono tracciati nelle rispettive voci e non bloccano i template. | #238; `EntryTemplateTests`, `VaultDefaultUserNameTests`, `AutoTypeAssociationStorageTests`, `Verify-KeePassRealInterop.ps1 -RequireTemplates`; KeePass 2.61.1.0. Test locale mirato 17/17. |
| 3 Ricerca e selezione | Completa per contratto bounded. Matrice: campi standard/custom/protetti e inclusioni/esclusioni; filtri combinati, scadenze, tag ereditati, gruppi/UUID/Cestino; XPath sul documento autenticato della vista, funzioni KeePass, regex e sintassi invalida; pagine/cursori, selezione multipagina, Ctrl+A, query/snapshot cambiati, lock, pulizia e conflitti atomici. `position()` e assi tra voci e gruppi fratelli hanno test permanenti. Vista normale e Cestino usano documenti XPath distinti, separati dall’ascendenza autenticata; limiti applicati durante la proiezione streaming. L’ordine è opzionale e cifrato nel payload Format 2, import/export KDBX e XML 1.x/2.x, senza migrazione; i payload legacy usano `CreatedAt` e UUID autenticati. Le prenotazioni automatiche batch considerano gli ordini espliciti già scritti nello stesso gruppo e non rinumerano i record esistenti. Restano esterne le sei aperture GUI KeePass 6.3. Regex NonBacktracking rifiuta lookaround/backreference e usa timeout; storico a cinque campi e allegati testuali entro 4 MiB. | #239–#242, #246, #305/#307/#312, Review306, Review311 e `MixedEntryOrderBatchTests`; `EntryXPathFunctionTests`, `Review306_*`, `Review311_*`, `MixedEntryOrder*`, `KdbxExportTests`, matrice e contratto in `docs/ADVANCED_SEARCH.md`. Suite locale Debug/Release **1.192/1.192**; #312 è integrata al merge `8085bee`, #313 al merge `aa7c785`, con Verify, CodeQL e Semgrep post-merge verdi. La voce 4 del catalogo 6.5 resta parziale fino alle verifiche GUI 0/6. |
| 4 Accessibilità | Completa per i contratti automatizzabili: focus, selezione, nomi nelle cinque lingue, scorciatoie, colonne e contrasto/scale simulate. | #247, #257 e #260, riconciliazione Fase 1; test locale mirato 19/19 e UI verifier 1.620 layout (`artifacts/verification/accessibility-parity-20261229`). Narrator/NVDA, Orca/AT-SPI, alto contrasto e DPI nativi sono nella nota esterna dopo le fasi, con procedura in `docs/KEYBOARD_ACCESSIBILITY.md`. |
| 5 KDBX 3.x/4.x | Completa per i contratti implementabili documentati. Argon2d/Argon2id v1.0 e v1.3 passano in import/export entro i limiti; l’export predefinito resta v1.3. Proprietà non modellate o non standard sono descritte dopo le fasi. | #248, #255, #256, PR #261; `KdbxImportTests.ImportsAndExportsBothKeePassArgon2Versions`, `Verify-KeePassRealInterop.ps1`, KeePass 2.61.1.0 ha aperto un export sintetico v1.0. |
| 6 XML KeePass 1.x/2.x | Completa per il perimetro bounded documentato. Parser senza DTD, transazione/rollback, report perdite, file atomici e scambio KeePass 2.61.1. XML 1.x non rappresenta gruppi vuoti/settings, Cestino, tag, allegati, Auto-Type o history; XML 2.x segnala proprietà non rappresentate e dati oltre i limiti. | #249 e PR #261; `KeePassXmlImportTests`, `KeePassXmlExportTests`, `AtomicXmlImportTests`, `scripts/Verify-KeePassXmlInterop.ps1`. XML è plaintext e richiede consenso; ulteriori versioni restano nota esterna. |
| 7 HTML/TXT e stampa | Completata automaticamente per anteprima/export dagli stessi campi/ambito, consenso password, output atomico, difesa destinazioni SQLite e cleanup su successo/errore/annullamento. | #250; spooler controllato. Pendono solo driver/stampanti fisici Windows e Linux, da registrare con sistema, driver, stampante ed esito in `docs/PRINT_REPORTS.md`. |
| 8 Adapter | Completa per l’inventario e i flussi supportati. I 61 provider KeePass 2.62 sono mappati, 45 profili file verificati con KeePass 2.61.1.0, altri percorsi hanno test Core/UI dedicati. PassKeeper 1.2 e Steganos 2007 originali sono note esterne. | #251 e PR #261; `KeePassImportProfileTests`, `ExternalImportAdapterTests`, `AssistedImportTests` per entrambi i mapping. `SQLitePass.WindowsImport.Verification` verifica il lettore comune su una finestra sintetica PassKeeper. |
| 9 Auto-Type, placeholder e TCATO | Completa nel contratto automatico documentato su Windows e X11/XWayland. Mantieni CMD limitato ai programmi consentiti, senza shell, elevazione o documenti. Wayland nativo richiede un backend separato. La readiness del peer TCATO Windows ora verifica anche il focus effettivo del campo e la CI del fix è pendente. Una sola hotkey globale aggrega candidati delle sessioni sbloccate, richiede scelta non ambigua e ricontrolla target, sessione e revisione. | #252 e batch 4.1; `AutoTypeTests`, `AutoTypeCandidateAggregatorTests`, `NativeAutoTypeVerification`, `MultiVaultVerification` con UUID/revisione coincidenti; PR #289 run 52844506965 ha riprodotto il failure nel verifier, dettaglio in `docs/audit/KEEPASS_PHASE_6_AUTOTYPE_REVIEW.md`. Ulteriori desktop e versioni KeePass restano esterni. |
| 10 OTP e scostamento orologio | Completata per confronto offline con UTC immesso dall’utente, incertezza bounded, scadenza campione e rilevamento salto clock; non cambia ora o OTP. | #253; `OtpClockComparisonTests`, `AvaloniaOtpClockDialogTests`. Per misure reali serve un riferimento UTC indipendente con incertezza stimabile, senza servizio di rete. |
| 11 Browser Core e fill diretto | **Core #254 completo** per autorizzazione non segreta, origine, tab, conferma, TTL, replay, binding a voce/revisione, lock e Cestino. **Direct fill parziale** in Avalonia e WPF. #299 passa il probe indipendente 8/8. La base main verificata è il merge #313 `aa7c785`; la suite Debug/Release resta 1.192/1.192, Node 51/51 e Browser .NET 86/86. La prova Chrome Windows 159 sul candidato `3224f7f` ha osservato un fill sintetico con submit count zero. Edge e Firefox restano attestazioni utente sullo stesso candidato. I manifest browser specifici separano Chromium e Firefox, ma il caricamento e l’aggiornamento live del pacchetto non sono attestati in questa sessione. `BrowserPipeLifecycleVerification`, `WpfLoginLeaseVerification` e `BrowserLockVerification` coprono avvio, trasferimento lease, lock dei due dialoghi, assenza di frame credenziali, arresto pipe e riconnessione sintetica controllata. Il nuovo controllo negativo ha riprodotto il falso positivo della pipe single-instance occupata; il verifier ora la distingue dalla pipe assente e il JSON richiede `BusySingleInstancePipeWasNotReportedStopped`. UI Verification Release rende 1.860 casi. | #254, #258, #259, batch 4.1, #293, #296, #299, #301, #303, #304, #308–#311. Restano installazione/aggiornamento reali, Linux e lifecycle live. 6.3 KeePass desktop resta 0/6; 6.4 attende mandato. [Procedure](docs/BROWSER_FORM_FILL.md). Nessuna pubblicazione. |

La distinta atomica separata “Impostazioni specifiche del database” è stata completata nel lotto A per `MaintenanceHistoryDays`, uso come default della manutenzione per età, colore database `Color` e cinque default `MemoryProtection`. Il committente ha deciso di mantenere Argon2id come unico KDF nativo di Format 2. Il significato degli “altri oggetti” da proteggere resta aperto solo se viene identificata una classe implementabile ulteriore. SQLitePass usa AES-256-GCM e SQLite; cipher e compressione KeePass appartengono al boundary KDBX. I flag `MemoryProtection` d’interchange non equivalgono a proteggere le stringhe nella memoria gestita.

Mantenere questa tabella permanente a ogni intervento. Le note successive sono storiche. Dopo il merge di #277 sono stati eseguiti 6.0 e la matrice 6.1 in #279. La robustezza storage 6.2 è chiusa nella PR #280. Per 6.3 resta il controllo desktop. Il dossier 6.4 è predisposto. La tabella conserva le undici righe originali senza sostituirle con il solo riepilogo delle fasi successive.

### Batch Fase 4.1 · PR #263 · sessioni indipendenti e lease fisici

- Branch `codex/phase4-multiple-vault-sessions`, base `d7252f0`. Due vault sintetici distinti restano aperti con gli stessi identificatori logici di vault, gruppo e voce e la stessa revisione. I payload visibili restano separati. La riapertura dello stesso file fisico viene rifiutata, una copia a percorso diverso è ammessa e il lock di A non blocca B.
- `VaultFileSessionLease` mantiene lease di processo e cross-process su percorso canonico e identità del file. Su Linux combina inode, birth time e mount ID e tiene aperto un handle read-only solo se la piattaforma non fornisce birth time. Su Windows l’identità fisica include la data di creazione. I callback e i watcher controllano la generazione della sessione. Le preferenze di colonne e gruppi si salvano per identità locale derivata dal percorso, con fallback di lettura per i dati storici `VaultId`.
- In entrambe le UI un solo proprietario attivo gestisce la hotkey globale e il pipe browser. L’Auto-Type globale aggrega le sessioni sbloccate, mostra il vault per ciascun candidato, richiede selezione non ambigua e ricontrolla target, sessione e revisione. Il browser non cerca tra vault. `Lock All Vaults` blocca tutte le finestre aperte. Il flusso #244 di cambio vault rimane invariato.
- I test mirati lease, alias, multi-window e clipboard passano. `AutoTypeCandidateAggregatorTests` copre collisioni UUID/revisione e fallimento fail-closed. La prova WPF multi-window usa due vault autenticati e verifica la mappatura del candidato alla finestra scelta. Una seconda istanza del verifier tenta l’apertura del file già leased e riceve il rifiuto atteso. Le correzioni Linux aggiungono inode, birth time e mount ID e mantengono l’handle solo quando il birth time non è disponibile. I run Verify `52415371244` e `52415378013` hanno entrambi superato Linux x64, Windows e XWayland. Analyze C#, Semgrep SAST e OSS sono passati; CodeQL è neutro e le attestazioni release sono saltate nella configurazione non-release. La suite Debug e Release locale passa **1.031/1.031**, entrambe le build Release hanno zero warning/errori, il verifier UI rende **1.620** casi e `git diff --check` passa.
- L’artefatto locale finale `artifacts/verification/phase4-4_1-ci-closeout-20261229-012325` contiene il UI verifier aggiornato. `multi-vault-results.json` conferma `SameVaultId`, `SameEntryIdAndRevision`, isolamento finestre, preferenze locali, rifiuto cross-process, disambiguazione Auto-Type, lock singolo/globale e schema Format 2 invariato. Nessun artifact generato entra nel commit.
- Nessuna modifica di schema o payload Format 2. Stash `3ca52ce` e `d4f4f13` non modificati. Nessun artefatto di verifica aggiunto al commit.
- Esito: PR #263 ha superato i check richiesti ed è squash-mergiata in `1b8d2bc06b46998d80070ad5039c853a52f7b0c3`. La prossima casella è 4.2, ora completata nella PR #264.

### Batch Fase 4.2 · PR #264 · modifiche esterne per sessione

- Branch `codex/phase4-external-vault-changes`, base `1b8d2bc06b46998d80070ad5039c853a52f7b0c3`, commit funzionale `a77ade1` (include la parametrizzazione della query sintetica d’integrità dopo l’alert Semgrep OSS). La CI della PR viene eseguita sul commit documentale finale prima di togliere il draft.
- Il controllo autenticato dei watcher rimane associato alla finestra e alla generazione del vault. Cambi timestamp senza modifica dello snapshot non causano prompt. Cambio DB/WAL/SHM di A non aggiorna B. Le due UI espongono reload o mantenimento della vista. Nell’editor sporco, conservare la bozza permette di continuare a modificare, ma il guard di revisione rifiuta il salvataggio stale. Reload riapre la revisione più recente.
- `SqliteStorageProvider.BindSessionLease()` verifica l’identità fisica prima e durante le operazioni. Se il file viene sostituito, il provider pulisce le chiavi e diventa read-only. La UI blocca solo quella sessione. Una `InvalidDataException` autenticata mantiene il percorso d’integrità read-only e viene distinta da sostituzione o race I/O. Nessuna modifica a schema o payload Format 2.
- Test aggiunti/coperti: sostituzione fisica in `VaultFileSessionLeaseTests`; lease associato allo storage, mutazione timestamp e conflitto revisione in `VaultSecurityTests`; isolamento di due finestre, notifiche, ricarica, integrità, bozza conservata e refresh successivo in `AvaloniaRecentVaultTests`. Sintetici, nessuna credenziale reale.
- Verifica locale: `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` **1.038/1.038**; suite Release **1.038/1.038**; build Release shared e `LegacyWpf.slnx` con **0 warning/0 errori**; UI verifier **1.620** layout in `artifacts/verification/phase4-4_2-final-20261229-023111`; `git diff --check` passato. `multi-vault-results.json` registra dieci asserzioni sintetiche vere. Gli artefatti restano fuori dal commit.
- README, CHANGELOG, guida `docs/EXTERNAL_VAULT_CHANGES.md`, parity, catalogo, roadmap, registro Fase 4, handoff e `scripts/Verify-ReleaseArtifacts.ps1` aggiornano la batch. Il catalogo è **29 complete, 14 parziali, 4 mancanti, 1 fuori ambito**. Il test atteso è **1.038**. I due stash `3ca52ce6cc9370a204abe2b872de6178b6f2fd9f` e `d4f4f13671a42a6d354edd8548a9375cb3ae4d74` sono invariati.
- Esito: PR #264 ha superato i check richiesti ed è squash-mergiata in `4f26fa45c081f3876a5084f03e3d86b38299dbda`. La prossima riga era 4.3, ora registrata nel batch seguente.

### Batch Fase 4.3 · PR #265 · copia e recupero verificati

- Commit di codice e test `16f7c78` e `95190f2` su `codex/phase4-verified-transfer-recovery`. La PR #265 raccoglie la validazione della copia secondaria e il recupero su percorso nuovo con staging privato, senza modifica del formato Format 2.
- Risultato: i backup secondari vengono riaperti e verificati per integrità SQLite, `VaultId` e autenticazione prima della sostituzione. `RecoverBackupCopyAsync` usa Online Backup, convalida i contenuti autenticati nel candidato, ricontrolla annullamento e disponibilità del percorso e pubblica senza sovrascrittura.
- Prove: 1.044/1.044 in Debug e Release; build Release shared e Legacy WPF a zero warning/errori; UI verifier 1.620 layout in `artifacts/verification/phase4-4_3-final-20261229-0218`; `git diff --check`. Test su WAL committato con lettore precedente, gruppi e Cestino, voci, allegati, campi, cronologia, revisioni, secondaria corrotta, errore, annullamento, destinazione occupata e processo terminato al checkpoint.
- Limite osservato: un arresto forzato bypassa la pulizia `finally` e lascia il candidato cifrato nella directory temporanea univoca. La destinazione non viene pubblicata. Il test elimina solo lo staging identificato come creato dall’operazione; il prodotto non esegue una pulizia automatica che potrebbe interferire con un recupero ancora attivo.
- Prove esterne: nessun test di perdita alimentazione, rimozione fisica del supporto o guasto hardware dichiarato. Il comportamento software è verificato su file sintetici locali.
- Esito: PR #265 ha superato i check richiesti ed è squash-mergiata in `e02912e1540163e1bdfe268724074644b260f632`. La prossima riga era 4.4, ora implementata nel batch seguente.

### Batch Fase 4.4 · PR #266 · merge autenticato tra copie

- Commit di codice e test `01db2b6` su `codex/phase4-conflict-aware-merge`. La PR #266 è in draft mentre vengono chiusi i documenti del batch e i check CI. `docs/MULTI_VAULT_MERGE.md` descrive il flusso e i limiti.
- `VaultMergeService` confronta base, sorgente e destinazione distinte e autenticate, con lo stesso `VaultId` e identità dei gruppi di sistema. La base è scelta dall’utente e l’app non ne può provare l’ascendenza. Le identità native `Id`, `KeePassUuid`, revisioni locali e tombstone d’interchange restano separate. Assenze non significano cancellazioni; ambiguità, edit concorrenti, conflitti Cestino, icone e gerarchie richiedono risoluzione esplicita.
- La revisione UI WPF/Avalonia non mostra i campi delle voci. Il Core rivalida gli snapshot, controlla la destinazione nel writer transaction, crea una recovery copy autenticata e verificata e applica le scelte alla sola destinazione. Un audit cifrato e bounded usa il `CustomData` già esistente del gruppo radice. Format 2 e `user_version=2` non cambiano.
- Verifica: suite Debug e Release **1.061/1.061**; `VaultMergeTests` **17/17** in entrambe; build Release shared e Legacy WPF a zero warning/errori; UI verifier **1.620** layout in `artifacts/verification/phase4-4_4-final-20261229-043045`; `git diff --check`. Sono coperti indipendenza, concorrenza, idempotenza, assenza, Cestino/restore, UUID/icona/tombstone ambigui, cicli, stale stamps, annullamento/rollback e esclusione dei discendenti eliminati da ricerca, riferimenti, Auto-Type e OTP.
- Limite: non esiste atomicità distribuita fra tre file. Non è stato aggiunto un test interattivo per i modal UI; dialoghi e localizzazioni sono coperti dalle build, dagli snapshot/verifier sintetici e dal test Core. Nessun provider remoto è dichiarato supportato.
- Esito: PR #266 ha superato i check richiesti ed è squash-mergiata in `4f6407b60f070b5da6b76c4851a465a33f73a6c0`. La riga successiva 4.5 è integrata in #267 e corretta in #269.

### Batch Fase 4.5 · PR #267 · apertura e trasferimento remoto WebDAV

- Commit codice e test `08ee842` e commit documentale `ce4991f` sul branch `codex/phase4-webdav-remote-provider`; la PR #267 raccoglie l’intero batch.
- Il controllo d’ingresso 4.0 resta superato sul commit `d7252f0`, dopo PR #262. Il confronto delle undici righe con la matrice delle Fasi 1–3 non ha trovato difetti riproducibili nei contratti implementabili. Le evidenze esterne documentate, incluse sessioni browser installate, rimangono distinte e non sono state presentate come implementazioni mancanti della 4.0.
- `WebDavVaultProvider` supporta solo URL HTTPS a risorsa WebDAV, class 2 e ETag forti. Non segue redirect, non conserva cookie e non usa credenziali predefinite. Limite 4 GiB; timeout di 30 secondi per richiesta e 30 minuti per trasferimento. Le credenziali WebDAV restano nel flusso corrente e non vengono salvate in URL, settings o log.
- Il login WPF/Avalonia scarica verso un percorso locale nuovo, verifica ETag prima/dopo, integrità, `FormatVersion=2`, `user_version=2`, credenziale e contenuto autenticato, poi apre il file locale. L’upload usa SQLite Online Backup, PUT di staging con nome nuovo e `If-None-Match: *`, verifica SHA-256 per rilettura, autenticazione della versione remota e del `VaultId`, lock esclusivo, recovery copy remota verificata, controllo ETag e MOVE condizionale. Il client non apre SQLite in diretta sulla rete e non sincronizza in background.
- Prove locali: `WebDavVaultProviderTests` **12/12**, dialogo Avalonia con URL HTTPS e pulizia del campo password, suite Debug/Release **1.074/1.074**, build Release shared e Legacy WPF a zero warning, UI verifier **1.680** layout in `artifacts/verification/phase4-4_5-webdav-final-20261229-0439`, `git diff --check`. I test coprono upload parziale, mismatch hash, revoca, timeout, class 1, ETag debole, lock e cambi remoti concorrenti, autenticazione e Format 2.
- Formato preservato: nessuna modifica a schema SQLite, payload o `user_version=2`. Gli stash `3ca52ce6cc9370a204abe2b872de6178b6f2fd9f` e `d4f4f13671a42a6d354edd8548a9375cb3ae4d74` restano invariati. Gli artefatti verifier sono locali e non fanno parte del batch sorgente.
- Prova esterna ancora aperta: non è disponibile un server WebDAV reale per test di interoperabilità. Il manuale deve registrare implementazione/versione server, apertura, upload, lock, recovery copy e conflitto con vault e credenziali sintetici. Il supporto resta limitato al profilo documentato in `docs/WEBDAV_REMOTE_VAULTS.md`.
- Il catalogo diventa **30 complete, 14 parziali, 3 mancanti e 1 fuori ambito**. Il conteggio del merge Fase 4 era **1.082** test in Debug e Release. I browser Chrome/Edge installati e il direct fill #258 restano separati. La Fase 4.5 è l’ultima casella del registro; nessun lavoro delle Fasi 5 o 6 è iniziato.
- Esito: la funzionalità iniziale della PR #267 e la correzione affidabilità della PR #269 sono integrate; #269 è squash-mergiata in `60f90be27457790b968cc6084050614a46146d02`. I check richiesti sono passati. Il controllo con server reale resta manuale perché in questo ambiente non è installato o configurato un server WebDAV.

### Correzione Fase 4.4 · affidabilità del merge dopo la revisione di `8934310`

- PR #268, branch `codex/phase4-4_4-merge-reliability`, base `8934310`. Le regressioni sono state aggiunte prima del codice e confermate rosse: audit non leggibile dopo rekey, transizioni source/destination con due direzioni mancanti e conflitti duplicati su gruppi annidati, decisione `UseSource` ripetuta non applicata, race dopo GET finale WebDAV accettata come successo.
- I sette nuovi casi 4.4 verificano rekey con chiusura/riapertura, spostamento e ripristino in entrambi i rami con entry annidata, nuova scelta dopo modifica destinazione, idempotenza senza cambiamenti e conservazione della scelta del Cestino quando viene selezionata la destinazione. `VaultMergeTests` passa 24/24 in Debug e Release. Le suite complete Debug/Release passano 1.082/1.082.
- Le tracce d’audit che si autenticano con la chiave corrente vengono decifrate e ricifrate durante la rotazione nella stessa transazione. Una traccia già non autenticabile resta opaca e invariata. Il rilevatore usa il lato che ha cambiato l’ascendenza e applica il sottalbero del lato scelto. L’impronta include gli snapshot base/sorgente/destinazione.
- Format 2, schema e `user_version=2` invariati. I test WebDAV e il relativo codice sono esclusi da questo branch e conservati per la PR 4.5 separata. Il server reale non è disponibile e resta un gate manuale aperto.
- Il catalogo resta **30 complete, 14 parziali, 3 mancanti e 1 fuori ambito**. `ExpectedTests` è aggiornato a **1.082** nel batch 4.5. PR #268 è squash-mergiata in `699588139f95470710fe5d84305fb1cc7b24307e`; CI Windows/Linux, Semgrep e Analyze C# sono passati, CodeQL e attestazione release saltati secondo il flusso previsto.

### Follow-up idempotenza `KeepDestination` · PR #271

- Sul codice integrato di #268 il test di ripetizione `KeepDestination`, dopo chiusura e riapertura, falliva perché la seconda applicazione restituiva `AlreadyApplied=false`. L’audit della prima scelta modifica l’autenticazione della destinazione e rende differente lo stamp usato dalla chiave precedente.
- Il record protetto conserva ora un fingerprint del contenuto autenticato risultante. La normalizzazione esclude i record di audit e la revisione del gruppo radice incrementata per salvarli. La ripetizione con le stesse scelte e lo stesso risultato restituisce `AlreadyApplied=true`, non cambia lo snapshot e non duplica il record.
- `KeepDestinationDecisionIsIdempotentAfterReopenWithoutRecordChanges` verifica una traccia; `ASecondUseSourceDecisionAppliesAfterDestinationChangesAndRemainsIdempotentWhenUnchanged` riapre la destinazione, modifica una voce, applica nuovamente `UseSource` e verifica che la ripetizione senza nuove modifiche non cambi snapshot o numero di tracce.
- `VaultMergeTests` passa **25/25**. Le suite Debug e Release passano **1.083/1.083**. `scripts/Verify-ReleaseArtifacts.ps1` attende 1.083 test. Format 2, schema e `user_version=2` invariati. PR #271 integrata in `8f7cd5e` e verificata indipendentemente.

### Correzione Fase 4.5 · PR #269 · versione WebDAV legata ai byte verificati

- [PR #269](https://github.com/FuryGamingASD/SQLitePass/pull/269), branch `codex/phase4-4_5-webdav-final-version`, base merge PR #268 `699588139f95470710fe5d84305fb1cc7b24307e`. Il test `ConcurrentChangeAfterFinalGetCannotBeReturnedAsVerifiedUploadVersion` è stato aggiunto prima del fix e falliva senza eccezione sul codice originale.
- Dopo MOVE, il provider acquisisce un ETag forte, verifica con GET condizionale e SHA-256 che i byte coincidano con lo snapshot, poi richiede HEAD e confronta l’ETag. Se la risorsa cambia fra GET e HEAD, l’upload segnala `WebDavRemoteConflictException` e non restituisce la versione concorrente.
- `WebDavVaultProviderTests` passa **13/13** in Debug e Release. La suite completa passa **1.082/1.082** in Debug e Release. Le build Release shared e Legacy WPF con `--warnaserror` passano a zero warning/errori. UI verifier **1.680** layout in `artifacts/verification/phase4-reliability-20261229-081239`; `git diff --check` passato.
- Format 2, schema e `user_version=2` invariati. Sono conservati i 29 test originari di merge e WebDAV, più i sette nuovi casi 4.4 e il singolo caso 4.5. Gli stash `3ca52ce6cc9370a204abe2b872de6178b6f2fd9f` e `d4f4f13671a42a6d354edd8548a9375cb3ae4d74` restano intatti.
- I check Windows/Linux, Analyze C# e Semgrep di PR #269 sono passati. Il server WebDAV reale non è disponibile. L’interoperabilità resta un audit manuale aperto e non è dichiarata superata. La correzione successiva di idempotenza è tracciata nella PR #271.

### Batch precedente — Chiusura interoperabilità Fase 2

- Il batch parte da `1049748` sul branch `codex/phase2-interoperability-closeout`. I quattro casi `KdbxImportTests.ImportsAndExportsBothKeePassArgon2Versions` coprono Argon2d/id × v1.0/v1.3; un test aggiuntivo rifiuta `V=0x11`.
- PR #261 è squash-mergiata in `main` come `0902c514eb521fd08a405f266524dd2471a27808`. CI PR e post-merge sono verdi; il riepilogo CodeQL della PR è neutro e le attestazioni release sono saltate.
- Argon2 v1.0 e v1.3 passano in entrambi i versi. Un export sintetico KDBX 4.1 v1.0 è stato aperto da KeePass 2.61.1.0. Nessuna migrazione SQLite o modifica a Format 2.
- KeePass 2.61.1.0 verifica i 45 profili file e i profili XML 1.x/2.x. Il verifier Windows UIA sintetico passa. Il conteggio aggiornato è **27 complete, 16 parziali, 4 mancanti e 1 fuori ambito**.
- Le suite Debug/Release hanno **1.024/1.024** test; build Release shared e WPF senza warning, verifier InteropVerifier compilato. PR #260 aveva un primo fallimento intermittente nel test Windows Auto-Type nativo; il rerun dello stesso commit `7e2576f` è passato senza cambi di codice e #260 è stata integrata in `1049748`.

### Batch precedente — Riempimento browser diretto

- La PR #258 è squash-mergiata in `main` al commit `47e29b2`; il batch aggiunge l’integrazione parziale per client Avalonia e Chrome/Edge.
- Il flusso usa estensione MV3, host nativo, pipe locale, dialogo con selezione/consenso, lettura autenticata e ricontrollo origin/tab/entry revision. La DOM injection rifiuta input ambigui e `new-password`; non esegue submit.
- Test locali **77/77** .NET browser, **8/8** Node, **1.020/1.020** Debug e Release. Build Release shared e `LegacyWpf.slnx` senza warning/errore, UI verifier 1.620 casi e publish self-contained win-x64/linux-x64 passati.
- Il test Chrome con dati sintetici si è fermato sul selettore nativo delle cartelle, prima del caricamento dell’estensione. Le registrazioni temporanee sono state ripristinate e il server arrestato. La voce catalogo rimane parziale. Questa era la situazione precedente alla verifica di ingresso 4.0.

### Batch precedente — Riconciliazione Fase 1

- #237 (gerarchie/navigazione), #238 (template/default), #245 (icona storica e matrice Fase 1) sono integrate; #239–#247 chiudono ricerca/selezione e automatismi d’accessibilità.
- `HistoricalOnlyIconSurvivesMaintenanceRestoreAndInterchange` copre report di manutenzione, removal/prune, export/import KDBX/XML e conteggio di una sola referenza storica. `SharedEditorRecoversAnEncryptedRevisionWithAttachmentAndCustomFields` copre il ripristino UI.
- Test mirati locali: 17/17 icone/storico/template/default, 13/13 ricerca/selezione, 19/19 accessibilità/workspace/localizzazione/colonne; UI verifier 1.620; suite Debug completa 1003/1003.
- Branch corrente `codex/phase1-priority-reconciliation`, base `2a7dae7`. Dopo il completamento dei test e la revisione del diff, aprire una PR documentale coesa. La prossima voce obbligatoria è il controllo dei residui KDBX #256 nella matrice dei contratti, prima di procedere agli interventi XML, report/stampa e adapter.

### Registro storico

La PR #252 ha verificato TCATO nativo con sostituzione esterna, fallback e ripristino Windows. La PR #253 aggiunge il confronto UTC offline. Il lotto 11 completa il contratto Core browser.

La PR #241 (`c2d8580`) ha aggiunto la catena dei gruppi antenati alla ricerca XPath e corretto la selezione dei nodi. Sei casi sono stati verificati con KeePass 2.61.1.0. Le suite Debug e Release hanno superato 713 test.

La PR #240 (`0c741cc`) ha aggiunto le funzioni XPath KeePass con limiti di esecuzione e pulizia dei dati di ricerca. Le suite Debug e Release hanno superato 711 test e il verifier UI 1.560 layout.

La PR #236 (`859db9a`) ha completato la misura KeePass della cronologia nei nuovi vault KDBX. I vault preesistenti mantengono la policy JSON. #235 ha preservato i metadati dei gruppi di sistema e #234 ha chiuso la Fase 0. Le note seguenti precedono questo batch.



# 27 dicembre 2026 — Fase 1, metadati dei gruppi di sistema KDBX

- Base 3a14c8b, PR #234 integrata dopo le verifiche di piattaforma, analisi e assemblaggio, branch remoto eliminato. Fase 0 chiusa 6/6. Branch codex/keepass-special-group-metadata.
- VaultImportGroup, KdbxImportPlan e KdbxImportService applicano la proiezione validata anche a radice e Cestino. Nomi locali e identità SQLite restano invariati. Scrittura autenticata unica dei gruppi di sistema con revisioni, controllo di icone e regole, pulizia dei dati temporanei. Nessuna migrazione di Format 2.
- KdbxExportService corregge la riattivazione delle voci cancellate riprodotta con Cestino disabilitato. La regola del 24 dicembre viene sostituita per il solo caso popolato. Il flag rimane falso, l'UUID del Cestino viene esportato, ricerca e Auto-Type sul gruppo sono disattivati. L'UUID resta vuoto se il Cestino è disabilitato e vuoto. I vecchi export senza UUID non sono classificabili per nome.
- SQLitePass.InteropVerifier/Program.cs e scripts/Verify-KeePassRealInterop.ps1 controllano il caso con KeePass 2.61.1.0 e Core. Riletti anche i tre file indipendenti. KdbxImportTests, KdbxExportTests e LocalizationTests coprono i contratti. Aggiornate le cinque lingue, README, CHANGELOG, guide GROUP_NOTES, CUSTOM_ICONS, fixture, i quattro report KEEPASS_* e ExpectedTests in scripts/Verify-ReleaseArtifacts.ps1.
- Restore locked, 12/12 mirati, Debug e Release 671/671, due build Release senza warning, verifier UI 1.560 casi in artifacts/verification/system-groups-20261227-210752437, verifica automatica dei subtotali e git diff --check puliti. Attendere CI prima del merge. Prossimo punto della prima voce di Fase 1, differenza tra dimensione JSON e misura KeePass della cronologia. Rimangono i limiti di rappresentazione di LastTopVisibleEntry e la struttura piatta del Cestino. Catalogo 48 = 16 complete, 26 parziali, 5 mancanti, 1 fuori ambito.

# 27 dicembre 2026 — Fase 0, fixture e inventario

- Base ba048bf dopo #233, con cancellazione del ramo remoto. Tutte le PR iniziali e quelle sopraggiunte durante l'allineamento risultano integrate. Prima modifica di parità sul ramo codex/phase0-rich-keepass-fixtures.
- SQLitePass.Tests/Fixtures/create-keepass-kdbx41-fixture.ps1 produce real-keepass-2.61.1-kdbx41-fixture.kdbx con la libreria KeePass installata, esclusivamente dalla fixture sintetica con hash fissato. Aggiornati SQLitePass.Tests.csproj, KdbxImportTests.cs e Fixtures/KDBX-PRODUCER-FIXTURE.md. Tre casi parametrizzati sostituiscono due prove disomogenee. La fixture del writer SQLitePass rimane separata. Format 2 invariato.
- README, CHANGELOG, docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md, KEEPASS_PARITY.md, KEEPASS_FEATURE_CATALOG.md e KEEPASS_GAP_ROADMAP.md aggiornati. Fase 0 completa, sei criteri su sei. Verifica delle sei aree del catalogo, **48 = 16 complete, 26 parziali, 5 mancanti, 1 fuori ambito**. La voce adapter era diventata parziale con #168. I vecchi totali nelle note storiche sono superati.
- scripts/Verify-ReleaseArtifacts.ps1 ora richiede 661 test. Restore locked, test mirati 4/4, Debug e Release 661/661, build Release shared e WPF senza avvisi, git diff --check pulito. Verify-KeePassRealInterop.ps1 superato su tutti e tre i file con KeePass 2.61.1.0 e Core. Nessun cambiamento di layout, rendering o hook nativo.
- Dopo CI e merge, prima voce di Fase 1. KdbxImportService.Walk e CreateNewVaultAsync trasferiscono icone e stato espanso dei gruppi ordinari, ma il percorso speciale di radice e Cestino omette proprietà. Verificare anche la conservazione dei tag e le differenze nella misura della cronologia. Rimangono le prove native e i limiti specifici delle Fasi 1–3. Nessun avvio della Fase 4.

# 27 dicembre 2026 — Chiusura allineamento Avalonia

- #232 Headless integrata in beb86d3, #231 Desktop in 4045307, entrambi i rami remoti eliminati dopo i check. #233 Fluent rigenerata da Dependabot con il lock dei test, poi riallineata a main correggendo i conflitti nel progetto Desktop e nel lock dei test. Desktop, Fluent e Headless risultano a 12.2.2. Aggiornata docs/THIRD_PARTY_NOTICES.md.
- Restore locked, build Release shared con zero warning, suite Release 660/660, startup Windows con profilo temporaneo e diff pulito. Attendere entrambi i job di verifica e assemblaggio prima di integrare #233. Segue Fase 0.

# 27 dicembre 2026 — Allineamento dipendenze Avalonia

- Integrate #105 (9d608a9), #230 (e80f950) e #26 (d282692, nessuna ulteriore modifica dopo #25). Entrambi i job per piattaforma e assemblaggio, Analyze C# e Semgrep superati. Eliminati i rispettivi rami remoti.
- #231 e #233, aperte durante l'allineamento, fallivano con NU1004. Aggiornare solo SQLitePass.Desktop/packages.lock.json lascia incoerente il riferimento Desktop in SQLitePass.Tests/packages.lock.json. Su #231 rigenerato il lock dei test per Avalonia.Desktop 12.2.2, restore locked riuscito, build Release senza warning, suite Release 660/660 e diff pulito. Seguire anche Headless #232 e Fluent #233. Prima voce di parità ancora da chiudere, fixture della Fase 0.

# 27 dicembre 2026 — Runtime Linux di SkiaSharp (#105)

- #25 integrata con squash 39f77f9, ramo remoto eliminato. Analyze C#, Semgrep, verifica e assemblaggio Windows/Linux verdi. Il riepilogo CodeQL neutro segnala la configurazione storica /language:csharp assente anche prima di #25. Il caricamento dei risultati correnti ha avuto successo. L'unica riga di #26 è già in main.
- Branch di #105 aggiornato con main. SQLitePass.Desktop.csproj usa una versione comune per SkiaSharp e NativeAssets.Linux. Aggiornati i lock Desktop e Tests e docs/THIRD_PARTY_NOTICES.md. Il runtime indiretto Linux 119 causava il fallimento di OtpQrImageDecoderTests con i binding 159.
- Restore locked, build Release shared e WPF senza warning, QR 5/5, Debug e Release 660/660, startup Avalonia Windows con profilo temporaneo e verifier WPF 1.560 casi (artifacts/verification/skia-pair-20261227-153511874). Hash di libSkiaSharp.so nel publish linux-x64 identico al pacchetto nativo 4.159.0. Diff pulito. Attendere la CI Linux e Windows prima del merge. Segue Fase 0, matrice fixture indipendenti.

# 27 dicembre 2026 — Allineamento CI di #25 e #26

- La richiesta corrente include le PR Dependabot aperte e supera l'indicazione del 25 dicembre. Main pulita aggiornata a e3bb11a. Entrambi i job Analyze C# fallivano per il disallineamento 4.39.3/4.39.7.
- Sul ramo di #25, .github/workflows/codeql.yml usa lo stesso pin di #26 anche per analyze. In .github/dependabot.yml il gruppo codeql-analysis mantiene insieme init e analyze. Nessuna modifica a permessi o condizioni dei check. #26 risulta ridondante dopo l'integrazione della coppia.
- Restore locked, parsing di entrambi gli YAML, confronto automatico dei pin e del gruppo, git diff --check superati. Attendere CI prima del merge. Segue #105 (Linux usa libSkiaSharp 119 con binding 159), poi Fase 0, matrice fixture KDBX 3.1/4.0/4.1.

# Session close — 25 December 2026 (documented import adapters — merged)

- Batch coeso della Fase 2 completato sul branch `codex/documented-import-adapters` e squash-mergiato in `main` tramite PR #229 come `9011e129bde0cd320aef8ad95d6996797c74efac` ([PR 229](https://github.com/FuryGamingASD/SQLitePass/pull/229)); il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`. La fase 4 non è iniziata.
- Enpass ricostruisce la prima cartella, mappa username/password/URL e conserva item originale, TOTP e attributi non modellati come dati protetti; Mozilla importa solo bookmark URL con percorso/descrizione/tag; Password Exporter mappa le sette colonne documentate, conserva i metadata form nelle note e rifiuta header `Encrypted: true`.
- Fixture `enpass-synthetic-export.json`, `mozilla-bookmarks-synthetic.json` e `firefox-password-exporter-synthetic.csv` contengono solo valori sintetici. Test mirati **4/4**, suite Debug **660/660**, suite Release **660/660**, build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` con **0 warning / 0 errori**, verifier UI headless `artifacts/verification/documented-import-adapters-20261225` con **1.560** casi, `git diff --check` pulito.
- Documentazione aggiornata in README, CHANGELOG, `docs/EXTERNAL_IMPORT_ADAPTERS.md`, `docs/audit/KEEPASS_PARITY.md`, `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md` e `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=660`). Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi.
- CI PR #229: Verify Linux/Windows duplicati, Analyze C#, Semgrep e Assemble verdi; CodeQL/attestazione skipped secondo configurazione. Prossimo lavoro: continuare solo con altri gap implementabili delle fasi 0–3; non iniziare la fase 4 e lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (Password Safe XML import — merged)

- Batch coeso della Fase 2 completato sul branch `codex/password-safe-xml-import` e squash-mergiato in `main` tramite PR #228 come `1a63fac` ([PR 228](https://github.com/FuryGamingASD/SQLitePass/pull/228)). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Core aggiunge un import Password Safe XML bounded; WPF e Avalonia espongono il comando localizzato. Campi standard, percorso gruppo puntato, date e custom fields XML sono mappati esplicitamente. `runcommand`, `autotype` e gli altri campi specifici del sorgente sono conservati come dati protetti per revisione e non vengono mai eseguiti o interpretati. Nessuna modifica a schema/Format 2; fase 4 non è iniziata.
- Aggiunti fixture/test con soli valori sintetici e validazione DTD/entity, duplicati, date/boolean, caratteri di controllo, dimensioni e numero record. Verifica locale: test mirati **3/3**, suite Debug **656/656**, suite Release **656/656**, build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` con `--warnaserror` e **0 warning / 0 errori**, `git diff --check` pulito.
- Il verifier UI headless `artifacts/verification/password-safe-xml-20261225` ha renderizzato **1.560** casi senza finestre o input desktop. I check PR Linux/Windows, Analyze C#, Semgrep e Assemble sono verdi; CodeQL/attestazione sono skipped secondo configurazione. Il primo duplicato Windows push ha esposto un test Avalonia flaky esistente e Coverlet su un carattere di controllo; il rerun è stato richiesto separatamente e non modifica il risultato PR.
- Documentazione aggiornata in README, CHANGELOG, `docs/EXTERNAL_IMPORT_ADAPTERS.md`, `docs/audit/KEEPASS_PARITY.md`, `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md`, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=656`). Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi.
- Prossimo passo: selezionare il successivo gap implementabile nelle fasi 0–3, mantenendo batch coesivi ed evidenza automatizzata; non iniziare la fase 4. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (parity checkpoint synchronization — merged)

- Il checkpoint aggregato di `docs/audit/KEEPASS_PARITY.md` è stato sincronizzato con lo stato reale dopo i batch #221–#226 tramite PR #227, squash-mergiata in `main` come `1834c3a`. Sono documentati suite Debug/Release **653/653**, fixture file-based XML 1.x/2.x, KeePass/Browser CSV, Bitwarden JSON e cinque adapter CSV esterni. Nessun codice/schema/UI cambia; fase 4 resta non avviata.
- Verifica CI PR #227: Verify Linux/Windows duplicati, Analyze C# e Semgrep verdi; CodeQL/attest skipped secondo configurazione. Il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (KeePass and browser CSV file fixtures — merged)

- Batch coeso della Fase 2 completato sul branch `codex/csv-file-fixtures` e squash-mergiato in `main` tramite PR #226 come `7ce9a3e` ([PR 226](https://github.com/FuryGamingASD/SQLitePass/pull/226)). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Aggiunte fixture `SQLitePass.Tests/Fixtures/keepass-synthetic.csv` e `browser-synthetic.csv` con soli valori sintetici e regressione file-based per `VaultImportFormat.KeePassCsv` e `VaultImportFormat.BrowserCsv`. Il test verifica campi standard, URL, note e percorso gruppo KeePass; nessuna modifica a schema, UI o fase 4.
- Verifica locale: test mirato **2/2**, suite Debug **653/653**, suite Release **653/653**, build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` con **0 warning / 0 errori**, `git diff --check` pulito. CI PR #226: Linux/Windows duplicati, Analyze C#, Semgrep e Assemble verdi; CodeQL/attest skipped secondo configurazione.
- Documentazione aggiornata in README, CHANGELOG, `docs/audit/KEEPASS_PARITY.md`, `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md`, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=653`). Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. I limiti dei formati CSV e gli audit reali restano espliciti.
- Prossimo passo: selezionare il successivo batch concreto ancora aperto nelle fasi 0–3, mantenendo la stessa evidenza automatizzata e senza iniziare la fase 4. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (KeePass XML 1.x file-path alignment — merged)

- Batch coeso della Fase 2 completato sul branch `codex/keepass-xml1-file-path` e squash-mergiato in `main` tramite PR #225 come `1f7e21a` ([PR 225](https://github.com/FuryGamingASD/SQLitePass/pull/225)). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Il test della fixture `SQLitePass.Tests/Fixtures/keepass-1.x-synthetic-export.xml` copia ora il resource in un file temporaneo e usa `ImportFromFileAsync` con `VaultImportFormat.KeePassXml1`, invece di importare direttamente una stringa. Le asserzioni bounded su gruppi annidati, escaping, campi standard, icona e scadenza restano invariate; nessuna modifica a schema, UI o fase 4.
- Verifica locale: test mirato **1/1**, suite Debug **651/651**, suite Release **651/651**, build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` con **0 warning / 0 errori**, `git diff --check` pulito. CI PR #225: Linux/Windows duplicati, Analyze C#, Semgrep e Assemble verdi; CodeQL/attest skipped secondo configurazione.
- Documentazione aggiornata in README, CHANGELOG, `docs/audit/KEEPASS_PARITY.md`, `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md`, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1`. Conteggio suite invariato **651/651**; conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Ulteriori versioni/produttori restano gate esterni.
- Prossimo passo: selezionare il successivo batch concreto ancora aperto nelle fasi 0–3, mantenendo la stessa evidenza automatizzata e senza iniziare la fase 4. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (KeePass XML 2.x file fixture — merged)

- Batch coeso della Fase 2 completato sul branch `codex/keepass-xml2-file-fixture` e squash-mergiato in `main` tramite PR #224 come `10f31f2` ([PR 224](https://github.com/FuryGamingASD/SQLitePass/pull/224)). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- La fixture XML KeePass 2.x prodotta da KeePass 2.61.1 viene ora copiata in un file temporaneo e importata attraverso il percorso bounded completo. Il test verifica titolo Unicode, password protetta, URL, tag e percorso gruppo; nessuna modifica a schema, UI o fase 4.
- Verifica locale: test mirato **1/1**, suite Debug **651/651**, suite Release **651/651**, build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` con **0 warning / 0 errori**, `git diff --check` pulito. CI PR #224: Linux/Windows duplicati, Analyze C#, Semgrep e Assemble verdi; CodeQL/attest skipped secondo configurazione.
- Documentazione aggiornata in README, CHANGELOG, `docs/audit/KEEPASS_PARITY.md`, `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md`, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=651`). Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Ulteriori versioni/produttori restano gate esterni.
- Prossimo passo: selezionare il successivo batch concreto ancora aperto nelle fasi 0–3, mantenendo la stessa evidenza automatizzata e senza iniziare la fase 4. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (external CSV adapter file fixtures — merged)

- Batch coeso della Fase 2 completato sul branch `codex/external-csv-file-fixtures` e squash-mergiato in `main` tramite PR #223 come `85ee7dd15d10e50b4abc2102ba6af40564526fde` ([PR 223](https://github.com/FuryGamingASD/SQLitePass/pull/223)). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Aggiunte cinque fixture CSV `SQLitePass.Tests/Fixtures/*-synthetic.csv` con soli valori sintetici e regressione file-based del registry per LastPass, 1Password, Dashlane, Keeper e Norton Identity Safe. Il test verifica campi standard, percorsi gruppo e custom fields protetti dove necessari; nessuna modifica a schema, UI o fase 4.
- Verifica locale: test mirato **5/5**, suite Debug **650/650**, suite Release **650/650**, build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` con **0 warning / 0 errori**, `git diff --check` pulito. CI PR #223: Linux/Windows duplicati, Analyze C#, Semgrep e Assemble verdi; CodeQL/attest skipped secondo configurazione.
- Documentazione aggiornata in README, CHANGELOG, `docs/audit/KEEPASS_PARITY.md`, `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md`, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=650`). Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Restano altri formati documentati e la validazione con prodotti sorgente reali come gate esterni.
- Prossimo passo: selezionare il successivo batch concreto ancora aperto nelle fasi 0–3, mantenendo la stessa evidenza automatizzata e senza iniziare la fase 4. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (Bitwarden JSON file fixture — merged)

- Batch coeso della Fase 2 completato sul branch `codex/bitwarden-json-fixture` e squash-mergiato in `main` tramite PR #222 come `aa0dec3` ([PR 222](https://github.com/FuryGamingASD/SQLitePass/pull/222)). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Aggiunta fixture `SQLitePass.Tests/Fixtures/bitwarden-synthetic-export.json` con soli valori sintetici e regressione file-based del percorso `VaultImportFormat.BitwardenJson`: cartelle annidate, campi login, URI secondario, TOTP conservato nelle note e custom fields protetti per dati carta/non modellati. Nessuna modifica a schema, UI o fase 4.
- Verifica locale: test mirato **1/1**, suite Debug **645/645**, suite Release **645/645**, build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` con **0 warning / 0 errori**, `git diff --check` pulito. CI PR #222: Linux/Windows duplicati, Analyze C#, Semgrep e Assemble verdi; CodeQL/attest skipped secondo configurazione.
- Documentazione aggiornata in README, CHANGELOG, `docs/audit/KEEPASS_PARITY.md`, `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md`, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=645`). Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. La validazione con il prodotto sorgente reale resta un gate esterno.
- Prossimo passo: selezionare il successivo batch concreto ancora aperto nelle fasi 0–3, mantenendo la stessa evidenza automatizzata e senza iniziare la fase 4. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (1PW / 1Password Pro TSV fixture — merged)

- Batch coeso della Fase 2 completato sul branch `codex/onepassword-pro-tsv-fixture` e squash-mergiato in `main` tramite PR #221 come `8e8b977e143ee162c03bc7249746ed690342c66b` ([PR 221](https://github.com/FuryGamingASD/SQLitePass/pull/221)). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Aggiunta fixture headerless `SQLitePass.Tests/Fixtures/onepassword-pro-synthetic.tsv` con soli valori sintetici e regressione file-based del profilo `OnePasswordProTsv`: fingerprint, mapping posizionale esplicito, custom field protetto per la colonna non mappata e rifiuto della sorgente modificata. Nessuna modifica a schema, UI o fase 4.
- Verifica locale: test mirato **1/1**, suite Debug **644/644**, suite Release **644/644**, build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` con **0 warning / 0 errori**, `git diff --check` pulito. CI PR #221: Linux/Windows duplicati, Analyze C#, Semgrep e assemble verdi; CodeQL/attest skipped secondo configurazione.
- Documentazione aggiornata in README, CHANGELOG, `docs/audit/KEEPASS_PARITY.md`, `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md`, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=644`). Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. La validazione con il prodotto sorgente reale resta un gate esterno.
- Prossimo passo: selezionare il successivo batch concreto ancora aperto nelle fasi 0–3, mantenendo la stessa evidenza automatizzata e senza iniziare la fase 4. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (TXT report export regression — merged)

- Batch coeso della Fase 2 completato sul branch `codex/report-txt-file-export` e squash-mergiato in `main` tramite PR #220 come `c348ca8eab20ac0302981d0fac4c7b29b6c25ade` (`Cover TXT report file export`). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Aggiunta la regressione del percorso `VaultPrintReportService.WriteFileAsync` per output TXT. Il test verifica sostituzione atomica della destinazione, testo literal senza escaping HTML, esclusione della password non selezionata e pulizia del temporaneo privato; nessuna modifica a schema/UI/Auto-Type/browser.
- File applicativi/documentali toccati: `SQLitePass.Tests/VaultPrintReportTests.cs`, README, CHANGELOG, catalogo/parity/roadmap e `scripts/Verify-ReleaseArtifacts.ps1` aggiornato a `ExpectedTests=643`.
- Verifica locale: test report mirato **1/1**; suite Debug **643/643**; build Release shared e Legacy WPF con `--warnaserror` senza warning/errori; suite Release **643/643**; `git diff --check` passato. CI PR #220: entrambi i run duplicati del workflow Verify hanno concluso con Linux, Windows e Assemble verdi; Analyze C# e Semgrep verdi; CodeQL/attestazione `skipping` come previsto.
- Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. La regressione rafforza l’evidenza TXT/HTML ma non chiude la prova su stampanti fisiche, che resta un gate esterno. Phase 4 non è iniziata; non toccare le PR Dependabot #25, #26 e #105.
- Prossimo passo: selezionare il successivo gap implementabile delle fasi 0–3, mantenendo batch coesivi e completando comportamento, test, audit/catalogo, changelog, roadmap, handoff e verifica CI prima di procedere oltre.

# Session close — 25 December 2026 (KeePass XML 1.x file fixture — merged)

- Batch coeso della Fase 2 completato sul branch `codex/keepass-xml1-file-fixture` e squash-mergiato in `main` tramite PR #219 come `380bb37a1ae0e37fedfce8665b3073129c50eeca` (`Add KeePass XML 1.x file fixture`). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Aggiunta la fixture plaintext `SQLitePass.Tests/Fixtures/keepass-1.x-synthetic-export.xml`, con soli valori sintetici, e la regressione di import da risorsa embedded. Il test verifica percorsi gruppo annidati, escaping XML, campi standard, icone standard e scadenza; nessuna credenziale reale, nessuna modifica a schema/UI/Auto-Type/browser.
- File applicativi/documentali toccati: fixture, `SQLitePass.Tests/KeePassXml1ExportTests.cs`, `SQLitePass.Tests/SQLitePass.Tests.csproj`, README, CHANGELOG, catalogo/parity/roadmap e `scripts/Verify-ReleaseArtifacts.ps1` aggiornato a `ExpectedTests=642`.
- Verifica locale: test fixture mirato **1/1**; suite Debug **642/642**; build Release shared e Legacy WPF con `--warnaserror` senza warning/errori; suite Release **642/642**; `git diff --check` passato. CI PR #219: entrambi i run duplicati del workflow Verify hanno concluso con Linux, Windows e Assemble verdi; Analyze C# e Semgrep verdi; CodeQL/attestazione `skipping` come previsto.
- Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. La fixture chiude l’evidenza file-based XML 1.x ma non l’intera voce, che resta parziale per i limiti del formato e gli audit reali ulteriori. Phase 4 non è iniziata; non toccare le PR Dependabot #25, #26 e #105.
- Prossimo passo: selezionare il successivo gap implementabile delle fasi 0–3, mantenendo batch coesivi e completando comportamento, test, audit/catalogo, changelog, roadmap, handoff e verifica CI prima di procedere oltre.

# Session close — 25 December 2026 (KDBX 4.1 rich file fixture — merged)

- Batch coeso delle fasi 0–2 completato sul branch `codex/kdbx-rich-fixture` e squash-mergiato in `main` tramite PR #218 come `1db2707e0f04f871c2b5b91cb097d39ef0d731df` (`Add rich KDBX 4.1 file fixture`). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Aggiunta la fixture cifrata `SQLitePass.Tests/Fixtures/rich-sqlitepass-kdbx41-fixture.kdbx`, generata dal writer SQLitePass con soli dati sintetici, più il test di import da file. La regressione verifica password, tag, allegato, storico, Cestino e il controllo che la password non compaia nei bytes cifrati. Nessuna modifica a schema SQLite, UI, Auto-Type o integrazioni browser.
- File applicativi/documentali toccati: `SQLitePass.Tests/KdbxImportTests.cs`, `SQLitePass.Tests/SQLitePass.Tests.csproj`, fixture KDBX e guida `SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md`, README, CHANGELOG, catalogo/parity/roadmap e `scripts/Verify-ReleaseArtifacts.ps1` aggiornato a `ExpectedTests=641`.
- Verifica locale: test fixture mirato **1/1**; suite Debug **641/641**; build Release shared e Legacy WPF con `--warnaserror` senza warning/errori; suite Release **641/641**; `git diff --check` passato. CI PR #218: entrambi i run duplicati del workflow Verify hanno concluso con Linux, Windows e Assemble verdi; Analyze C# e Semgrep verdi; CodeQL/attestazione `skipping` come previsto.
- Conteggio atomico invariato e aggiornato senza pesi: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**. La fixture rafforza l’evidenza di interoperabilità KDBX senza aggiungere una nuova unità atomica. Phase 4 non è iniziata; non toccare le PR Dependabot #25, #26 e #105.
- Prossimo passo: selezionare il successivo gap implementabile delle fasi 0–3, mantenendo batch coesivi e completando comportamento, test, audit/catalogo, changelog, roadmap, handoff e verifica CI prima di procedere oltre.

# Session close — 25 December 2026 (KDBX per-group navigation — merged)

- Batch fase 2 completato sul branch `codex/kdbx-group-navigation` e squash-mergiato in `main` tramite PR #217 come `f3679a1` (`Preserve KDBX per-group navigation`). Il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.

- Aperto il branch `codex/kdbx-group-navigation` dalla `main` sincronizzata per chiudere un residuo implementabile della fase 2 senza avviare la fase 4. Il boundary KDBX ora legge/scrive `Group/LastTopVisibleEntry`; `PwGroup.KeePassLastTopVisibleEntryId` è un campo additivo opzionale del payload autenticato Format 2 e i vault precedenti non richiedono migrazione.
- L’import valida che il riferimento sia un UUID non ambiguo di una voce figlia diretta, conserva il riferimento nei `VaultImportGroup`, lo rimappa all’ID SQLitePass durante la transazione `ImportEntriesAsync` e lo persiste sul gruppo creato. L’export valida che l’ID appartenga al gruppo diretto prima di produrre KDBX. I riferimenti del gruppo radice o del Cestino vengono trattati come perdita controllata (`KdbxUnsupportedNavigationEntry`) perché il flusso di creazione li trasferisce in un contesto differente; non vengono associati silenziosamente a una voce errata.
- Test aggiunti/aggiornati: round-trip UUID/navigazione KDBX con export → import plan → nuovo vault → rilettura persistente e rifiuto di un riferimento diretto invalido. Le regressioni di navigazione mirate passano **2/2** e la suite Debug completa passa **640/640**. `dotnet build SQLitePass.Core/SQLitePass.Core.csproj --no-restore --verbosity minimal` passa senza warning/errori; `git diff --check` passa.
- Documentazione già allineata in `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md` e `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=640`). Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi.
- File applicativi toccati: `SQLitePass.Kdbx/Models/Group.cs`, reader/writer XML KDBX, `PwGroup`, `VaultImportGroup`, `KdbxImportPlan`, `KdbxImportService`, `KdbxExportService`, `VaultImport`; test `KdbxExportTests` e `KdbxImportTests`. Nessuna modifica UI, rendering, clipboard o hook Auto-Type; UI verifier non è richiesto per questo batch.
- Verifica pre-merge: `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **640/640**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **640/640**; regressioni di navigazione mirate → **2/2**; `git diff --check` passato. CI PR #217: Analyze C#, Linux, Windows, Semgrep, Assemble e i check di packaging sono passati; CodeQL/attestazione sono `skipping` come previsto. Il primo job Windows aveva fallito per una verifica nativa Auto-Type intermittente, poi il rerun dello stesso commit è passato.
- Dopo il merge, scegliere un altro gap implementabile delle fasi 0–3. Non toccare le PR Dependabot #25, #26 e #105; Phase 4 non è iniziata.

# Session close — 25 December 2026 (KDBX outer-header Comment batch — merged)

- Batch fase 2 implementato sul branch `codex/kdbx-header-comment` e squash-mergiato in `main` tramite PR #216 come `fb859d9` (`Preserve KDBX header comments`); il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`. Il campo `Comment` dell’header esterno KDBX 3/4 viene decodificato con UTF-8 strict, validato a 16 KiB con rifiuto dei caratteri di controllo non ammessi, trasferito nel payload autenticato SQLite Format 2 durante import/export e riemesso nei due profili KDBX. I vault Format 2 precedenti non richiedono migrazioni.
- Il report d’import aggiunge `KdbxPreservedHeaderComment`; le cinque localizzazioni sono allineate. Il nuovo test verifica KDBX 4, import plan, creazione di un nuovo vault, persistenza Format 2 e riesportazione KDBX 3 con il profilo AES-KDF/Salsa20 richiesto.
- File applicativi: `SQLitePass.Kdbx/Kdbx/KdbxHeader.cs`, `Database.cs`, `KdbxReader.cs`, `KdbxWriter.cs`; `SQLitePass.Core/Models/VaultMetadata.cs`, `Database/SqliteStorageProvider.cs`, `Services/KdbxExportService.cs`, `KdbxImportPlan.cs`, `KdbxImportService.cs`. Test: `SQLitePass.Tests/KdbxExportTests.cs`, `LocalizationTests.cs`. Documentazione: README, CHANGELOG, matrice dati, parity, catalogo, roadmap, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica: test mirati KDBX/localizzazione **19/19**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **639/639**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **639/639**; `git diff --check` passato.
- Conteggio atomico ricalcolato senza pesi: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**. Il commento header chiude un’altra proprietà della voce KDBX già parziale e non aggiunge una nuova unità atomica. Phase 4 non è iniziata.
- CI PR #216: Analyze C#, Linux, Windows, Semgrep, Assemble e i check di packaging sono passati; CodeQL/attestazione sono `skipping` come previsto. Dopo il merge, `main` è stata aggiornata con `git pull --ff-only`. Restano aperti altri gap implementabili delle fasi 0–3; non toccare le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (KDBX 4 PublicCustomData batch — merged)

- Batch fase 2 implementato sul branch `codex/kdbx-public-custom-data` e squash-mergiato in `main` tramite PR #215 come `e6f2fa2` (`Preserve KDBX PublicCustomData boundary`); il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`. Il blocco header KDBX 4 `PublicCustomData` viene letto/scritto come VariantMap opaco e bounded, trasferito nel payload autenticato SQLite Format 2 durante import/export e applicato alla creazione del nuovo vault. KDBX 3 rifiuta l’export che perderebbe il dato; i vault Format 2 precedenti non richiedono migrazioni.
- La validazione applica il limite di 1 MiB e il parser VariantMap prima della retention; i buffer temporanei vengono copiati solo nei passaggi necessari e azzerati su dispose, successo e errore. Il report d’import aggiunge `KdbxPreservedPublicCustomData`; le cinque localizzazioni sono allineate.
- File applicativi: `SQLitePass.Kdbx/Kdbx/KdbxHeader.cs`, `Database.cs`, `KdbxReader.cs`, `KdbxWriter.cs`; `SQLitePass.Core/Models/VaultMetadata.cs`, `Database/SqliteStorageProvider.cs`, `Services/KdbxExportService.cs`, `KdbxImportPlan.cs`, `KdbxImportService.cs`. Test: `SQLitePass.Tests/KdbxExportTests.cs`, `LocalizationTests.cs`. Documentazione: README, CHANGELOG, matrice dati, parity, catalogo, roadmap, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1`.
- La regressione end-to-end usa solo valori sintetici: verifica header KDBX 4, round-trip import plan → nuovo vault Format 2 → export, chiave di report e rifiuto dell’export KDBX 3 senza file parziale. Test mirati KDBX/localizzazione **35/35**; suite Debug e Release **638/638**.
- Verifica build: `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; `git diff --check` passato. Il primo build parallelo dei due solution ha avuto solo una collisione transitoria sui file binari condivisi; il secondo build Legacy sequenziale è passato.
- Conteggio atomico ricalcolato senza pesi: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**. `PublicCustomData` chiude una proprietà della voce KDBX già parziale e non aggiunge una nuova unità atomica. Phase 4 non è iniziata.
- CI PR #215: Analyze C#, Linux, Windows, Semgrep, Assemble e i check di packaging sono passati; CodeQL/attestazione sono `skipping` come previsto. Dopo il merge, `main` è stata aggiornata con `git pull --ff-only`. Restano aperti altri gap implementabili delle fasi 0–3, inclusi proprietà KDBX/XML residue, adapter/formati documentati e gate esterni. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (KeePass CodeWallet TXT importer batch)

- Batch fase 2 completato e squash-mergiato in `main` tramite PR #214 (`codex/codewallet-txt`) come `560cbfd` (`Add KeePass CodeWallet TXT importer`); il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`. Nessuna attività di Phase 4 è stata avviata. Il nuovo importer Core legge il formato CodeWallet TXT bounded in UTF-16LE, riconosce il separatore KeePass, mappa i campi standard, conserva le continuazioni multilinea e salva i campi sconosciuti come custom fields protetti.
- Routing e UX sono disponibili in WPF e Avalonia con filtro `.txt`, dialogo di conferma e localizzazioni `de`, `en`, `es`, `fr`, `it`. Il vault resta SQLite Format 2; nessuna migrazione/schema change, nessun credential reale in test/log/documentazione.
- Validazioni aggiunte: codifica UTF-16LE strict, separatore/record riconoscibili, massimo 100.000 record, nomi campo massimo 256 caratteri, valori massimo 1 MiB e massimo 256 custom fields per record. Il parser pulisce i segreti temporanei anche sul percorso di errore.
- File applicativi: `SQLitePass.Core/Services/CodeWalletTxtImport.cs`, `VaultFileImport.cs`, menu/handler WPF `MainWindow.xaml`/`MainWindow.Import.cs`, menu/handler Avalonia `VaultWindow.axaml`/`VaultWindow.Commands.cs`/`VaultWindow.Transfer.cs`, cinque JSON di localizzazione. Test: `SQLitePass.Tests/ExternalImportAdapterTests.cs`. Guide/audit: `docs/EXTERNAL_IMPORT_ADAPTERS.md`, README, CHANGELOG, parity, catalogo, roadmap, questo handoff e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica: test mirati **12/12**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **637/637**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **637/637**; UI verifier `artifacts/verification/codewallet-txt-20261225-637` → **1.560** casi sintetici, nessuna finestra/input; `git diff --check` passato.
- Conteggio atomico ricalcolato senza pesi: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**. CodeWallet amplia la voce parziale di portabilità e non aggiunge una nuova unità atomica. Le fasi 0–3 restano in lavorazione sulle voci residue; Phase 4 resta esplicitamente fuori scope.
- Prossimo blocco: scegliere il successivo gap implementabile nelle fasi 0–3 — prima i residui KDBX/XML o un altro formato KeePass documentato — e chiuderlo con test, audit/catalogo/handoff nello stesso batch. Restano gate esterni per screen reader, stampanti, Wayland, deriva UTC, ulteriori prodotti/versioni e browser credentials threat review; non toccare le PR Dependabot #25, #26 e #105.

# Session close — 25 December 2026 (Norton Identity Safe adapter batch)

- PR #212 (`codex/keepass-uuid-preservation`) ha superato Analyze C#, Linux, Windows, Semgrep e Assemble nei due workflow Verify; CodeQL/attestazione sono `skipping` come previsto. È stata resa ready e squash-mergiata in `main` come `c549fcd` (`Preserve KeePass UUIDs across KDBX boundary`). PR #213 (`codex/norton-identity-safe`) ha superato gli stessi check, è stata resa ready e squash-mergiata in `main` come `aebda0f` (`Add Norton Identity Safe CSV adapter`); il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`. Phase 4 non è iniziata; le PR Dependabot #25, #26 e #105 restano intatte.
- Batch fase 2: l’import KDBX valida UUID sorgente non vuoti e univoci e conserva `KeePassUuid` opzionale per gruppi, voci, radice e Cestino nel payload autenticato Format 2. Gli ID interni SQLitePass non cambiano. L’export KDBX riusa gli UUID conservati e rimappa coerentemente Recycle Bin, gruppo modelli e navigazione `LastSelected`/`LastTopVisible`.
- Sicurezza/compatibilità: UUID vuoti o duplicati sono input invalidi; i vault Format 2 precedenti non hanno il campo e usano il fallback `Id`. Nessuna migrazione distruttiva, nessuna credenziale nei test o nei log, nessuna modifica a XML/1.x oltre al contratto esistente.
- File applicativi: `PwEntry`, `PwGroup`, `VaultImportGroup`, `VaultImport`, `KdbxImportPlan`, `KdbxImportService`, `KdbxExportService`; test `KdbxExportTests` e `KdbxImportTests`. Documentazione: README, CHANGELOG, matrice dati, parity, catalogo, roadmap e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica batch UUID precedente: test KDBX **32/32**, suite Debug/Release **633/633**, build condiviso e Legacy WPF con `--warnaserror`, diff check e CI PR #212 verdi. Batch Norton: test mirato ExternalImportAdapter **9/9**; suite Debug/Release **634/634**; build shared e Legacy WPF Release con `--warnaserror` senza warning/errori; UI verifier `artifacts/verification/norton-identity-safe-20261225-634` → **1.560** casi sintetici, nessuna finestra mostrata e nessun input desktop inviato; `git diff --check` passato.
- Conteggio atomico invariato e aggiornato senza pesi: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**. Le fasi 0–3 restano in lavorazione sulle proprietà/interoperabilità residue; Phase 4 resta esplicitamente fuori scope.
- Prossimi passi: selezionare il successivo gap implementabile delle fasi 0–3, mantenendo batch coesivi e senza avviare Phase 4. Restano manuali/esterni screen reader, stampanti, Wayland, deriva UTC, ulteriori prodotti/versioni e browser credentials threat review.

# Session close — 24 December 2026 (KeePass real multi-version gate closed)

- PR #211 (`codex/keepass-multiversion-audit`) ha superato Analyze C#, Linux, Windows, Semgrep e Assemble; CodeQL/attestazione sono `skipping` come previsto. È stata resa ready e squash-mergiata in `main` come `919f8b0` (`Close KeePass multi-version interop audit`); il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Verifica manuale esterna completata per la voce fase 2: il verifier esistente è stato eseguito con KeePass ufficiale **2.60.0.0** scaricato in una directory temporanea e con KeePass installato **2.61.1.0**. La fixture producer KeePass 2.62 è stata aperta da entrambe le versioni; un export SQLitePass ricco è stato aperto da entrambe e reimportato dal Core.
- Lo scenario bounded ha verificato gruppi, password protetta, allegato, storico, Cestino, tag, date e Auto-Type. I risultati non contengono password o altri segreti; i file KeePass 2.60 temporanei restano fuori dalla repository.
- Documentazione aggiornata: `docs/audit/KEEPASS_PARITY.md` porta la voce “Aprire KDBX esportati con KeePass reale su più versioni” a `[x]`; `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md`, `KEEPASS_DATA_CONTRACT_MATRIX.md`, `README.md`, `CHANGELOG.md` e questo handoff registrano KeePass 2.60/2.61.1. La voce atomica KDBX resta `[~]` per proprietà non modellate e audit esterni più ampi.
- Conteggio atomico invariato e ricalcolato senza pesi: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**. È stata chiusa una voce della checklist di fase 2, non una nuova unità atomica del catalogo. Phase 4 non è iniziata.
- Comandi/esiti: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\\Verify-KeePassRealInterop.ps1 ...` con KeePass 2.60.0.0 → pass; stesso verifier già passato con KeePass 2.61.1.0 → pass. Nessuna modifica applicativa, nessun test aggiunto e `ExpectedTests=631` invariato.
- Prossimo passo: selezionare un altro gap implementabile delle fasi 0–3. Restano proprietà KDBX/XML non modellate, adapter/formati ulteriori, matrici native accessibility/Auto-Type, clock drift TOTP e browser packaging/fill con threat review. Non avviare Phase 4 e lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 24 December 2026 (KeePass XML Recycle Bin round-trip batch)

- PR #210 (`codex/keepass-xml-recycle-bin`) ha superato Analyze C#, Linux, Windows, Semgrep e Assemble; il primo run Windows `push` ha avuto un failure transitorio nel probe nativo Auto-Type, poi rilanciato con esito positivo. La PR è stata resa ready e squash-mergiata in `main` come `b5d8240` (`Preserve KeePass XML recycle-bin entries`); il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Batch fase 2: l’export KeePass XML 2.x ora include le voci del Cestino; l’import le separa dalle voci attive, azzera il contesto di gruppo e le trasferisce nel Cestino SQLitePass con `allowRecycleBinTarget: true`, quindi restano inattive. XML 1.x mantiene intenzionalmente il comportamento active-entry-only.
- Il piano `VaultFileImportPlan` possiede e pulisce una lista separata `RecycleBinEntries`; il percorso UI importa voci attive/gruppi e Cestino in transazioni distinte, azzera i buffer temporanei in `finally` e conserva il report delle voci attive senza cambiare il contratto SQLite/Format 2.
- La regressione `KeePassXmlExportTests.ExportsAndImportsKeePassXmlRecycleBinEntriesWithoutActivatingThem` verifica presenza XML, titolo, segreto fixture non reale e assenza di `SourceGroupPath`; il test continua a coprire campi, allegato, storico, tag, date, Auto-Type, metadata e icone già supportati.
- File applicativi toccati: `VaultFileImportPlan`, `KeePassXmlImport`, `VaultFileImport`, `KeePassXmlExportService`, `MainWindow.Import`, `KeePassXmlExportTests` e le cinque localizzazioni del warning XML. Documentazione toccata: `README.md`, `CHANGELOG.md`, `docs/DATA_PROTECTION.md`, matrice dati, parity, catalogo, roadmap e questo handoff. `scripts/Verify-ReleaseArtifacts.ps1` resta a `ExpectedTests=631` perché il batch aggiorna una regressione esistente senza aggiungere metodi di test.
- Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. La voce XML KeePass 1.x/2.x resta `[~]` per le proprietà non modellate, ulteriori versioni/produttori e l’audit reale; Phase 4 non è iniziata.
- Verifica completata: test XML mirati **5/5**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **631/631**; build `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` Release con `--warnaserror` → 0 warning/0 errori; suite Release → **631/631**; UI verifier `artifacts/verification/xml-recycle-bin-20261224-631` → **1.560** casi sintetici, nessuna finestra/input; `git diff --check` passato.
- Verifica completata: oltre ai check CI verdi, la suite locale e il verifier UI sono quelli elencati sopra. Il conteggio resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi; Phase 4 non è iniziata.
- Prossimo passo operativo: selezionare e chiudere un altro gap implementabile delle fasi 0–3. Restano aperti, tra gli altri, le proprietà KDBX/XML residue, l’audit KeePass reale multi-versione, la matrice nativa di accessibilità/Auto-Type, gli adapter non ancora coperti e il browser fill completo. Lasciare intatte le PR Dependabot #25, #26 e #105 e non avviare Phase 4.

# Session close — 24 December 2026 (browser native-messaging framing prerequisite merged)

- PR #209 (`codex/browser-native-protocol`) ha superato Analyze C#, Linux, Windows, Semgrep e Assemble; CodeQL/attestazione sono `skipping` come previsto. È stata resa ready e squash-mergiata in `main` come `4b4853b` (`Define bounded browser native messaging protocol`); il branch funzionale è stato eliminato e `main` è sincronizzata con `origin/main`.
- Il batch fase 3 aggiunge `SQLitePass.Core/Services/BrowserNativeMessageProtocol.cs` con framing a lunghezza little-endian, JSON UTF-8 bounded a 64 KiB, envelope v1 non-segreto e allowlist limitata a `hello`, `authorize` ed `error`. I tipi `fill`/`credentials` sono rifiutati; nessun extension, native host, permesso browser, listener o segreto entra nel percorso.
- Aggiunti `SQLitePass.Tests/BrowserNativeMessageProtocolTests.cs`: round-trip del frame, rifiuto di versione/tipo/payload invalidi, lunghezza zero/oversized/troncamento, UTF-8/JSON invalidi e request id oltre limite. Test mirati **8/8**.
- Documentazione aggiornata: `docs/BROWSER_ORIGIN_CONTRACT.md`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md` e questo handoff. `scripts/Verify-ReleaseArtifacts.ps1` passa a `ExpectedTests=631`.
- Il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi; Phase 4 non è iniziata. La voce browser resta aperta: il codec chiude solo il prerequisito di framing, non l’estensione, i permessi temporanei, il packaging, l’interoperabilità o la consegna di credenziali.
- Verifica completata: test mirati **8/8**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **631/631**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` e `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **631/631**; `git diff --check` passato. UI verifier non richiesto perché il batch è Core/codec e non modifica layout, rendering o hook desktop.
- Prossimo passo: selezionare il successivo batch implementabile delle fasi 0–3. Restano esplicitamente aperti la verifica KeePass reale multi-versione, proprietà KDBX/XML residue, matrice nativa di accessibilità/Auto-Type, altri adapter documentati e il browser fill completo; Phase 4 non è iniziata. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 24 December 2026 (KeePass interop harness merged)

- PR #205 (`codex/keepass-real-interop-harness`) ha superato tutti i check richiesti, incluso Analyze C#, Windows, Linux, Semgrep e Assemble; dopo la correzione del lock file del nuovo progetto è stata resa ready e squash-mergiata in `main` come `0e25cda` (`Add real KeePass interoperability verifier`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata.
- Il batch aggiunge il verifier `scripts/Verify-KeePassRealInterop.ps1` + `SQLitePass.InteropVerifier`, con prova locale KeePass **2.61.1.0** su fixture producer e su un export SQLitePass sintetico. La matrice automatizzabile per una versione copre gruppi, password protetta, allegati, storico, Cestino, tag, date e Auto-Type; nessun segreto viene stampato.
- Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Phase 4 non è iniziata. Il gate multi-versione reale resta aperto per le versioni/produttori non presenti sulla macchina e le attività locali delle fasi 0–3 restano da chiudere sistematicamente.
- Prossimo blocco: fase 1, completamento del contratto locale di template/default/ricerca/accessibilità già parzialmente implementato, scegliendo una superficie concreta con test automatizzati; non avviare sincronizzazione o multi-vault.

# Session close — 24 December 2026 (KeePass real-interoperability harness ready for review)

- Batch fase 0/2 pronto sul branch `codex/keepass-real-interop-harness` (PR non ancora aperta): `scripts/Verify-KeePassRealInterop.ps1` apre KDBX tramite il `KeePassLib` dell’eseguibile KeePass installato; `SQLitePass.InteropVerifier` importa lo stesso KDBX con `KdbxImportService` e, in modalità `create-export`, genera un export SQLitePass sintetico per il percorso inverso.
- Il controllo verifica strutturalmente gruppi, password protetta, allegati, storico, Cestino, tag, date e Auto-Type; riceve le password da parametro/stdin e non le stampa. L’accesso alle proprietà interne del piano è limitato all’assembly verifier tramite `InternalsVisibleTo` esplicito.
- Evidenza locale: `dotnet build SQLitePass.InteropVerifier/SQLitePass.InteropVerifier.csproj --no-restore --verbosity minimal` → 0 warning/0 errori; il verifier su `real-keepass-2.62-fixture.kdbx` e sul KDBX generato da SQLitePass è passato con KeePass **2.61.1.0**, inclusi allegato, storico e Cestino nel percorso export sintetico. `git diff --check` passato.
- File applicativi: `SQLitePass.InteropVerifier/`, `SQLitePass.Core/Properties/AssemblyInfo.cs`, `SQLitePass.slnx`, `scripts/Verify-KeePassRealInterop.ps1`. Documentazione: README, CHANGELOG, `docs/DATA_PROTECTION.md`, `SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md`, catalogo/parity/roadmap e `scripts/Verify-ReleaseArtifacts.ps1`.
- Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Il verifier chiude solo il sotto-percorso automatizzabile per una versione; non chiude il gate multi-versione reale, né le proprietà KDBX/XML ancora non modellate. Phase 4 non è iniziata.
- Prossimo passo: eseguire test/build completi, committare il batch, aprire draft PR, attendere tutti i check, poi aggiornare la matrice con le versioni KeePass effettivamente disponibili. Restano da chiudere sistematicamente le attività locali delle fasi 0–3 prima di considerare la fase 4 autorizzata.

# Session close — 24 December 2026 (KeePass DeletedObjects batch ready for review)

- Batch fase 2 completato sul branch `codex/keepass-deleted-objects` (PR non ancora aperta): i tombstone KeePass `Meta`/root `DeletedObjects` sono rappresentati da `KeePassDeletedObject`, validati con limite 100.000, UUID non vuoti, date presenti e unicità, e conservati nel payload autenticato Format 2 senza migrazione SQLite.
- KDBX 3/4 ora legge/scrive `DeletedObjects`; l’import in un nuovo vault li trasferisce con copia difensiva nel metadata SQLitePass e nel report `KdbxPreservedDeletedObjects`. XML KeePass scrive la sezione root corretta e l’import la espone in `KeePassXmlImportMetadata` per revisione, senza sovrascrivere metadata globali di un vault esistente.
- File applicativi toccati: modello metadata Core/KDBX, storage autenticato, piano/import/export KDBX, reader/writer XML KDBX, import/export XML KeePass, nota UI WPF e tre regressioni. Documentazione toccata: `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `KEEPASS_FEATURE_CATALOG.md`, `KEEPASS_GAP_ROADMAP.md`, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=617`).
- Conteggio atomico invariato e aggiornato esplicitamente: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Phase 4 non è iniziata; restano gate KeePass reali multi-versione, altre proprietà non modellate, accessibilità/native audit e superfici già bloccate da policy/threat model.
- Verifica locale: test mirati DeletedObjects KDBX/XML **2/2**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **617/617**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; `git diff --check` passato. UI verifier non eseguito: nessuna modifica a layout, rendering o hook desktop.
- Prossimo passo: controllare il diff finale, committare questo batch, aprire draft PR su `main`, attendere Analyze C#/Linux/Windows/Semgrep/Assemble, poi ready/squash merge solo con check verdi. Lasciare intatte le PR Dependabot #25, #26 e #105.

# Session close — 24 December 2026 (KeePass metadata CustomData merged)

- PR #203 (`codex/keepass-metadata-custom-data`) ha superato tutti i check richiesti, è stata resa ready e squash-mergiata in `main` come `049a7f7` (`Preserve KeePass metadata CustomData`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte; Phase 4 non è iniziata.
- Batch fase 2: `VaultMetadata.KeePassCustomData` conserva `Meta/CustomData` KeePass nel payload autenticato Format 2, nell’import/export KDBX 3/4 e nell’import/export XML. I metadata XML sorgente vengono mostrati per revisione e non sovrascrivono un vault esistente; l’API di provenienza esistente preserva i dati quando il parametro opzionale è omesso.
- Contratto sicurezza/interoperabilità: massimo 256 coppie, chiavi da 256 caratteri, valori da 16 KiB; duplicati, chiavi vuote e caratteri di controllo vengono rifiutati prima della materializzazione o della scrittura autenticata. I dizionari temporanei vengono copiati nei piani e puliti dopo il trasferimento/fallimento.
- File applicativi aggiornati: `VaultMetadata`, storage, import/export KDBX/XML, modello metadata KDBX, piano metadata XML, nota UI d’import e regressioni KDBX/XML. Documentazione aggiornata: README, CHANGELOG, matrice dati, parity, catalogo, roadmap, milestone report e script `Verify-ReleaseArtifacts.ps1` (`ExpectedTests=614`). Nessuna migrazione SQLite.
- Conteggio atomico invariato e aggiornato esplicitamente: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Restano aperti altri oggetti/proprietà KeePass, round-trip reali multi-versione e gate esterni.
- Verifica locale e CI: mirati KDBX/XML **32/32**; Debug **614/614**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release **614/614**; `git diff --check`; CI PR #203 verde per Analyze C#, Linux, Windows, Semgrep e Assemble. CodeQL/attestazione `skipping`; UI verifier non richiesto perché non sono cambiati layout, rendering o hook desktop.
- Prossimo blocco: selezionare e chiudere un altro gap implementabile nelle fasi 0–3 da `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`, senza toccare le PR Dependabot e senza avviare Phase 4.

# Session close — 24 December 2026 (KeePass group CustomData merged)

- PR #202 (`codex/keepass-group-custom-data`) ha superato tutti i check richiesti, è stata resa ready e squash-mergiata in `main` come `b2e2c7f` (`Preserve KeePass group CustomData`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte; Phase 4 non è iniziata.
- Il batch estende il supporto CustomData alle istanze `PwGroup` radice e attive: payload autenticato Format 2, KDBX 3/4, KeePass XML, piani di import e salvataggio con validazione bounded condivisa. I gruppi creati ricevono copie indipendenti; i gruppi esistenti non vengono sovrascritti silenziosamente.
- Contratto sicurezza/interoperabilità: massimo 256 coppie, chiavi massimo 256 caratteri, valori massimo 16 KiB; duplicati, chiavi vuote e caratteri di controllo vengono rifiutati prima della materializzazione o della transazione. I piani puliscono note, tag e dizionari temporanei in `Dispose`/fallimento.
- Test aggiunti alle regressioni esistenti: round-trip KDBX import/export, round-trip XML import/export, merge XML nel vault e rifiuto storage di CustomData gruppo invalido. Il conteggio dei test resta **614**, quindi `ExpectedTests=614` non cambia.
- Verifica completata: test mirati KDBX/XML **32/32**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **614/614**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **614/614**; `git diff --check` passato. CI PR #202 verde per Analyze C#, Linux, Windows, Semgrep e Assemble; CodeQL/attestazione risultano `skipping` come previsto. UI verifier non richiesto perché non sono cambiati layout, rendering o hook desktop.
- Conteggio atomico invariato: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Restano aperti altri oggetti CustomData, proprietà KeePass non modellate e round-trip reali multi-versione.
- Prossimo blocco: selezionare e chiudere un altro gap implementabile nelle fasi 0–3 da `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`, senza toccare le PR Dependabot e senza avviare Phase 4.

# Session close — 24 December 2026 (KeePass entry CustomData merged)

- PR #201 (`codex/keepass-custom-data`) ha superato tutti i check richiesti, è stata resa ready e squash-mergiata in `main` come `2b7f5cc` (`Preserve KeePass entry CustomData`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte; Phase 4 non è iniziata.
- Batch fase 2: `PwEntry.CustomData` è ora un dizionario additivo nel payload autenticato Format 2. KDBX 3/4 e KeePass XML leggono/scrivono `CustomData/Item/Key|Value`; il contratto è bounded a 256 elementi, chiavi da 256 caratteri e valori da 16 KiB, con rifiuto fail-closed di duplicati, chiavi vuote e caratteri di controllo. La validazione è applicata anche a `SaveEntryAsync` prima della transazione.
- File applicativi aggiornati: `PwEntry`, `KeePassCustomData`, reader/writer KDBX, import/export KDBX/XML, `SqliteStorageProvider` e test KDBX/XML. Documentazione aggiornata: README, CHANGELOG, matrice dati, parity, catalogo, roadmap, milestone report e script `Verify-ReleaseArtifacts.ps1` (`ExpectedTests=614`). Nessuna migrazione SQLite, rottura API o modifica UI/rendering.
- Conteggio atomico: **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. La voce interoperabilità resta parziale: CustomData di altri oggetti KeePass, altre proprietà non modellate e round-trip reali multi-versione sono ancora aperti.
- Verifica completata: mirati KDBX/XML **32/32**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **614/614**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **614/614**; `git diff --check` passato. UI verifier non richiesto perché non sono cambiati layout, rendering o hook desktop.
- Prossimo blocco: selezionare e chiudere un altro gap implementabile nelle fasi 0–3 da `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`, senza toccare le PR Dependabot e senza avviare Phase 4.

# Session close — 24 December 2026 (KDBX RecycleBinEnabled merged)

- PR #199 (`codex/kdbx-recycle-bin-enabled`) ha superato tutti i check richiesti dopo il retry del solo job Windows flakey, è stata resa ready e squash-mergiata in `main` come `e655cfa` (`Preserve KeePass recycle-bin enabled metadata`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte; Phase 4 non è iniziata.
- Batch fase 2: l’import KDBX di un nuovo vault conserva `RecycleBinEnabled` nella proprietà opzionale autenticata `VaultMetadata.KeePassRecycleBinEnabled`; l’export la riemette. `null` mantiene il fallback storico basato su `RecycleBinGroupId`, mentre `false` emette `RecycleBinEnabled=False` e azzera `RecycleBinUuid`.
- File applicativi aggiornati: `VaultMetadata`, `KdbxImportPlan`, `KdbxImportService`, `KdbxExportService`, `SqliteStorageProvider`, regressioni KDBX e cinque localizzazioni per il report. Documentazione aggiornata: README, CHANGELOG, matrice dati, parity, catalogo, roadmap, milestone report e questo handoff. Nessuna migrazione SQLite/schema e nessuna modifica UI/rendering.
- Il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi: la voce KDBX resta parziale per altre proprietà non modellate e round-trip reali multi-versione.
- Verifica locale: test KDBX mirati **27/27**, suite Debug **612/612**, build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori, suite Release **612/612** e `git diff --check` passati. UI verifier non richiesto perché il batch non modifica layout, rendering o hook desktop. CI PR #199 verde; CodeQL/attestazione `skipping` come previsto.
- Prossimo blocco: selezionare e chiudere un altro gap implementabile nelle fasi 0–3 da `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`, senza toccare le PR Dependabot e senza avviare Phase 4.

# Session close — 24 December 2026 (KDBX recycle-bin entries merged)

- PR #200 (`codex/kdbx-recycle-bin-entries`) ha superato tutti i check richiesti, è stata resa ready e squash-mergiata in `main` come `e07901a` (`Preserve KeePass recycle-bin entries on import`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte; Phase 4 non è iniziata.
- Batch fase 2: l’import KDBX trasferisce le voci cancellate nel Cestino protetto del nuovo vault SQLitePass. Le voci restano inattive; eventuali gruppi figli del Cestino KeePass vengono appiattiti intenzionalmente e non sono creati sotto il gruppo di sistema. Campi, allegati e storico bounded restano preservati secondo i limiti dell’import.
- Decisione di compatibilità: `EntriesImported` continua a contare solo le voci attive per non cambiare il contratto del report; `RecycleBinEntriesSkipped` resta nel record pubblico ma vale zero quando le voci sono preservate. Il nuovo codice report è `KdbxPreservedRecycleBinEntries`; l’opzione `allowRecycleBinTarget` è additiva e usata dal percorso KDBX.
- File applicativi aggiornati: `KdbxImportPlan`, `KdbxImportService`, `VaultImport`, regressioni KDBX e cinque localizzazioni. Documentazione aggiornata: README, CHANGELOG, matrice dati, parity, catalogo, roadmap e questo handoff. Nessuna migrazione SQLite/schema e nessuna modifica UI/rendering.
- Il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi: la voce KDBX resta parziale per altre proprietà non modellate e round-trip reali multi-versione.
- Verifica: test KDBX import mirati **15/15**, suite Debug **612/612**, build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori, suite Release **612/612**, `git diff --check` e CI PR #200 passati. UI verifier non richiesto perché il batch non modifica layout, rendering o hook desktop; CodeQL/attestazione `skipping` come previsto.
- Prossimo blocco: selezionare e chiudere un altro gap implementabile nelle fasi 0–3 da `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`, senza toccare le PR Dependabot e senza avviare Phase 4.

# Session close — 24 December 2026 (KDBX report precision merged)

- PR #198 (`codex/kdbx-report-precision`) ha superato tutti i check richiesti, è stata resa ready e squash-mergiata in `main` come `fde22b9` (`Tighten KDBX unsupported metadata reporting`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte. Phase 4 non è iniziata.
- Batch fase 2: rimosso il falso positivo in `KdbxImportService` che aggiungeva sempre `KdbxUnsupportedDatabaseMetadata`, anche quando i metadata già modellati erano conservati e validati. Restano nel report solo perdite effettive, inclusi UUID KeePass rimappati, date proprie degli allegati, cronologia oltre limite e contenuti del Cestino esclusi.
- File aggiornati: `SQLitePass.Core/Services/KdbxImportService.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, README, CHANGELOG, matrice dati, catalogo, parity, roadmap, milestone report e questo `HANDOFF.md`. Il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi; la voce KDBX resta parziale per proprietà non modellate e round-trip reali.
- Verifica: test KDBX mirati **15/15**; suite Debug **612/612**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release **612/612**; `git diff --check` passato. Nessuna modifica a schema/API/UI e nessun UI verifier necessario.
- Prossimo blocco: selezionare e chiudere un altro gap implementabile nelle fasi 0–3 da `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`, senza toccare le PR Dependabot e senza avviare Phase 4.

# Session close — 24 December 2026 (entry batch catalog closure)

- PR #197 (`codex/close-entry-batch-catalog`) ha superato tutti i check richiesti dopo un retry del solo job Windows flakey, è stata resa ready e squash-mergiata in `main` come `e0f2001` (`Close entry batch parity catalog item`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte. Phase 4 non è iniziata.
- Questo batch chiude la voce atomica delle operazioni batch sulle voci già implementate: è una chiusura di audit/documentazione, senza modifiche a codice, schema SQLite, Format 2 o contratti API. Il perimetro supportato comprende campi standard, URL alternativo, tag, colori, protezioni, icone, Auto-Type, associazioni per finestra, scadenza e custom field per chiave esatta; allegati e cronologia sono preservati e restano intenzionalmente fuori dall’editor batch.
- File aggiornati: `docs/BATCH_ENTRY_OPERATIONS.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `README.md`, `CHANGELOG.md` e questo `HANDOFF.md`. Il catalogo passa a **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi per complessità o impatto. La fase 1 complessiva resta parziale per ricerca/accessibilità e gate esterni; le fasi 0–3 restano in lavorazione sulle altre voci. Phase 4 non è iniziata.
- Evidenza: i test esistenti `EntryBatchEditTests` e `SharedDesktopBatchEditorAppliesCheckedFieldsAndPreservesMixedValuesAndDetails` coprono proprietà, validazione prima della mutazione, revisioni, snapshot selettivi, preservazione di allegati/cronologia e rollback; i round-trip KDBX/XML dei valori supportati sono già coperti. Essendo un batch docs-only non è stato necessario eseguire il verifier UI headless.
- Verifica completata: test mirati Core/Avalonia **13/13**, suite Debug **612/612**, build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori, suite Release **612/612** e `git diff --check` passati. CI PR #197 è verde dopo il retry del job Windows; CodeQL/attestazione release risultano `skipping` come previsto. `scripts/Verify-ReleaseArtifacts.ps1` mantiene `ExpectedTests=612` perché non sono stati aggiunti test.
- Prossimo blocco: selezionare e chiudere un altro gap implementabile nelle fasi 0–3 da `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`, senza toccare le PR Dependabot e senza avviare Phase 4.

# Session close — 24 December 2026 (multi-field clipboard actions)

- PR #196 (`codex/clipboard-field-actions`) ha superato tutti i check richiesti, è stata resa ready e squash-mergiata in `main` come `0991c1d` (`Expand desktop clipboard field actions`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte. Phase 4 non è iniziata.
- Batch fase 1: WPF e Avalonia espongono dal menu contestuale della voce selezionata la copia temporizzata di titolo, nome utente, password, URL e note. Le nuove azioni riusano il lease clipboard fail-closed, il timeout locale e le protezioni native già esistenti; non modificano Format 2, schema SQLite o contratti storage.
- File toccati: `SQLitePass.Desktop/VaultWindow.axaml`, `VaultWindow.Workspace.cs`, `VaultWindow.Commands.cs`, `VaultWindow.Clipboard.cs`; `SQLitePass.UI/MainWindow.xaml`, `MainWindow.xaml.cs`, cinque localizzazioni; test Avalonia; `README.md`, `CHANGELOG.md`, `docs/CROSS_PLATFORM.md`, catalogo/parity/roadmap/milestone e `scripts/Verify-ReleaseArtifacts.ps1`.
- Test: scenario UI mirato **1/1**; suite Debug `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **612/612**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **612/612**; UI verifier `artifacts/verification/clipboard-field-actions-20261224-612` → **1.560 casi**; JSON localizzazioni e `git diff --check` passati.
- Il test usa solo valori sintetici. Il verifier è headless e non dimostra l’interazione con una finestra desktop reale; audit KeePass reale, prove con prodotti esterni e matrice nativa di accessibilità restano manuali/esterni.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Fasi 0–3 restano in lavorazione sulle voci residue; Phase 4 resta esplicitamente non avviata.
- Prossimo blocco: controllare le PR aperte senza toccare Dependabot e selezionare un altro gap implementabile delle fasi 0–3. Il conteggio atomico resta invariato; non avviare Phase 4.

# Session close — 24 December 2026 (1PW / 1Password Pro TSV profile merged)

- PR #195 (`codex/onepassword-pro-headerless-import`) ha superato tutti i check richiesti, è stata resa ready e squash-mergiata in `main` come `2c736e6` (`Add 1Password Pro TSV import profile`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte. Phase 4 non è iniziata.
- Decisione: il nuovo profilo `VaultImportFormat.OnePasswordProTsv`/`GenericCsvProfile.OnePasswordProTsv` applica tabulazione, qualificatore `"`, nessuna intestazione e nessun escape backslash in WPF/Avalonia. L’ordine dei campi non viene indovinato: ogni colonna è mappata esplicitamente dall’utente nello stesso parser CSV bounded, con fingerprint e cleanup dei segreti invariati.
- Verifica: test mirati **7/7**; suite Debug e Release **612/612**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; UI verifier `onepassword-pro-tsv-20261224-612` → **1.560 casi**; `git diff --check` passato; CI #195 verde per Analyze C#, Linux/Windows duplicati, Semgrep e Assemble; CodeQL/attestazione `skipping` come previsto.
- Il verifier resta headless: certifica layout/contratti in memoria, non l’interazione con una finestra desktop reale. Fixture/prove con prodotti sorgente, audit KeePass reale e matrice nativa di accessibilità restano manuali/esterni.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Fasi 0–3 restano in lavorazione sulle voci residue; Phase 4 resta esplicitamente non avviata.
- Prossimo blocco: controllare le PR aperte senza toccare Dependabot e selezionare un altro gap implementabile nelle fasi 0–3. Non aprire lavoro di sincronizzazione multi-vault della fase 4.

# Session update — 24 December 2026 (1PW / 1Password Pro TSV profile in progress)

- Branch corrente: `codex/onepassword-pro-headerless-import`, derivato da `main` pulita e sincronizzata. Phase 4 non è iniziata; le sole PR aperte prima di questo batch sono Dependabot #25, #26 e #105 e non sono state toccate.
- Batch fase 2: aggiunto `VaultImportFormat.OnePasswordProTsv` e il profilo Core `GenericCsvProfile.OnePasswordProTsv`. WPF/Avalonia aprono un comando dedicato che imposta tabulazione, qualificatore `"`, assenza di intestazione e nessun escape backslash; la mappatura delle colonne resta esplicita e non viene dedotto l’ordine dei campi.
- Decisione di sicurezza/interoperabilità: KeePass documenta il layout low-level ma richiede l’ordine originale dell’exporter; poiché non è stabile nella documentazione pubblica, il profilo non prova a riconoscere semantiche dai valori. L’utente deve associare ogni colonna nel dialogo CSV bounded; fingerprint del file, limiti e pulizia dei segreti restano invariati.
- File toccati: Core import/CSV, enum formato, dialoghi WPF/Avalonia, menu e routing import, cinque localizzazioni, test CSV, README, CHANGELOG, guida adapter, catalogo, roadmap, parity, `Verify-ReleaseArtifacts.ps1` e `HANDOFF.md`.
- Verifica: test mirati CSV **7/7**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **612/612**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori (il primo tentativo parallelo ha avuto solo un lock temporaneo Defender `CS2012`, risolto rilanciando in seriale); suite Release → **612/612**; verifier `artifacts/verification/onepassword-pro-tsv-20261224-612` → **1.560 casi**; JSON localizzazioni e `git diff --check` passati.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. La voce import resta parziale per fixture/prove con prodotti sorgente e verifica KeePass reale; fasi 0–3 restano in lavorazione sulle altre voci residue. Phase 4 resta esplicitamente non avviata.
- Prossimi passi: controllo diff finale, commit/push, PR draft, attendere tutti i check CI, rendere ready e squash-mergiare solo con CI verde; poi aggiornare questo handoff con commit/numero PR e selezionare il prossimo gap implementabile delle fasi 0–3. Non toccare le PR Dependabot e non avviare Phase 4.

# Session close — 24 December 2026 (KeePass group batch expiry merged)

- PR #194 (`codex/group-batch-expiry`) ha superato tutti i check richiesti ed è stata squash-mergiata in `main` come `f7a3124` (`Add group expiry to batch editors`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte. Phase 4 non è iniziata.
- Decisione: `GroupBatchEdit` espone ora la scadenza opzionale dei gruppi con scelta esplicita per impostarla o rimuoverla. WPF/Avalonia la mostrano solo per i gruppi non di sistema; le proprietà non selezionate restano invariate e il salvataggio riusa il controllo delle revisioni atomico esistente. Nessuna migrazione SQLite o rottura di API preesistenti.
- File toccati: modello Core, dialoghi batch WPF/Avalonia, localizzazioni, test Core/Avalonia, guida batch, README, CHANGELOG, matrice dati, catalogo, roadmap, parity, `Verify-ReleaseArtifacts.ps1` e `HANDOFF.md`.
- Verifica: test mirati **2/2**; suite Debug e Release **610/610**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; UI verifier `group-batch-expiry-20261224-8e94d14` → **1.560 casi**; `git diff --check` passato. CI #194 verde per Analyze C#, Linux/Windows duplicati, Semgrep e Assemble; CodeQL/attestazione `skipping` come previsto.
- Il verifier resta headless: certifica layout/contratti in memoria, non l’interazione con una finestra desktop reale. L’audit KeePass reale e la matrice nativa di accessibilità rimangono manuali/esterni.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Fasi 0–3 restano in lavorazione sulle voci residue; Phase 4 resta esplicitamente non avviata.
- Prossimo blocco: controllare le PR aperte senza toccare Dependabot e selezionare un altro gap implementabile nelle fasi 0–3. Non aprire lavoro di sincronizzazione multi-vault della fase 4.

# Session update — 24 December 2026 (KeePass group batch expiry in progress)

- Branch corrente: `codex/group-batch-expiry`, derivato da `main` dopo il merge della PR #193. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte; Phase 4 non è iniziata.
- Batch fase 1: il contratto additivo `GroupBatchEdit` espone `ApplyExpiryDate`/`ExpiryDate`; WPF e Avalonia consentono di impostare una data comune o rimuovere la scadenza per i gruppi non di sistema. Le proprietà non selezionate restano invariate e il salvataggio riusa il controllo delle revisioni atomico esistente.
- File toccati: `SQLitePass.Core/Models/GroupBatchEdit.cs`, dialoghi batch WPF/Avalonia, localizzazioni, test Core/Avalonia, `docs/BATCH_ENTRY_OPERATIONS.md`, README, CHANGELOG, matrice dati, catalogo, roadmap, parity e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica: test mirati Core/Avalonia **2/2**; suite Debug `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **610/610**; build Release shared e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **610/610**; UI verifier `artifacts/verification/group-batch-expiry-20261224-8e94d14` → **1.560 casi**; `git diff --check` passato.
- Il verifier resta headless: certifica layout/contratti in memoria, non l’interazione con una finestra desktop reale. L’audit KeePass reale e la matrice nativa di accessibilità rimangono manuali/esterni.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Fasi 0–3 restano in lavorazione sulle voci residue; Phase 4 resta esplicitamente non avviata.
- Prossimi passi: commit/push, PR draft, attesa di tutti i check CI, `ready` e squash-merge solo con CI verde; poi aggiornare questo handoff con il commit/numero PR e scegliere un altro gap implementabile nelle fasi 0–3. Non toccare le PR Dependabot e non avviare Phase 4.

# Session close — 24 December 2026 (KeePass XML import metadata merged)

- PR #193 (`codex/keepass-xml-import-metadata`) ha superato tutti i check richiesti ed è stata squash-mergiata in `main` come `32ae152` (`Expose KeePass XML import metadata preview`). Il branch remoto funzionale è stato eliminato e `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte. Phase 4 non è iniziata.
- Decisione: l’import XML valida i metadata globali KeePass prima di materializzare entry e icone, li espone nel piano come `KeePassXmlImportMetadata` bounded e mostra nell’anteprima UI nome/generator della sorgente. L’import verso un vault esistente continua a non sovrascrivere i metadata globali del destinatario; i dati temporanei vengono ripuliti in `Dispose`/`finally`.
- File toccati: import XML/piano import Core, nuovo modello metadata, test XML, `MainWindow.Import.cs`, localizzazioni, `README.md`, `CHANGELOG.md`, matrice dati, catalogo, roadmap, parity, `scripts/Verify-ReleaseArtifacts.ps1` e `HANDOFF.md`.
- Verifica locale: test XML mirati **15/15**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **610/610**; build Release condivisa e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **610/610**; `git diff --check` passato. CI #193 verde per Analyze C#, Linux/Windows duplicati, Semgrep e Assemble; CodeQL/attestazione `skipping` come previsto. UI verifier non richiesto: nessun layout/rendering/hook desktop è cambiato.
- L’audit UI KeePass reale resta manuale/esterno: KeePass 2.61 è installato, ma KPScript non è disponibile e la policy di computer-use non consente automazione di password manager. Il verifier headless non viene presentato come prova d’interazione desktop.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Fasi 0–3 restano in lavorazione sulle voci residue; Phase 4 resta esplicitamente non avviata.
- Prossimo blocco: controllare le PR aperte senza toccare Dependabot e selezionare un altro gap implementabile nelle fasi 0–3. Non aprire lavoro di sincronizzazione multi-vault della fase 4.

# Session update — 24 December 2026 (KeePass XML import metadata in progress)

- Branch corrente: `codex/keepass-xml-import-metadata`, derivato da `main` sincronizzata dopo il merge della PR #192. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte; Phase 4 non è iniziata.
- Batch fase 2: l’import XML legge e valida i metadata globali KeePass in un oggetto bounded `KeePassXmlImportMetadata`, li rende disponibili nel piano d’import e mostra nell’anteprima UI il nome/generator della sorgente. Il merge verso un vault esistente continua intenzionalmente a non sovrascrivere i metadata globali del destinatario.
- La validazione avviene prima della materializzazione di entry e icone; limiti testuali, colore, retention, provenienza, date, UUID, contatori e protezioni dei campi sono fail-closed. Il piano e la UI eliminano i metadata temporanei in `Dispose`/`finally`.
- File toccati: import XML/piano import Core, nuovo `KeePassXmlImportMetadata`, test XML, `MainWindow.Import.cs`, localizzazioni, `README.md`, `CHANGELOG.md`, matrice dati, catalogo, roadmap, parity e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica locale: test XML mirati **15/15**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **610/610**; build Release condivisa e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **610/610**; `git diff --check` passato. UI verifier non richiesto: nessun layout/rendering/hook desktop è cambiato.
- L’audit UI KeePass reale resta un controllo manuale/esterno: KeePass 2.61 è installato, ma KPScript non è disponibile e la policy di computer-use non consente automazione di password manager. Non viene quindi dichiarato come completato dal verifier headless.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Fasi 0–3 restano in lavorazione sulle voci residue; Phase 4 resta esplicitamente non avviata.
- Prossimi passi: controllo finale, commit/push, PR draft, attesa di tutti i check CI, `ready` e squash-merge solo con CI verde; poi aggiornare questo handoff con il commit/numero PR e scegliere un altro gap implementabile nelle fasi 0–3. Non toccare le PR Dependabot e non avviare Phase 4.

# Session close — 24 December 2026 (KeePass XML database metadata merged)

- PR #192 (`codex/keepass-xml-database-metadata`) ha superato tutti i check richiesti ed è stata squash-mergiata in `main` come `3fc902d` (`Preserve KeePass XML database metadata`). Il branch remoto funzionale è stato eliminato; `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte. Phase 4 non è iniziata.
- Decisione: l’export XML usa lo snapshot autenticato e conserva i metadata KeePass già modellati in Format 2; riferimenti di navigazione verso gruppi/voci escluse dal file vengono rifiutati prima della sostituzione atomica. L’import XML in un vault esistente continua a non sovrascrivere i metadata globali del destinatario.
- File toccati: `SQLitePass.Core/Services/KeePassXmlExportService.cs`, `SQLitePass.Tests/KeePassXmlExportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/DATA_PROTECTION.md`, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/KEEPASS_PARITY.md` e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica: test XML mirati **4/4**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **609/609**; build Release condivisa e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **609/609**; `git diff --check` passato. CI #192 verde per Analyze C#, Linux/Windows duplicati, Semgrep e Assemble; CodeQL/attestazione `skipping` come previsto.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Fasi 0, 1, 2 e 3 restano in lavorazione sulle voci residue; Phase 4 resta esplicitamente non avviata.
- Prossimo blocco: controllare le PR aperte e scegliere il successivo gap implementabile nelle fasi 0–3, aggiornando catalogo/parity/handoff nello stesso batch. Non aprire lavoro di sincronizzazione multi-vault della fase 4.

# Session close — 24 December 2026 (KeePass XML database metadata in progress)

- Branch corrente: `codex/keepass-xml-database-metadata`, derivato da `main` dopo il merge della PR #191. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte. Phase 4 non è iniziata.
- Batch fase 2: l’export XML KeePass conserva ora i metadata già presenti nel payload autenticato Format 2 — generator, timestamp di modifica database, manutenzione/colore, cronologia master key, riferimenti Cestino/gruppo modelli e UUID di navigazione. I riferimenti a gruppi o voci esclusi dal file XML vengono rifiutati prima della sostituzione atomica.
- File toccati: `SQLitePass.Core/Services/KeePassXmlExportService.cs`, `SQLitePass.Tests/KeePassXmlExportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/DATA_PROTECTION.md`, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/KEEPASS_PARITY.md` e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica locale: test XML mirati **4/4**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **609/609**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → 0 warning/0 errori; suite Release → **609/609**; `git diff --check` passato. Il primo build parallelo aveva prodotto solo una collisione temporanea `CS2012`, risolta rilanciando la build Legacy in seriale.
- Decisione: l’import XML in un vault esistente continua a non sovrascrivere metadata globali del destinatario; questo batch documenta e verifica l’export, senza migrazioni SQLite, modifiche UI o cambio del contratto CSV/KDBX. Il conteggio atomico resta **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi.
- Prossimi passi: controllo diff finale, commit/push, apertura PR draft, attesa di tutti i check CI, `ready` e squash-merge solo con CI verde; poi aggiornare questo handoff con il commit/numero PR e scegliere un altro gap implementabile nelle fasi 0–3. Non avviare Phase 4.

# Session close — 24 December 2026 (KeePass CSV custom fields merged)

- PR #191 (`codex/keepass-csv-custom-fields`) ha superato tutti i check richiesti ed è stata squash-mergiata in `main` come `89cde11` (`Preserve custom fields in KeePass CSV export`). Il branch remoto funzionale è stato eliminato; `main` locale è sincronizzata. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte. Phase 4 non è iniziata.
- Decisione: `KeePassCsvExportOptions.IncludeCustomFields` è `false` per compatibilità; quando esplicito, l’export aggiunge `SQLitePassCustomFields`, un array JSON bounded con nome, valore e marker di protezione. L’import valida prima della materializzazione e rifiuta JSON malformato, elementi nulli, duplicati, nomi riservati o payload oltre 1 MiB. Il formato SQLitePass non cambia e gli altri CSV restano byte-compatibili.
- File toccati: API/export/import CSV Core e codec, dialoghi WPF/Avalonia e localizzazioni, test CSV/UI, `README.md`, `CHANGELOG.md`, `docs/DATA_PROTECTION.md`, matrice dati, catalogo, roadmap, parity, `scripts/Verify-ReleaseArtifacts.ps1` e `HANDOFF.md`.
- Verifica: test mirati CSV/UI **13/13**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **609/609**; build Release condivisa e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **609/609**; UI verifier `artifacts/verification/csv-custom-fields-20261224` → **1.560 casi**; `git diff --check` passato; CI #191 verde per Analyze C#, Linux/Windows duplicati, Semgrep e Assemble, con CodeQL/attestazione `skipping` come previsto.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. La voce CSV resta parziale per allegati, cronologia, estensione non standard KeePass e verifiche reali.
- Prossimo blocco: scegliere il successivo gap implementabile nelle fasi 0–3, controllando prima le PR aperte. Non avviare Phase 4.

# Session update — 24 December 2026 (KeePass CSV custom fields in progress)

- Branch corrente: `codex/keepass-csv-custom-fields`, derivato dalla `main` sincronizzata dopo il merge #190. Le sole PR aperte restano Dependabot #25, #26 e #105, intatte; Phase 4 non è iniziata.
- Il prossimo blocco di fase 2 aggiunge l’estensione opt-in `SQLitePassCustomFields` al CSV KeePass: JSON bounded per nome, valore e marker di protezione dei custom field, import validato prima della materializzazione, default e output CSV esistenti invariati. WPF e Avalonia espongono la scelta; il formato SQLitePass non cambia.
- File toccati: opzioni/API export CSV Core, codec custom-field, parser CSV, dialoghi WPF/Avalonia e localizzazioni, test CSV/UI, `README.md`, `CHANGELOG.md`, `docs/DATA_PROTECTION.md`, matrice dati, catalogo, roadmap, parity e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica già completata: test mirati CSV/UI **13/13**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **609/609**; build Release condivisa e Legacy WPF con `--warnaserror` → 0 warning/0 errori; suite Release → **609/609**; UI verifier `artifacts/verification/csv-custom-fields-20261224` → **1.560 casi**; `git diff --check` passato.
- Decisioni: `IncludeCustomFields` è `false` per compatibilità; la colonna è esplicitamente SQLitePass-only e può essere ignorata da KeePass/altre importazioni CSV. Payload malformati, duplicati, nomi riservati, valori nulli o oltre 1 MiB vengono rifiutati prima della mutazione. Il conteggio atomico resta **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi.
- Prossimi passi: completare controllo diff, commit e push, aprire PR draft verso `main`, attendere tutti i check CI, rendere ready e squash-mergiare solo con CI verde; poi aggiornare questo handoff post-merge e scegliere un altro gap implementabile nelle fasi 0–3. Non avviare Phase 4.

# Session close — 24 December 2026 (KeePass XML expanded state merged)

- PR #190 (`codex/kdbx-xml-group-expanded-state`) ha superato tutti i check richiesti ed è stata squash-mergiata in `main` come `5bc6ac3` (`Preserve XML group expanded state`). Il ramo remoto è stato eliminato e `main` locale è sincronizzata. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105, intatte.
- Decisione: l’import XML trasferisce `IsExpanded` nei gruppi creati e mantiene `true` per XML legacy senza elemento; il formato SQLitePass e il comportamento dei merge non cambiano.
- File toccati: import XML Core, test XML, `README.md`, `CHANGELOG.md`, matrice dati, catalogo, roadmap, parity e `HANDOFF.md`.
- Verifica: test mirati XML **4/4**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; build Release condivisa e Legacy WPF con `--warnaserror` → **0 warning/0 errori**; suite Release → **606/606**; `git diff --check` → passato. CI #190: duplicate Linux/Windows, Analyze C#, Semgrep e Assemble passati; CodeQL/attestazione `skipping` come previsto. UI verifier non richiesto: nessun layout, rendering o hook desktop è cambiato.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimo blocco: selezionare un altro item implementabile delle fasi 0–3; non avviare Phase 4.

# Session update — 24 December 2026 (KeePass XML expanded state in progress)

- Branch corrente: `codex/kdbx-xml-group-expanded-state`, derivato da `main` dopo il merge del PR #189. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105 e non sono state toccate.
- L’import XML trasferisce `IsExpanded` nei gruppi creati e mantiene `true` per input legacy senza elemento; il round-trip del writer XML è coperto da test.
- Test mirati XML: **4/4**; restano build/test Release, documentazione finale, commit, PR/CI/merge e chiusura dell’handoff.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimo passo: completare i gate del batch e poi scegliere un altro item implementabile delle fasi 0–3; non avviare Phase 4.

# Session close — 24 December 2026 (KeePass XML group icons merged)

- PR #189 (`codex/kdbx-xml-group-icon-roundtrip`) ha superato tutti i check richiesti ed è stata squash-mergiata in `main` come `85b129a` (`Preserve XML group icon indices`). Il ramo remoto è stato eliminato e `main` locale è sincronizzata. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105, intatte.
- Decisione: l’import XML accetta `Icon` e `IconID` per l’indice icona standard dei gruppi, valida il range 0–68 e completa il round-trip del writer senza cambiare il formato SQLitePass o i comportamenti di merge.
- File toccati: import XML Core, test XML, `README.md`, `CHANGELOG.md`, matrice dati, catalogo, roadmap, parity e `HANDOFF.md`.
- Verifica: test mirati XML **4/4**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; build Release condivisa e Legacy WPF con `--warnaserror` → **0 warning/0 errori**; suite Release → **606/606**; `git diff --check` → passato. CI #189: duplicate Linux/Windows, Analyze C#, Semgrep e Assemble passati; CodeQL/attestazione `skipping` come previsto. UI verifier non richiesto: nessun layout, rendering o hook desktop è cambiato.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimo blocco: selezionare un altro item implementabile delle fasi 0–3; non avviare Phase 4.

# Session update — 24 December 2026 (KeePass XML group icons in progress)

- Branch corrente: `codex/kdbx-xml-group-icon-roundtrip`, derivato da `main` dopo il merge del PR #188. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105 e non sono state toccate.
- L’import XML legge `Icon` e `IconID` per i gruppi, valida gli indici standard 0–68 e li trasferisce nel gruppo creato. Il test di export/import XML copre il round-trip.
- Test mirati XML: **4/4**. Restano da eseguire suite completa, build/test Release, commit, PR/CI/merge e chiusura dell’handoff.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimo passo: completare i gate del batch e poi scegliere un altro item implementabile delle fasi 0–3; non avviare Phase 4.

# Session close — 24 December 2026 (KeePass group order merged)

- PR #188 (`codex/kdbx-group-sort-order`) ha superato tutti i check richiesti ed è stata squash-mergiata in `main` come `2c7ddc7` (`Preserve KeePass group order during import`). Il ramo remoto è stato eliminato e `main` locale è sincronizzata. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105, intatte.
- Decisione: `VaultImportGroup.SortOrder` è un campo opzionale e backward-compatible; KDBX/XML assegnano l’indice di fratello ai gruppi importati, i nuovi gruppi mantengono l’ordine di export e i gruppi già esistenti non vengono modificati silenziosamente. Gli ordini negativi vengono rifiutati.
- File toccati: modello/persistenza import Core, reader KDBX/XML, trasferimenti WPF/Avalonia, test import e documentazione (`README.md`, `CHANGELOG.md`, catalogo, matrice, roadmap, parity e `HANDOFF.md`).
- Verifica: test mirati import **15/15**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; build Release condivisa e Legacy WPF con `--warnaserror` → **0 warning/0 errori**; suite Release → **606/606**; `git diff --check` → passato. CI #188: duplicate Linux/Windows, Analyze C#, Semgrep e Assemble passati; CodeQL/attestazione `skipping` come previsto. UI verifier non richiesto: nessun layout, rendering o hook desktop è cambiato.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimo blocco: selezionare un altro item implementabile delle fasi 0–3; non avviare Phase 4.

# Session update — 24 December 2026 (KeePass group order in progress)

- Branch corrente: `codex/kdbx-group-sort-order`, derivato da `main` dopo il merge del PR #187. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105 e non sono state toccate.
- Il batch aggiunge `VaultImportGroup.SortOrder` opzionale e valida gli ordini non negativi. KDBX/XML assegnano l’indice di fratello ai gruppi importati; il merge non modifica gruppi già esistenti e l’export continua a usare l’ordine autenticato del gruppo.
- Test mirati KDBX/XML import: **15/15**. Build/test completi e Release, documentazione finale, commit, PR/CI/merge e chiusura dell’handoff restano da eseguire.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimo passo: completare i gate del batch e poi scegliere un altro item implementabile delle fasi 0–3; non avviare Phase 4.

# Session close — 24 December 2026 (root group times merged)

- PR #187 (`codex/kdbx-root-group-times`) ha superato tutti i check richiesti ed è stata squash-mergiata in `main` come `23208d2c009ac84c9cbf2142e82226fb63705457` (`Preserve root group times across imports`). Il ramo remoto è stato eliminato e `main` locale è sincronizzata. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105, intatte.
- Decisioni: le date `Times` del gruppo radice KDBX vengono applicate durante la creazione di un nuovo vault; i piani XML e le due UI trasferiscono tutte le date secondarie, il contatore e lo stato temporale nei gruppi creati. `SaveGroupAsync`/`SaveGroupsBatchAsync` hanno un parametro opzionale `preserveUpdatedAt` per l’interchange, senza cambiare il default delle modifiche utente.
- File toccati: storage Core, piani/import KDBX/XML, trasferimenti WPF/Avalonia, test KDBX e documentazione (`README.md`, `CHANGELOG.md`, catalogo, matrice, roadmap, parity, `Verify-ReleaseArtifacts.ps1`).
- Verifica: test mirati KDBX/XML **31/31**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; build Release condivisa e Legacy WPF con `--warnaserror` → **0 warning/0 errori**; suite Release → **606/606**; `git diff --check` → passato. CI #187: duplicate Linux/Windows, Analyze C#, Semgrep e Assemble passati; CodeQL/attestazione `skipping` come previsto. UI verifier non richiesto: nessun layout, rendering o hook desktop è cambiato.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimo blocco: selezionare un altro item implementabile delle fasi 0–3; non avviare Phase 4.

# Session update — 24 December 2026 (root group times and XML transfer in progress)

- Branch corrente: `codex/kdbx-root-group-times`, derivato da `main` dopo il merge del PR #186. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105 e non sono state toccate.
- Il batch preserva le date `Times` del gruppo radice KDBX nella creazione di un nuovo vault e mantiene i tempi secondari nei gruppi XML copiati dalle UI verso `VaultImportGroup`. `SaveGroupAsync`/`SaveGroupsBatchAsync` hanno un parametro opzionale compatibile per preservare `UpdatedAt` durante l’interchange.
- Test mirati KDBX/XML: **31/31**. Build Debug completata con 0 warning/errori; restano da eseguire suite completa, build/test Release, aggiornamento finale del diff, commit, PR draft, CI, merge e chiusura dell’handoff.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimo passo: completare i gate del batch e poi selezionare un altro item implementabile delle fasi 0–3; non avviare Phase 4.

# Session close — 24 December 2026 (KDBX group secondary times merged)

- PR #186 (`codex/kdbx-group-secondary-times`) ha superato tutti i check obbligatori ed è stata squash-mergiata in `main` come `e8ffe3218d6c7c3749dd5cdf7d38b207d88801d1` (`Preserve KeePass group secondary times (#186)`). Il ramo remoto è stato eliminato e `main` locale è sincronizzato con `origin/main`. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105, intatte.
- Decisione: il payload Format 2 conserva opzionalmente le date secondarie e il contatore d’uso dei gruppi (`LastAccessAt`, `ExpiryDate`, `UsageCount`, `LocationChangedAt`); KDBX/XML fanno round-trip di `LastAccessTime`, `ExpiryTime`/`Expires`, `UsageCount` e `LocationChanged`. I contatori negativi vengono rifiutati e i gruppi già esistenti non vengono sovrascritti silenziosamente.
- File toccati: modelli Core/storage/import, servizi KDBX/XML, test KDBX/XML, `README.md`, `CHANGELOG.md`, matrice dati, catalogo, roadmap, parity e `HANDOFF.md`.
- Verifica: test mirati KDBX/XML **27/27**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; build Release condivisa e Legacy WPF con `--warnaserror` → **0 warning/0 errori**; suite Release → **606/606**; `git diff --check` → passato. CI #186: duplicate Linux/Windows, Analyze C#, Semgrep e Assemble passati; CodeQL/attestazione `skipping` come previsto. UI verifier non richiesto: nessun layout, rendering o hook desktop è cambiato.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimo blocco: selezionare un altro item implementabile delle fasi 0–3; non avviare Phase 4.

# Session update — 24 December 2026 (KDBX group secondary times in progress)

- Branch corrente: `codex/kdbx-group-secondary-times`, derivato da `main` dopo il merge del PR #185. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105 e non sono state toccate.
- Il batch estende il payload Format 2 in modo additivo con `PwGroup.LastAccessAt`, `ExpiryDate`, `UsageCount` e `LocationChangedAt`. KDBX e XML importano/esportano `LastAccessTime`, `ExpiryTime`/`Expires`, `UsageCount` e `LocationChanged`; i contatori negativi vengono rifiutati e i gruppi già esistenti non vengono sovrascritti silenziosamente.
- File toccati: modelli Core/storage/import, servizi KDBX/XML, test KDBX/XML, `README.md`, `CHANGELOG.md`, matrice dati, catalogo, roadmap, parity e `HANDOFF.md`.
- Verifica completata: test mirati KDBX/XML **27/27**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; suite Release → **606/606**; `git diff --check` → passato. UI verifier non richiesto: nessun layout, rendering o hook desktop è cambiato.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi. Prossimi passi: commit, PR draft, CI completa, merge solo dopo check verdi, sincronizzazione `main` e chiusura dell’handoff; poi scegliere il successivo item implementabile delle fasi 0–3.

# Session close — 24 December 2026 (KDBX REF report alignment merged)

- PR #185 (`codex/kdbx-reference-report`) è stata resa pronta dopo la riesecuzione dei check e squash-mergiata in `main` come `c113372d24e700fac0482c221b476dc1f767c9bc` (`Align KDBX reference reporting (#185)`). La prima esecuzione aveva incontrato una cancellazione intermittente nel test Avalonia `SharedDesktopRejectsBadCredentialsAndClearsThePageOnLock`; la riesecuzione è passata. Il ramo remoto è stato eliminato e `main` locale è sincronizzato con `origin/main`.
- Decisione: i valori KDBX validi contenenti `{REF:...}` sono dati supportati e restano preservati senza il report obsoleto `KdbxUnsupportedKeePassReferences`; risoluzione, sintassi malformata, cicli e target non risolti restano percorsi distinti e validati. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105, intatte.
- File toccati: import Core e test KDBX, localizzazioni e test localizzazione, `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, matrice dati, catalogo, roadmap, parity e `HANDOFF.md`.
- Verifica locale: test mirati KDBX/localizzazione **20/20**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; build Release condivisa e Legacy WPF con `--warnaserror` → **0 warning/0 errori**; suite Release → **606/606**; `git diff --check` → passato. Il verifier UI non è richiesto: nessun layout, rendering o hook desktop è cambiato.
- Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi di complessità o impatto. Prossimo blocco: scegliere e chiudere il successivo item implementabile delle fasi 0–3, senza avviare Phase 4.

# Session update — 24 December 2026 (KDBX REF report alignment in progress)

- Branch corrente: `codex/kdbx-reference-report`, derivato da `main` dopo il merge del PR #184. Le sole PR aperte sono Dependabot #25, #26 e #105; non sono state toccate. Phase 4 non è iniziata.
- L’import KDBX conserva già i valori con `{REF:...}` e il resolver Auto-Type bounded li gestisce nello snapshot autenticato; è stato rimosso il report erroneo `KdbxUnsupportedKeePassReferences` che classificava questi valori come perdita. Sintassi malformata, cicli e target non risolti restano errori di input/runtime separati.
- File toccati: `SQLitePass.Core/Services/KdbxImportService.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, localizzazioni e test localizzazione, `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, matrice dati, catalogo, roadmap, parity e `HANDOFF.md`.
- Verifica: test mirati KDBX/localizzazione **20/20**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; build Release condivisa e Legacy WPF → **0 warning/0 errori**; suite Release → **606/606**; `git diff --check` → passato. Il verifier UI non è richiesto: nessun layout, rendering o hook desktop è cambiato.
- Prossimi passi: commit, PR draft, CI completa, merge solo dopo check verdi, sincronizzazione `main` e aggiornamento handoff post-merge. Conteggio atomico invariato: **48 = 15 complete, 26 parziali, 6 mancanti, 1 fuori ambito**, senza pesi.

# Session close — 24 December 2026 (group-tag editing merged)

- PR #184 (`codex/group-tag-editing`) è stata resa pronta dopo tutti i check verdi e squash-mergiata in `main` come `21ac039` (`Add group tag editing to desktop clients (#184)`). Il ramo remoto è stato eliminato e `main` locale è sincronizzato con `origin/main`. Phase 4 non è iniziata; le sole PR aperte restano Dependabot #25, #26 e #105, intatte.
- Il batch completa l’editing dei tag gruppo nei dialoghi singoli e batch WPF/Avalonia. `GroupBatchEdit` valida 4.096 unità UTF-16 e rifiuta caratteri di controllo; la scrittura riusa `SaveGroupsBatchAsync` con controllo revisioni. I tag sono disponibili durante creazione/rinomina e i campi batch non selezionati restano invariati.
- File toccati: `SQLitePass.Core/Models/GroupBatchEdit.cs`, dialoghi gruppo e batch in `SQLitePass.Desktop`/`SQLitePass.UI`, localizzazioni, test Core/Avalonia/localizzazione, `README.md`, `CHANGELOG.md`, `docs/GROUP_NOTES.md`, matrice dati, catalogo, roadmap, parity, `HANDOFF.md` e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica locale: test mirati **20/20**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **606/606**; `git diff --check` → passato.
- UI verifier: `dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/group-tag-editing-0170b907354e4372bcd97ca92fa29ad6` → **1.560 casi** e session/editor superati. Il verifier è headless e non certifica l’interazione con una finestra reale.
- CI PR #184: Analyze C#, entrambe le Verify Linux/Windows duplicate, Semgrep OSS/SAST e Assemble passati; CodeQL e attestazione release `skipping` come previsto. Il conteggio atomico resta **48 = 15 complete, 26 parziali, 6 mancanti e 1 fuori ambito**, senza pesi.
- Prossimo blocco: scegliere il successivo item implementabile delle fasi 0–3 da `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`; priorità residua a proprietà KDBX modellabili o adapter documentati, mantenendo separati i gate esterni KeePass reale e le matrici native. Non avviare Phase 4 e lasciare intatte le PR Dependabot.

# Session update — 24 December 2026 (group-tag editing batch in progress)

- Branch corrente: `codex/group-tag-editing`, derivato da `main` sincronizzato dopo il merge del PR #183. Le sole PR aperte restano Dependabot #25, #26 e #105; non sono state toccate. Phase 4 non è iniziata.
- Il batch aggiunge editing dei tag gruppo nei dialoghi singoli e batch di Avalonia e WPF. `GroupBatchEdit` valida 4.096 unità UTF-16 e rifiuta caratteri di controllo; la scrittura riusa `SaveGroupsBatchAsync` con controllo revisioni. I tag sono disponibili anche durante creazione/rinomina e i campi batch non selezionati restano invariati.
- File toccati: `SQLitePass.Core/Models/GroupBatchEdit.cs`, dialoghi gruppo e batch in `SQLitePass.Desktop`/`SQLitePass.UI`, `SQLitePass.UI/Localization/*.json`, test Core/Avalonia/localizzazione, `README.md`, `CHANGELOG.md`, `docs/GROUP_NOTES.md`, matrice dati, catalogo, roadmap, parity e `scripts/Verify-ReleaseArtifacts.ps1`.
- Verifica completata: test mirati **20/20**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **606/606**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **606/606**; `git diff --check` → passato.
- UI verifier eseguito con `dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/group-tag-editing-0170b907354e4372bcd97ca92fa29ad6`: **1.560 casi**, session/editor superati; il verifier resta headless e non certifica l’interazione con una finestra reale.
- Il conteggio atomico resta **48 = 15 complete, 26 parziali, 6 mancanti e 1 fuori ambito**, senza pesi. Prossimi passi: diff finale, commit, PR draft, CI completa, merge solo dopo check verdi, sincronizzazione `main` e chiusura di questo handoff. Restano interoperabilità KeePass reale multi-versione, altre proprietà/adapter documentati e matrici native accessibility/clipboard/Auto-Type.

# Session close — 24 December 2026 (KDBX 4.1 group tags merged)

- PR #183 (`codex/kdbx-group-tags`) è stata resa pronta dopo i check verdi e squash-mergiata in `main` come `9e2761b` (`Preserve KeePass 4.1 group tags`); il ramo remoto è stato eliminato e `main` locale è sincronizzato con `origin/main`. Il batch resta in Phase 0–3; Phase 4 non è iniziata. Le sole PR aperte restano Dependabot #25, #26 e #105 e non sono state toccate.
- Decisione: aggiungere `PwGroup.Tags` come campo additivo nel payload JSON cifrato di Format 2, con limite di 4096 caratteri e rifiuto dei caratteri di controllo. KDBX 4.1 e KeePass XML conservano tag di radice/gruppo; KDBX 3.x rifiuta l’export se la proprietà andrebbe persa. I gruppi destinazione già esistenti non vengono sovrascritti silenziosamente.
- Il filtro tag esatto ora include i tag ereditati dai gruppi antenati. L’import KDBX/XML usa piani disposable, pulisce i tag temporanei e produce `KdbxPreservedGroupTags`; il report `KdbxUnsupportedFolderTags` resta solo per un input KDBX pre-4.1 che esponga tag non supportati. Le UI avvisano quando i tag della radice XML non vengono applicati a un vault già esistente.
- File toccati: modelli/storage/import-export Core, reader/writer e modello `SQLitePass.Kdbx`, import XML e trasferimenti WPF/Avalonia, localizzazioni, test KDBX/XML/filtro/localizzazione, `README.md`, `CHANGELOG.md`, matrice dati, catalogo, roadmap, parity e `scripts/Verify-ReleaseArtifacts.ps1`.
- Comandi/esiti: `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **605/605**; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **605/605**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `git diff --check` → passato. Test mirati KDBX/XML/filtro/localizzazione → **50/50**.
- Il verifier UI non è stato eseguito: nessun layout/rendering/hook desktop è cambiato e il verifier è headless, quindi non dimostrerebbe l’interazione reale del client. Il conteggio atomico resta **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, senza pesi.
- CI PR #183: entrambi i Verify Linux/Windows (inclusi i duplicate), Analyze C#, Semgrep/OSS e Assemble sono passati; CodeQL e attestazione release sono stati `skipping` come nei batch precedenti. Prossimo: creare un nuovo ramo `codex/` da `main` e scegliere il successivo item implementabile Phase 0–3. Restano editing UI dei tag gruppo, round-trip KeePass reale multi-versione, altre proprietà/adapter documentati e matrici native accessibility/clipboard/Auto-Type.

# Session close — 24 December 2026 (KDBX group icon validation merged)

- PR #182 (`codex/kdbx-group-icon-validation`) corrects the preceding Phase 1–2 group presentation batch: standard KDBX group icon indices are fail-closed at 0–68 on import/export, and supported standard icons are no longer added to `KdbxUnsupportedDefaultFolderIcons`.
- PR #182 passed both duplicate Linux/Windows Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks. It was marked ready and squash-merged into `main` as `d7c81f7` (`Validate KDBX group icon indices`). The remote feature branch was deleted, and local `main` is synchronized with `origin/main`.
- The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights. No SQLite schema migration, API break or desktop UI change is required.
- Files changed: `SQLitePass.Kdbx/Kdbx/KdbxXmlReader.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlWriter.cs`, `SQLitePass.Core/Services/KdbxImportService.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, and `scripts/Verify-ReleaseArtifacts.ps1`.
- Verification: targeted KDBX tests **27/27**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **604/604**; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **604/604**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `git diff --check` → passato. UI verifier non richiesto perché non cambiano layout, rendering o hook; il percorso verifier è headless e non dimostra l’interazione reale del client. Phase 4 is not started.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 item. Real KeePass multi-version round trips, other KDBX properties, additional documented adapters and native accessibility/clipboard/Auto-Type matrices remain open. Leave Dependabot #25, #26 and #105 untouched.

# Session close — 24 December 2026 (KDBX group presentation metadata merged)

- PR #181 (`codex/kdbx-group-presentation`) passed both duplicate Linux/Windows Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks. It was marked ready and squash-merged into `main` as `9a0f42b` (`Preserve KDBX group presentation metadata`). The remote feature branch was deleted, and local `main` is synchronized with `origin/main`.
- This Phase 1–2 batch carries bounded standard group icon indices and `IsExpanded` into newly created groups; export already mapped them and round-trip coverage verifies both. Existing destination groups are not silently overwritten. Phase 4 is not started.
- The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights. No SQLite schema migration, API break or desktop UI change is required.
- Files changed: `SQLitePass.Core/Models/VaultImportGroup.cs`, `SQLitePass.Core/Database/VaultImport.cs`, `SQLitePass.Core/Services/KdbxImportService.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, `SQLitePass.Tests/KdbxExportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/KEEPASS_PARITY.md`, `scripts/Verify-ReleaseArtifacts.ps1`.
- Verification: targeted KDBX tests **27/27**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **604/604**; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **604/604**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `git diff --check` → passato. UI verifier non richiesto perché non cambiano layout, rendering o hook; il percorso verifier è headless e non dimostra l’interazione reale del client.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 item. Real KeePass multi-version round trips, other KDBX properties, additional documented adapters and native accessibility/clipboard/Auto-Type matrices remain open. Leave Dependabot #25, #26 and #105 untouched.

# Session close — 24 December 2026 (KDBX entry navigation metadata merged)

- PR #180 (`codex/kdbx-entry-navigation`) passed both duplicate Linux/Windows Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks. It was marked ready and squash-merged into `main` as `c872d11` (`Preserve KDBX entry navigation metadata`). The remote feature branch was deleted, and local `main` is synchronized with `origin/main`.
- This Phase 0–3 batch preserves KeePass `LastSelectedEntry` and `LastTopVisibleEntry` in optional authenticated Format 2 metadata and KDBX 3/4 XML. Source UUIDs exist only on the transient import plan; `ImportEntriesAsync` returns the source-to-destination mapping and the vault stores authenticated SQLitePass entry IDs. Export validates both IDs before writing KDBX. Phase 4 is not started.
- Tests extend the KDBX fixture with active entry navigation and verify import mapping plus independent export reopen. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights. No SQLite schema migration, API break or desktop UI change is required.
- Files changed: `SQLitePass.Kdbx/Models/Metadata.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlReader.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlWriter.cs`, `SQLitePass.Core/Models/VaultMetadata.cs`, `SQLitePass.Core/Models/PwEntry.cs`, `SQLitePass.Core/Models/VaultImportResult.cs`, `SQLitePass.Core/Database/SqliteStorageProvider.cs`, `SQLitePass.Core/Database/VaultImport.cs`, `SQLitePass.Core/Services/KdbxImportPlan.cs`, `SQLitePass.Core/Services/KdbxImportService.cs`, `SQLitePass.Core/Services/KdbxExportService.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, `SQLitePass.Tests/KdbxExportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/KEEPASS_PARITY.md`, `scripts/Verify-ReleaseArtifacts.ps1`.
- Verification: targeted KDBX tests **27/27**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **604/604**; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **604/604**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `git diff --check` → passato. UI verifier non richiesto perché non cambiano layout, rendering o hook; il percorso verifier è headless e non dimostra l’interazione reale del client.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 item. Real KeePass multi-version round trips, other KDBX properties, additional documented adapters and native accessibility/clipboard/Auto-Type matrices remain open. Leave Dependabot #25, #26 and #105 untouched.

# Session close — 24 December 2026 (KDBX navigation metadata merged)

- PR #179 (`codex/kdbx-navigation-metadata`) passed both duplicate Linux/Windows Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks. It was marked ready and squash-merged into `main` as `9f00ec0` (`Preserve KDBX navigation metadata`). The remote feature branch was deleted, and local `main` is synchronized with `origin/main`.
- This Phase 0–3 batch preserves KeePass `LastSelectedGroup` and `LastTopVisibleGroup` in optional authenticated Format 2 metadata and KDBX 3/4 XML. Import stores source paths in the disposable plan, remaps only active groups into the new vault, rejects missing/ambiguous mappings, and excludes the Recycle Bin. Export validates that preserved IDs belong to the authenticated snapshot and emits stable KDBX UUIDs. Phase 4 was not started.
- Tests added/updated cover KDBX import path remapping and independent export reopen. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights. No SQLite schema migration, API break or desktop UI change is required.
- Files changed: `SQLitePass.Kdbx/Models/Metadata.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlReader.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlWriter.cs`, `SQLitePass.Core/Models/VaultMetadata.cs`, `SQLitePass.Core/Database/SqliteStorageProvider.cs`, `SQLitePass.Core/Services/KdbxImportPlan.cs`, `SQLitePass.Core/Services/KdbxImportService.cs`, `SQLitePass.Core/Services/KdbxExportService.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, `SQLitePass.Tests/KdbxExportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/KEEPASS_PARITY.md`, `scripts/Verify-ReleaseArtifacts.ps1`.
- Verification: targeted KDBX tests **27/27**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **604/604**; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **604/604**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → **0 warning/0 errori**; `git diff --check` → passato. UI verifier non eseguito perché il batch non modifica layout, rendering o hook; il percorso verifier è headless e non dimostra l’interazione reale del client.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 item. Real KeePass multi-version round trips, additional KDBX properties, other documented adapters and native accessibility/clipboard/Auto-Type matrices remain open. Leave Dependabot #25, #26 and #105 untouched.

## Session close — 24 December 2026 (KDBX database change timestamps merged)

- PR #178 (`codex/kdbx-database-change-times`) passed both duplicate Linux/Windows Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks. It was marked ready and squash-merged into `main` as `6e893f5` (`Preserve KDBX database change timestamps`). The remote feature branch was deleted, and local `main` is synchronized with `origin/main`.
- The open PR list was checked before the batch and after merge; only Dependabot #25, #26 and #105 remain open and were not touched.
- Il batch aggiunge `DatabaseNameChanged`, `DatabaseDescriptionChanged` e `SettingsChanged` al payload Format 2 opzionale/autenticato e al boundary KDBX. `SettingsChanged` viene serializzato solo per KDBX 4+, come richiesto dal formato; KDBX 3 non emette il campo. Nessuna migrazione SQLite, modifica UI o nuova semantica locale della retention.
- Test mirati KDBX: **26/26**. Suite Debug: **603/603**. Suite Release: **603/603**. Build Release condivisa e Legacy WPF: **0 warning/0 errori**. `git diff --check`: passato. Il verifier UI non è richiesto perché non cambiano layout, rendering o hook desktop.
- File aggiunti/modificati nel batch: `SQLitePass.Kdbx/Models/Metadata.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlReader.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlWriter.cs`, `SQLitePass.Core/Models/VaultMetadata.cs`, `SQLitePass.Core/Database/SqliteStorageProvider.cs`, `SQLitePass.Core/Services/KdbxImportPlan.cs`, `SQLitePass.Core/Services/KdbxImportService.cs`, `SQLitePass.Core/Services/KdbxExportService.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, `SQLitePass.Tests/KdbxExportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/KEEPASS_PARITY.md` e `scripts/Verify-ReleaseArtifacts.ps1`.
- Comandi/esiti: `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **603/603**; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **603/603**; entrambe le build Release con `--warnaserror` → **0 warning/0 errori**; test KDBX mirati → **26/26**; `git diff --check` → passato. Il verifier UI non è stato eseguito perché non sono cambiati layout, rendering o hook desktop; il suo percorso headless non certifica l’interazione reale del client.
- Prossimo passo: selezionare il successivo batch implementabile di Phase 0–3 da `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`; il conteggio atomico resta **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, senza pesi. Restano round-trip KeePass reali multi-versione, matrici native accessibility/clipboard/Auto-Type, altri adapter documentati e browser transport. Lasciare intatti Dependabot #25, #26 e #105.

## Session close — 24 December 2026 (KDBX maintenance metadata merged)

- PR #177 (`codex/kdbx-maintenance-metadata`) passed both duplicate Linux/Windows Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks. It was marked ready and squash-merged into `main` as `47de728` (`Preserve KDBX maintenance metadata`). The remote feature branch was deleted, and local `main` is synchronized with `origin/main`.
- The open PR list was checked before the batch and after merge; only Dependabot #25, #26 and #105 remain open and were not touched.
- The KDBX boundary now carries KeePass `MaintenanceHistoryDays` and database `Color` through optional authenticated Format 2 metadata and KDBX 3/4 XML. Maintenance days must be non-negative; color must be empty or `#RRGGBB`. Existing callers and old Format 2 payloads remain compatible, and no SQLite schema migration or UI change is required.
- Import/export tests cover the values after independent reopen and reimport; invalid maintenance days and colors are rejected before mutation. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights.
- Files changed in this batch: `SQLitePass.Kdbx/Models/Metadata.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlReader.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlWriter.cs`, `SQLitePass.Core/Models/VaultMetadata.cs`, `SQLitePass.Core/Database/SqliteStorageProvider.cs`, `SQLitePass.Core/Services/KdbxImportPlan.cs`, `SQLitePass.Core/Services/KdbxImportService.cs`, `SQLitePass.Core/Services/KdbxExportService.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, `SQLitePass.Tests/KdbxExportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/KEEPASS_PARITY.md` and `scripts/Verify-ReleaseArtifacts.ps1`.
- Verification: targeted KDBX tests **26/26**, full Debug suite **603/603**, full Release suite **603/603**, shared Release build **0 warnings/errors**, Legacy WPF Release build **0 warnings/errors**, `git diff --check` passed. UI verifier was not run because no desktop layout, rendering or platform hook changed; its headless nature is documented and does not certify real client interaction.
- Commands and outcomes: targeted KDBX tests **26/26**; `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **603/603**; `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` → **603/603**; both Release solution builds with `--warnaserror` → **0 warnings/errors**; `git diff --check` → passed. UI verifier was not run because no desktop layout, rendering or platform hook changed; its headless nature is documented and does not certify real client interaction.
- Next: select the next cohesive implementable Phase 0–3 batch from `KEEPASS_PARITY.md`/`KEEPASS_FEATURE_CATALOG.md`; external KeePass multi-version round trips, native accessibility/clipboard/Auto-Type matrices, other documented adapters and browser transport remain open. Keep Dependabot #25, #26 and #105 untouched.

## Session close — 24 December 2026 (KDBX chronology metadata merged)

- PR #176 (`codex/kdbx-metadata-chronology`) passed the required duplicate Linux/Windows Verify workflows, Analyze C#, Semgrep/OSS and Assemble checks; CodeQL and release attestation were skipped as accepted checks. It was marked ready and squash-merged into `main` as `cde9a4d` (`Preserve KeePass KDBX chronology metadata`). The remote feature branch was deleted, and local `main` is synchronized with `origin/main`.
- Local verification for the merged batch: Debug suite **603/603**, Release suite **603/603**, shared Release build and Legacy WPF Release build both passed with 0 warnings/errors, and `git diff --check` passed. The UI verifier was not run because no desktop layout, rendering or platform hook changed.
- The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights. Phase 2 now records the four additional KDBX chronology metadata values; Phase 3 documentation now states the official KeePass 2.x placeholder list is covered within the bounded contract. Remaining gates are external KeePass multi-version round trips, native accessibility/clipboard/Auto-Type matrices, other documented adapters and the browser transport threat-model decision.
- Next session: inspect `KEEPASS_PARITY.md` and `KEEPASS_FEATURE_CATALOG.md` from updated `main`, choose the next cohesive implementable batch in phases 0–3, and leave Dependabot PRs #25, #26 and #105 untouched.

## Session update — 24 December 2026 (KDBX chronology metadata)

### Current branch and batch

- Branch corrente: `codex/kdbx-metadata-chronology`, derivato da `main` sincronizzato a `efbca49`. Non risultano PR di SQLitePass aperte; le sole PR aperte sono Dependabot #25, #26 e #105 e restano intatte.
- Il boundary KDBX conserva ora quattro metadata KeePass precedentemente persi: `DefaultUserNameChanged`, `RecycleBinChanged`, `EntryTemplatesGroupChanged` e `MasterKeyChangeForce`. I valori sono opzionali nel payload autenticato Format 2, vengono letti/scritti dal metadata XML KDBX 3/4 e il sentinel `MasterKeyChangeForce=-1` viene mantenuto.
- `SqliteStorageProvider.SaveKeePassDatabaseProvenanceAsync` accetta i nuovi valori in modo additivo; generator, date e contatori restano validati prima della scrittura autenticata. I valori esistenti senza i nuovi campi mantengono il payload precedente e non richiedono migrazione di schema.
- I test KDBX verificano import in un nuovo vault, export con riapertura indipendente, le tre date, il sentinel `-1` e il rifiuto di `MasterKeyChangeForce < -1`. La documentazione chiarisce inoltre che il codice supporta l’elenco ufficiale dei placeholder KeePass 2.x entro il contratto bounded; restano rifiutate per policy le forme `{CMD}` shell/elevated/document.
- File toccati: `SQLitePass.Kdbx/Models/Metadata.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlReader.cs`, `SQLitePass.Kdbx/Kdbx/KdbxXmlWriter.cs`, `SQLitePass.Core/Models/VaultMetadata.cs`, `SQLitePass.Core/Database/SqliteStorageProvider.cs`, `SQLitePass.Core/Services/KdbxImportPlan.cs`, `SQLitePass.Core/Services/KdbxImportService.cs`, `SQLitePass.Core/Services/KdbxExportService.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, `SQLitePass.Tests/KdbxExportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/KEEPASS_PARITY.md`, `scripts/Verify-ReleaseArtifacts.ps1`.

### Verification and next steps

- Comandi/esiti: `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` → **603/603**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` → 0 warning/error; `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` → 0 warning/error; `git diff --check` → superato. Il primo build Legacy lanciato in parallelo è fallito solo per il lock concorrente su `AssemblyInfo.cs`, poi il rerun sequenziale è passato. La suite Release e il verifier UI non sono ancora stati eseguiti in questa sessione; il verifier UI non è richiesto perché non sono cambiati layout, rendering o hook desktop.
- Il conteggio atomico del catalogo resta **48 = 15 complete + 26 parziali + 6 mancanti + 1 fuori ambito**, senza pesi di complessità o impatto. Il prossimo passo è completare la suite Release, commit, PR draft, CI, merge dopo i check verdi e sincronizzazione di `main`.

## Session update — 23 December 2026 (KDBX 3 protected binary writer)

### Current branch and batch

- PR #175 from `codex/kdbx3-binary-roundtrip` passed both duplicate Verify workflows (Linux/Windows), Analyze C#, Semgrep/OSS and Assemble, was marked ready and squash-merged into `main` as `d67505b` (`Complete KeePass KDBX3 binary round trip`). The remote feature branch was deleted and local `main` is synchronized with `origin/main`.
- The KDBX 3.1 writer now emits KeePass `Protected="True"` for protected metadata binaries and processes those bytes through the stateful protected stream before serializing entry strings. Unprotected binaries continue to use the existing GZip pool format. The existing KDBX3 export test now covers protected and plain attachment bytes/flags after independent reopen and reimport.
- Additional local external check: a temporary synthetic KDBX 3.1 export was opened with the installed KeePass 2.62 KeePassLib; KeePass recovered the synthetic password and both `plain.bin`/`protected.bin` attachments with the expected protection flags. This is local producer evidence, not a multi-version CI test.
- Files changed in this pending batch: `SQLitePass.Kdbx/Kdbx/KdbxXmlWriter.cs`, `SQLitePass.Tests/KdbxExportTests.cs`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, and `scripts/Verify-ReleaseArtifacts.ps1`.
- The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights. This batch adds evidence to KDBX import/export parity but does not close real KeePass multi-version round trips or the remaining KDBX properties.

### Verification and next steps

- Targeted KDBX3 export test: **1/1**. Full Debug suite: **603/603**. Shared Release build: 0 warnings/errors. Legacy WPF Release build: 0 warnings/errors. Release suite: **603/603**. `git diff --check` remains to run after the final documentation review. UI verifier intentionally not rerun: no desktop layout, rendering or platform hook changed.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 gap. Real KeePass multi-version export opening, remaining KDBX properties, external adapters, native accessibility and browser transport remain open. Leave Dependabot PRs #25, #26 and #105 untouched.

## Session update — 23 December 2026 (KDBX 3 protected binary reader)

### Current branch and batch

- PR #174 from `codex/kdbx3-rich-reader` passed both duplicate Verify workflows (Linux/Windows), Analyze C#, Semgrep/OSS and Assemble, was marked ready and squash-merged into `main` as `55ad0f9` (`Fix KeePass KDBX3 protected binary import`). The remote feature branch was deleted and local `main` is synchronized with `origin/main`.
- The bounded KDBX 3 reader now honors KeePass `Protected="True"` on `<Meta><Binaries>`: it decrypts the binary-pool bytes through the existing protected stream before decompression, retains `IsProtected`, preserves the existing 128 MiB aggregate limit and keeps cleanup/error paths bounded. This fixes protected attachments desynchronizing subsequent protected strings and history entries.
- The checked-in KeePass 2.62 KDBX 3.1 producer fixture was regenerated with the optional `-IncludeRichPayload` switch and now contains a protected synthetic attachment plus one history revision. `ImportsKeePass262ProducerKdbx3Fixture` verifies the recovered attachment name/data/flag and history password. No real credentials or SQLite Format 2 changes were introduced.
- Files changed: `SQLitePass.Kdbx/Kdbx/KdbxXmlReader.cs`, `SQLitePass.Tests/KdbxImportTests.cs`, the KDBX 3.1 binary fixture and producer script/fixture guide, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, and `scripts/Verify-ReleaseArtifacts.ps1`.
- The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, with no complexity or impact weights. Phase 0 rich producer fixtures now have evidence for KDBX 3.1/4.0; remaining Phase 0 gates are other KeePass versions/producers and real round-trips.

### Verification and next steps

- Targeted producer test: **1/1**. Full Debug suite: **603/603**. Shared Release build: 0 warnings/errors. Legacy WPF Release build: 0 warnings/errors. Release suite: **603/603**. `git diff --check`: passed. UI verifier intentionally not rerun: no desktop layout, rendering or platform hook changed.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 gap, prioritizing real KeePass export round-trip evidence or the remaining bounded group-property batch. Leave Dependabot PRs #25, #26 and #105 untouched.

## Session update — 23 December 2026 (Bitwarden JSON hardening merged)

### Current branch and batch

- PR #173 from `codex/bitwarden-import-hardening` passed both duplicate Verify workflows (Linux/Windows), Analyze C#, Semgrep/OSS and Assemble, was marked ready and squash-merged into `main` as `603f692` (`Harden Bitwarden JSON import (#173)`). The remote feature branch was deleted and local `main` is synchronized with `origin/main`.
- This Phase 2 batch hardens the existing Bitwarden JSON import: nested `folders` are reconstructed through `folderId` up to 32 levels; duplicate IDs, cycles and missing parents fail closed; additional URIs, source item type, card/identity properties and the original JSON are retained as protected custom fields. Native fields remain limited to the login username/password and first URI. SQLite Format 2 and authenticated atomic import/write contracts are unchanged.
- Updated `docs/EXTERNAL_IMPORT_ADAPTERS.md`, README, CHANGELOG, parity/catalog/roadmap and `scripts/Verify-ReleaseArtifacts.ps1`. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights.

### Verification and next steps

- Targeted Bitwarden tests pass **7/7**; full Debug and Release suites pass **603/603**; shared and Legacy WPF Release builds pass with 0 warnings/errors; `git diff --check` passes. The UI verifier was not rerun because this batch changed only Core import behavior, tests and documentation, not desktop layouts or platform hooks. Required PR CI passed both duplicate Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 gap. The external adapter item remains partial for other documented formats, the headerless 1PW/1Password Pro profile, source-product round trips and KeePass-real interoperability. Phase 0 KDBX 3 rich binary/history reader support, remaining group properties, native accessibility and browser transport also remain open.

## Session update — 23 December 2026 (KeePass 2.62 producer fixtures merged)

### Current branch and batch

- PR #172 from `codex/keepass-producer-fixtures` passed both duplicate Verify workflows (Linux/Windows), Analyze C#, Semgrep/OSS and Assemble, was marked ready and squash-merged into `main` as `1a3bdb0` (`Expand KeePass 2.62 producer fixtures (#172)`). The remote feature branch was deleted and local `main` is synchronized with `origin/main`.
- This Phase 0 batch regenerates the encrypted KeePass 2.62 producer fixtures with the installed KeePass writer. KDBX 4.0 now contains synthetic group notes/defaults, tags, Auto-Type, one protected attachment and one history revision; KDBX 3.1 contains group properties, tags and Auto-Type. The richer KDBX 3 binary/history payload remains on the independent synthetic fixture because the bounded KDBX 3 reader rejects it without a safe degradation path.
- Added producer-field assertions and updated the fixture reproduction note, README, CHANGELOG, parity/catalog/roadmap. No real credentials were used, SQLite Format 2 is unchanged, and the atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights.

### Verification and next steps

- Targeted producer tests pass **2/2**; full Debug and Release suites pass **601/601**; shared and Legacy WPF Release builds pass with 0 warnings/errors; `git diff --check` passes. The UI verifier was not rerun because this batch changed only encrypted fixtures, test assertions and documentation, not desktop layouts or platform hooks. Required PR CI passed both duplicate Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 gap. The real KeePass multi-version round-trip, KDBX 3 rich binary/history reader boundary, remaining group properties, other documented import formats, native accessibility, browser transport and external desktop interoperability remain explicitly open.

## Session update — 23 December 2026 (Keeper CSV adapter merged)

### Current branch and batch

- PR #171 from `codex/keeper-csv-adapter` passed both duplicate Verify workflows (Linux/Windows), Analyze C#, Semgrep/OSS and Assemble, was marked ready and squash-merged into `main` as `ad2f130` (`Add Keeper CSV import adapter (#171)`). The remote feature branch was deleted and local `main` is synchronized with `origin/main`.
- This Phase 2 batch adds `VaultImportFormat.KeeperCsv`, a bounded `KeeperCsvImportAdapter` in the reusable registry, file routing and localized WPF/Avalonia commands. The documented `Folder`, `Title`, `Login`, `Password`, `Website Address` and `Notes` fields map explicitly; folder paths become groups, while `Shared Folder`, custom fields and other unsupported columns remain protected custom fields. SQLite Format 2 and authenticated atomic import/write contracts are unchanged.
- Updated `docs/EXTERNAL_IMPORT_ADAPTERS.md`, README, CHANGELOG, parity/catalog/roadmap and `scripts/Verify-ReleaseArtifacts.ps1`. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights.

### Verification and next steps

- Targeted external-adapter tests pass **8/8**; full Debug and Release suites pass **601/601**; shared and Legacy WPF Release builds pass with 0 warnings/errors; the UI verifier rendered **1,560 in-memory layout cases** without showing windows or sending desktop input; `git diff --check` passes. Required PR CI passed both duplicate Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 gap. The external adapter item remains partial: the headerless tab-delimited 1PW/1Password Pro profile, other documented formats and source-product/KeePass-real round trips remain open. Native accessibility, browser transport and external desktop interoperability must not be marked complete without their required evidence.

## Session update — 23 December 2026 (Dashlane CSV adapter merged)

### Current branch and batch

- PR #170 from `codex/dashlane-csv-adapter` passed both duplicate Verify workflows (Linux/Windows), Analyze C#, Semgrep/OSS and Assemble, was marked ready and squash-merged into `main` as `d1955ad` (`Add Dashlane CSV import adapter`). The remote feature branch was deleted and local `main` is synchronized with `origin/main`.
- This Phase 2 batch adds `VaultImportFormat.DashlaneCsv`, a bounded `DashlaneCsvImportAdapter` in the reusable registry, file routing and localized WPF/Avalonia commands. The documented `name`, `username`, `password`, `url`, `note` and `collections` fields map explicitly; `otpSecret`, item type and unsupported source columns remain protected custom fields. SQLite Format 2 and authenticated atomic import/write contracts are unchanged.
- Updated `docs/EXTERNAL_IMPORT_ADAPTERS.md`, README, CHANGELOG, parity/catalog/roadmap and `scripts/Verify-ReleaseArtifacts.ps1`. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity or impact weights.

### Verification and next steps

- Targeted external-adapter tests pass **7/7**; full Debug and Release suites pass **600/600**; shared and Legacy WPF Release builds pass with 0 warnings/errors; the UI verifier rendered **1,560 in-memory layout cases** without showing windows or sending desktop input; `git diff --check` passes. Required PR CI passed both duplicate Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 gap. The external adapter item remains partial: the headerless tab-delimited 1PW/1Password Pro profile, other documented formats and source-product/KeePass-real round trips remain open. Native accessibility, browser transport and external desktop interoperability must not be marked complete without their required evidence.

## Session update — 23 December 2026 (modern 1Password CSV mapping merged)

### Current branch and batch

- PR #169 from `codex/onepassword-csv-fields` passed both duplicate Verify workflows (Linux/Windows), Analyze C#, Semgrep/OSS and Assemble, was marked ready and squash-merged into `main` as `1209844` (`Extend modern 1Password CSV mapping`). The remote feature branch was deleted and local `main` is synchronized with `origin/main`.
- The external-import batch now maps the modern 1Password `tags` column to native entry tags. OTP, favorite/archived state and other source columns without a SQLitePass model remain protected custom fields; custom headers over 256 characters are rejected before entry materialization. SQLite Format 2 and the authenticated atomic import/write contracts are unchanged.
- The adapter guide and all required README, CHANGELOG, parity, feature-catalog, roadmap and release-test-count records were updated. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, with no complexity or impact weights.

### Verification and next steps

- Targeted external-adapter tests pass **6/6**; full Debug and Release suites pass **599/599**; shared and Legacy WPF Release builds pass with 0 warnings/errors; `git diff --check` passes. The UI verifier was not rerun because this batch changed only Core import mapping/tests/docs and did not change desktop layouts or platform hooks. Required PR CI passed both duplicate Verify workflows, Analyze C#, Semgrep/OSS and Assemble; CodeQL and release attestation were skipped as accepted checks.
- KeePass’s public import documentation confirms that the older 1PW/1Password Pro export is tab-delimited, quoted and headerless with all fields in original order. Because that order is not defined stably in the public specification, the adapter documents it as an explicit open profile rather than guessing field positions.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 gap. Keep the 1PW headerless profile, other documented import formats, external KeePass/source-product round trips, native accessibility, browser transport and real desktop interoperability explicitly open until their evidence or threat-model decisions exist.

## Session update — 23 December 2026 (external import adapters merged)

### Current branch and batch

- PR #168 from `codex/external-import-adapters` passed both duplicate Verify workflows (Linux/Windows), Analyze C#, Semgrep/OSS and Assemble, was marked ready and squash-merged into `main` as `406bf4505bdacd44578106074302ec91320d0115`. The remote feature branch was deleted and local `main` is synchronized with `origin/main`.
- This cohesive Phase 2 batch adds the public `IExternalImportAdapter` contract and `ExternalImportAdapterRegistry`, with bounded LastPass CSV and 1Password CSV adapters. `VaultImportFormat` and both desktop menus are extended additively; KeePass/KDBX/XML/SQLite Format 2 contracts are unchanged.
- Standard fields and group paths are mapped explicitly. Unknown source columns become protected custom fields, duplicate or incomplete headers are rejected before creating entries, and the existing UI confirmation plus authenticated atomic import remains the write boundary. No secrets were added to fixtures, logs or documentation.
- Added `docs/EXTERNAL_IMPORT_ADAPTERS.md`, localized WPF/Avalonia commands in all five catalogs, Core adapter tests and the required parity/catalog/roadmap/README/CHANGELOG/release-test-count updates. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, with no complexity or impact weights; the adapter item moved from missing to partial.

### Verification and next steps

- External adapter tests pass **5/5**; full Debug suite passes **598/598**; shared and Legacy WPF Release builds pass with 0 warnings/errors; Release suite passes **598/598**; the UI verifier rendered **1,560 in-memory cases** and reported no windows shown or desktop input sent; `git diff --check` passes. A deliberately parallel pair of Release builds briefly contended on shared output files; the Legacy WPF build was rerun sequentially and passed.
- Next: create a fresh `codex/` branch from synchronized `main` and select the next implementable Phase 0–3 gap. Keep external KeePass/source-product round trips, native accessibility, other documented import formats and browser transport explicitly open until their required evidence or threat-model decisions exist.

## Session update — 23 December 2026 (configurable KeePass CSV export fields merged)

### Current branch and batch

- PR #167 from `codex/csv-export-field-options` passed both duplicate Verify workflows (Linux/Windows), Analyze C#, Semgrep/OSS and Assemble, was marked ready and squash-merged into `main` as `d640351` (`Add configurable KeePass CSV export fields`). The remote feature branch was deleted and local `main` is synchronized with `origin/main`.
- This batch adds an additive `KeePassCsvExportOptions` contract with optional `Group`, `URL` and `Notes` columns. `Title`, `Username` and `Password` remain required, and omitted options preserve the legacy six-column output.
- Core/file export keeps the authenticated storage transaction, parameterized existing SQL path, private temporary file, atomic replacement, cancellation and plaintext-export warning. WPF and Avalonia show the localized options dialog only after the existing export confirmation. No SQLite Format 2 migration is needed; attachments, history and custom fields remain outside this CSV contract.
- Files touched: `SQLitePass.Core/Models/KeePassCsvExportOptions.cs`, `ImportExportService.cs`, `CsvFileExport.cs`, `VaultExport.cs`, `SQLitePass.Desktop/CsvExportOptionsWindow.axaml*`, `VaultWindow.Transfer.cs`, `SQLitePass.UI/Dialogs/CsvExportOptionsDialog.xaml*`, `MainWindow.Export.cs`, five localization catalogs, `SQLitePass.Tests/CsvFileExportTests.cs`, `AvaloniaVaultTests.cs`, `README.md`, `CHANGELOG.md`, `docs/DATA_PROTECTION.md`, the three KeePass audit/roadmap files and `scripts/Verify-ReleaseArtifacts.ps1`.

### Verification and next steps

- Targeted Core/Avalonia/export tests pass **86/86**; the full Debug suite passes **593/593**. Shared and Legacy WPF Release builds pass with 0 warnings/errors, the Release suite passes **593/593**, the UI verifier rendered **1,560 in-memory cases** without showing windows or sending desktop input, and `git diff --check` passes. The first Linux CI attempt exposed only a platform newline assertion in the new test; it was corrected with `Environment.NewLine`, and the rerun passed all required checks. The verifier is intentionally headless and does not prove that a real desktop client window is interactively usable.
- The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights. The CSV catalog item remains partial because attachments, history, custom fields and KeePass-real interoperability are not covered.
- Next: select the next implementable Phase 0–3 gap, create a fresh `codex/` branch from `main`, and keep the cohesive batch → tests/build/docs/handoff → draft PR → CI → ready → squash-merge flow. Unrelated Dependabot PRs #25, #26 and #105 remain untouched.

## Session update — 23 December 2026 (batch group-name editing merged)

### Current branch and batch

- PR #166 from `codex/batch-group-name` passed all required checks and was squash-merged into `main` as `b41b52b` (`Add batch group-name editing`). The feature branch is no longer needed; `main` is synchronized with `origin/main`.
- The merged batch adds an explicit group-name property to the WPF and Avalonia batch editor for selected non-system groups. The Core trims the value and rejects blank, control-character or over-256-unit names before the existing revision-checked atomic save; all other group properties remain unchanged unless selected. No SQLite Format 2 migration is introduced.
- Files changed are `SQLitePass.Core/Models/PwGroup.cs`, `SQLitePass.Core/Models/GroupBatchEdit.cs`, both group batch editor views/code-behind files, five localization catalogs, `SQLitePass.Tests/VaultSecurityTests.cs`, `SQLitePass.Tests/AvaloniaHistoryMaintenanceTests.cs`, `docs/GROUP_AUTOTYPE_DEFAULTS.md`, `README.md`, `CHANGELOG.md`, the three KeePass audit/roadmap files and `scripts/Verify-ReleaseArtifacts.ps1`.
- Targeted Core/Avalonia tests pass **152/152**. `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` passes **591/591**. `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` and `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` both pass with 0 warnings/errors. The Release suite passes **591/591**. The UI verifier renders **1,560 in-memory layout cases** without showing windows or sending desktop input. `git diff --check` remains the final local check before commit.
- The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights. This batch adds evidence to the partial group/batch item but does not close Phase 1 or the external KeePass/native/accessibility gates.

### Next steps

Select the next implementable Phase 0–3 gap and keep the normal cohesive batch → draft PR → CI → ready → squash-merge flow. Other group maintenance properties, KeePass-real interoperability and native/accessibility gates remain open.

## Session update — 23 December 2026 (batch custom-field protection merged)

### Current branch and batch

- PR #165 from `codex/batch-custom-field-protection` passed all required checks and was squash-merged into `main` as `6834f42` (`Add batch custom-field protection`). The feature branch is no longer needed; `main` is synchronized with `origin/main`.
- The merged batch adds an opt-in protection marker to existing matching custom fields during batch set/replace in Avalonia and WPF. The default remains backward compatible: existing markers are preserved unless explicitly requested, while new custom fields remain protected by default. The Core applies the change inside the existing revision-checked atomic save; no SQLite Format 2 migration is introduced.
- Files changed are `SQLitePass.Core/Models/EntryBatchEditPatch.cs`, both desktop batch editor views/code-behind files, five localization catalogs, `SQLitePass.Tests/EntryBatchEditTests.cs`, `SQLitePass.Tests/AvaloniaVaultTests.cs`, `docs/BATCH_ENTRY_OPERATIONS.md`, `README.md`, `CHANGELOG.md`, the three KeePass audit/roadmap files and `scripts/Verify-ReleaseArtifacts.ps1`.
- Targeted Core/Avalonia tests pass **49/49**. `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` passes **591/591**. `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` and `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` both pass with 0 warnings/errors. The Release suite passes **591/591**. The UI verifier renders **1,560 in-memory layout cases** without showing windows or sending desktop input. `git diff --check` passes.
- The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights. This batch adds evidence to the partial batch-protection item but does not close Phase 1 or the external KeePass/native/accessibility gates.

### Next steps

Select the next implementable Phase 0–3 gap and keep the normal cohesive batch → draft PR → CI → ready → squash-merge flow. Other protection policies, KeePass-real interoperability and native/accessibility gates remain open.

## Session update — 23 December 2026 (group expanded-state batch merged)

### Current branch and batch

- PR #164 from `codex/batch-group-expanded-state` passed all required checks and was squash-merged into `main` as `477e4f4` (`Add group expanded-state batch editing`). The feature branch is no longer needed; `main` is synchronized with `origin/main`.
- The merged batch extends the existing group batch editor with explicit `IsExpanded` application for selected non-system groups in Avalonia and WPF. The Core validates the property before the existing revision-checked atomic save; no SQLite Format 2 migration is introduced.
- Targeted group/Core and Avalonia dialog tests pass **2/2**; the full Debug and Release suites pass **590/590**. Shared and Legacy WPF Release builds pass with 0 warnings/errors, the UI verifier renders **1,560 in-memory cases** without showing windows or sending desktop input, and PR CI passed both duplicate Verify workflows plus Analyze C#, Semgrep and Assemble. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights.

### Next steps

Select the next implementable Phase 0–3 gap and keep the normal cohesive batch → draft PR → CI → ready → squash-merge flow. Other group maintenance properties, KeePass-real interoperability and native/accessibility gates remain open.

## Session update — 23 December 2026 (browser path Auto-Type placeholders merged)

### Current branch and batch

- PR #163 from `codex/batch-autotype-browser-paths` passed all required checks and was squash-merged into `main` as `e0720bd` (`Add KeePass browser path Auto-Type placeholders`). The feature branch is no longer needed; `main` is synchronized with `origin/main`.
- The merged batch adds KeePass `{EDGE}`, `{FIREFOX}`, `{GOOGLECHROME}`, `{INTERNETEXPLORER}`, `{OPERA}` and `{SAFARI}` to Auto-Type sequences and window filters. Resolution is local and bounded across known Windows/macOS/Linux executable paths and PATH entries; missing browsers become empty text. No shell, process launch, browser extension, URL open, credential delivery or SQLite Format 2 change is introduced.
- The targeted Auto-Type tests pass **82/82** and the full Debug and Release suites pass **590/590**. Both Release solution builds pass with 0 warnings/errors; PR CI passed both duplicate Verify workflows plus Analyze C#, Semgrep and Assemble. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights.

### Next steps

Select the next implementable Phase 0–3 gap and keep the normal cohesive batch → draft PR → CI → ready → squash-merge flow. KeePass-real interoperability, native/accessibility matrices, browser fill transport and unsafe/non-direct CMD variants remain external or deliberately open gates.

## Session update — 23 December 2026 (selected-group Auto-Type placeholders merged)

### Current branch and batch

- PR #162 from `codex/batch-autotype-group-selection` passed all required checks and was squash-merged into `main` as `fb1a5b4` (`Add selected-group Auto-Type placeholders`). The feature branch is no longer needed; `main` is synchronized with `origin/main`.
- The merged batch adds KeePass `{GROUP_SEL}`, `{GROUP_SEL_PATH}` and `{GROUP_SEL_NOTES}` to Auto-Type sequences and window filters. They reuse the already authenticated direct-group context of the selected entry; no global scan, process launch, secret access or SQLite Format 2 change is introduced.
- Core tests cover case-insensitive sequence expansion, filter validation and execution cleanup. Targeted Auto-Type tests pass **81/81**; Debug and Release suites pass **589/589**, both Release builds pass with 0 warnings/errors, PR CI passed both duplicate Verify workflows plus Analyze C#, Semgrep and Assemble, and `git diff --check` passes. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights.

### Next steps

Select the next implementable Phase 0–3 gap and keep the normal cohesive-batch → draft PR → CI → ready → squash-merge flow. KeePass-real interoperability, native/accessibility matrices and browser transport remain external/open gates.

## Session update — 23 December 2026 (KDBX export profiles merged)

### Current branch and batch

- PR #161 from `codex/batch-kdbx-export-profiles` passed all required checks and was squash-merged into `main` as `cf14c08` (`Add configurable KDBX export profiles`). The feature branch is no longer needed; `main` is synchronized with `origin/main`.
- The merged batch adds an additive `KdbxExportOptions` contract. The default remains KDBX 4.1, ChaCha20, compression and Argon2id; callers can select KDBX 3.1 with AES-KDF/Salsa20 or explicit supported KDBX 4.1 cipher/KDF settings. Unsafe KDF ranges and KDBX 3/Argon2 combinations fail before output.
- The Core forwards the optional profile through `SqliteStorageProvider.ExportKdbxAsync`, disposes generated KDF material, and preserves the existing password/key-file, staging, bounds and secret-clearing behavior. Tests cover KDBX 3.1 export/import and invalid profiles; no SQLite Format 2 migration or default UX change is involved.
- Targeted `KdbxExportTests` pass **11/11**. Debug and Release suites pass **588/588**, both Release builds pass with 0 warnings/errors, PR CI passed both duplicate Verify workflows plus Analyze C#, Semgrep and Assemble, and `git diff --check` passes. Documentation and `scripts/Verify-ReleaseArtifacts.ps1` target the expected suite count **588**, while the atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights.

### Next steps

`main` is synchronized after the squash merge. Select the next implementable Phase 0–3 gap and keep KeePass-real multi-version interoperability, native/accessibility matrices and browser transport as explicit external/open gates.

## Session update — 23 December 2026 (batch standard-field protection merged)

### Current branch and batch

- PR #160 from `codex/batch-standard-protection` passed all required checks after a rerun of one flaky Windows native Auto-Type probe and was squash-merged into `main` as `146a736` (`Add batch standard field protection`). The feature branch is no longer needed; `main` is synchronized with `origin/main`.
- The merged batch extends `EntryBatchEditPatch` and both desktop batch editors with an explicit KeePass per-entry protection bitmask for `Title`, `UserName`, `Password`, `URL` and `Notes`. Unknown bits are rejected before any selected entry changes; the marker controls KeePass KDBX/XML export metadata and does not replace SQLitePass encryption.
- WPF and Avalonia localization catalogs include the parent action and five field flags. Core tests cover set, changed-entry history and invalid-bit rejection before mutation; the Avalonia test covers the shared dialog selection. Documentation, parity/catalog evidence and `scripts/Verify-ReleaseArtifacts.ps1` now target the suite count **586** while retaining the atomic catalog count **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights.
- Verification completed: targeted Core/Avalonia filter **12/12**; Debug suite **586/586**; shared and Legacy WPF Release builds pass with 0 warnings/errors; Release suite **586/586**; UI verifier rendered **1,560** in-memory cases in `artifacts/verification/batch-standard-protection-20261223-140000`, with no windows shown or desktop input sent; `git diff --check` passes. PR CI passed both duplicate Verify workflows, including the rerun Windows native probe, plus Analyze C#, Semgrep and Assemble.
- This batch advances Phase 1 but does not close it: protection for other objects, other batch properties, native/accessibility matrices and KeePass-real round trips remain open. The browser-fill transport remains blocked pending its protocol, permission and packaging threat model. The UI verifier is intentionally headless/in-memory and does not prove that a real desktop client window is interactively usable.

### Files changed

`SQLitePass.Core/Models/EntryBatchEditPatch.cs`, WPF/Avalonia batch editor markup/code, five localization catalogs, `SQLitePass.Tests/EntryBatchEditTests.cs`, `SQLitePass.Tests/AvaloniaVaultTests.cs`, `docs/BATCH_ENTRY_OPERATIONS.md`, `README.md`, `CHANGELOG.md`, the three KeePass audit/roadmap files and `scripts/Verify-ReleaseArtifacts.ps1`.

### Next steps

`main` is synchronized after the squash merge. Select the next implementable Phase 0–3 gap; do not mark the external KeePass/native/accessibility gates complete without their required evidence. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights.

## Session update — 23 December 2026 (batch entry colors merged)

### Current branch and batch

- PR #159 from `codex/batch-entry-colors` passed all required checks, was marked ready and squash-merged into `main` as `3ac689caec02b2e354283d22b2c6ec7c67e788e1` (`Add batch entry colors`). The feature branch is no longer needed; `main` is synchronized with `origin/main`.
- The merged batch extends `EntryBatchEditPatch` and both desktop batch editors with explicit foreground/background color fields. Empty values clear a color; non-empty values must be bounded `#RRGGBB` and are rejected by the Core before any selected entry is changed. Existing history snapshots, revision-checked `SaveEntriesBatchAsync` and SQLite Format 2 compatibility remain unchanged.
- WPF and Avalonia localization catalogs include the new controls and value hints. The Core test covers setting, clearing, no partial mutation on invalid input and history behavior; the Avalonia test covers both fields in the shared dialog. Documentation, parity/catalog evidence and `scripts/Verify-ReleaseArtifacts.ps1` now use the explicit atomic catalog count **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights.
- Verification completed: targeted Core/Avalonia filter **11/11**; Debug suite **585/585**; shared Release build and Legacy WPF Release build pass with 0 warnings/errors; Release suite **585/585**; UI verifier rendered **1,560** in-memory cases in `artifacts/verification/batch-entry-colors-20261223-123000`, with no windows shown or desktop input sent; `git diff --check` passes.
- This batch advances Phase 1 but does not close it: other batch properties, native/accessibility matrices and KeePass-real round trips remain open. The browser-fill transport remains blocked pending its protocol, permission and packaging threat model. The UI verifier is intentionally headless/in-memory and does not prove that a real desktop client window is interactively usable.

### Files changed

`SQLitePass.Core/Models/EntryBatchEditPatch.cs`, WPF/Avalonia batch editor markup/code, five localization catalogs, `SQLitePass.Tests/EntryBatchEditTests.cs`, `SQLitePass.Tests/AvaloniaVaultTests.cs`, `docs/BATCH_ENTRY_OPERATIONS.md`, `README.md`, `CHANGELOG.md`, the three KeePass audit/roadmap files and `scripts/Verify-ReleaseArtifacts.ps1`.

### Next steps

`main` is synchronized after the squash merge. Select the next implementable Phase 0–3 gap; do not mark the external KeePass/native/accessibility gates complete without their required evidence. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, without complexity/impact weights.

The 23 December 2026 parity-summary review also realigned Phase 3: `{VKEY}`, `{APPACTIVATE}` and `{BEEP}` are already implemented and covered by tests; remaining work is other tokens, unsafe/non-direct `{CMD}` variants, native multi-platform gates and real KeePass interoperability. No atomic catalog item changes status for this documentation correction.

## Session update — 23 December 2026 (batch Auto-Type window associations)

### Current branch and batch

- PR #158 from `codex/batch-autotype-associations` passed all required checks, was marked ready and squash-merged into `main` as `99bcbae21df880ef9a54ccd417b0b7ede24c0418` (`Add batch Auto-Type window associations`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`.
- The merged batch extends the WPF and Avalonia batch-entry editors with an explicit replacement of the complete Auto-Type window-association list for the selected entries. It reuses `AutoTypeAssociationsDialog`, validates every filter and sequence against the selected entries before mutation, preserves order and assigns deep copies so entries do not share mutable association objects.
- `EntryBatchEditPatch` includes the association list in change detection, diff generation and history/revision-checked batch persistence. Invalid syntax is rejected before any selected entry is changed; disabled Auto-Type on an entry does not prevent editing associations because validation uses an enabled clone only for the syntax check and clears it afterward. SQLite Format 2 and KDBX/XML contracts are unchanged.
- The WPF and Avalonia surfaces pass the selected entries and existing first-entry associations into the editor; localization was added in all five supported languages. The atomic catalog count remains **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**, with no complexity or impact weights.

### Verification and next steps

- Targeted Core/Avalonia tests pass **10/10**. Debug and Release suites pass **584/584**; `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` and `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` pass with 0 warnings/errors. The UI verifier rendered **1,560** cases in `artifacts/verification/batch-autotype-associations-20261223-114609`, with `WindowsShown=false` and `DesktopInputUsed=false`; `git diff --check` passes.
- The next implementable Phase 0–3 work remains the residual batch/group metadata and the external KeePass round-trip gate; prioritize another cohesive catalog batch with automated behavior, security and interoperability evidence. Keep the browser fill transport blocked until its protocol, permission and packaging threat model is reviewed. The UI verifier remains headless/in-memory and does not prove that a real desktop client window is interactively usable.

## Session update — 23 December 2026 (batch custom-icon assignment)

### Current branch and batch

- PR #157 from `codex/batch-custom-icon` passed Windows/Linux, Analyze C#, Semgrep and assemble, was marked ready and squash-merged into `main` as `a110657ad73722679d2a7df2a612e99bd6ffecac` (`Add custom icons to batch entry editing`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`.
- The next Phase 1 batch adds `EntryBatchEditPatch.CustomIconUuid` and exposes it in both WPF and Avalonia batch-entry editors. The selected UUID comes from the authenticated custom-icon catalog; the explicit None option stores `Guid.Empty` and clears the entry reference.
- Core validation and mutation remain additive and in-memory until the existing revision-checked `SaveEntriesBatchAsync` transaction. Only changed entries receive history snapshots. SQLite Format 2, KDBX/XML contracts and secret handling are unchanged.
- Documentation now records this batch, removes the stale claim that custom icons are excluded from entry batch editing, and corrects the atomic catalog count to **48 = 15 complete + 26 partial + 6 missing + 1 out of scope**. The parity and feature-catalog tables agree.

### Verification and next steps

- Targeted `EntryBatchEditTests` pass **8/8**; the combined Core/Avalonia batch test filter passes **45/45**, including the new UI selection assertion **1/1**. Debug and Release suites pass **583/583**; shared and Legacy WPF Release builds pass with 0 warnings/errors; the UI verifier rendered **1,560** in-memory cases in `artifacts/verification/batch-custom-icon-20261223-145500` without showing a window or sending desktop input; `git diff --check` passes.
- Files changed in this batch: `SQLitePass.Core/Models/EntryBatchEditPatch.cs`, WPF/Avalonia batch editor code and markup, both desktop call sites, five localization JSON files, `SQLitePass.Tests/EntryBatchEditTests.cs`, `docs/BATCH_ENTRY_OPERATIONS.md`, `README.md`, `CHANGELOG.md`, the three audit/roadmap documents, `scripts/Verify-ReleaseArtifacts.ps1` and this handoff.
- Next concrete work remains the other implementable Phase 1 batch properties (window associations and any safe entry metadata), then the external KeePass round-trip gate for Phases 0/2. Keep the browser fill transport blocked until its protocol, permission and packaging threat model is reviewed.

## Session update — 23 December 2026 (KeePass XML standard-field protection)

### Current branch and batch

- PR #156 from `codex/xml-standard-protection` passed the required PR checks and was squash-merged into `main` as `48cb60ca91aaa37c85987825fe0e66ee39057ccf` (`Preserve KeePass XML standard field protection`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`.
- Branch `codex/xml-standard-protection` implements the next concrete Phase 2 XML boundary item: KeePass `ProtectInMemory` markers on the five standard entry fields are imported into `PwEntry.StandardFieldProtection` and exported per entry. The XML metadata `MemoryProtection` block now follows `VaultMetadata.KeePassMemoryProtection`, retaining Password-only behavior when no metadata is configured.
- The SQLitePass Format 2 schema and API contracts remain unchanged. No credentials were added to fixtures; all test values are synthetic. Invalid standard-field boolean markers are treated as XML input validation, while absent markers remain backward-compatible.
- Files changed in the code batch: `SQLitePass.Core/Services/KeePassXmlImport.cs`, `SQLitePass.Core/Services/KeePassXmlExportService.cs`, `SQLitePass.Tests/KeePassXmlExportTests.cs`, `SQLitePass.Tests/KeePassXmlImportTests.cs`. Documentation/audit files and `scripts/Verify-ReleaseArtifacts.ps1` are updated in the same batch.

### Verification and next steps

- Targeted XML tests pass **18/18**; Debug and Release suites pass **582/582**. Shared and Legacy WPF Release builds pass with 0 warnings/errors, `git diff --check` passes, and the post-merge gates were rerun sequentially on `main`.
- PR checks passed on the current head: Windows/Linux, Analyze C#, Semgrep and assemble. CodeQL is neutral only for the repository's known missing C# configuration (`/language:csharp`) and produced no changed-file alert. The next priority remains another explicit implementable catalog/parity item; real KeePass multi-version opening, native Auto-Type and accessibility remain external gates and do not justify marking the phases complete.

## Session update — 23 December 2026 (bounded XPath advanced search merged)

### Current branch and batch

- PR #155 from `codex/search-xpath` passed the required checks and was squash-merged into `main` as `23714aead10695c4703587e5ea7c4d9243e1ca65` (`Add bounded KeePass-shaped XPath search`). The remote and local feature branches were deleted and `main` is synchronized with `origin/main`.
- This batch implements the next explicit Phase 1 gap: KeePass-shaped XPath search in WPF and Avalonia, without changing SQLite Format 2 or the vault schema.
- Core changes: `EntrySearchMode.XPath`, `EntryXPathMatcher` and authenticated-page integration. Each candidate is evaluated against a bounded in-memory XML context containing the current `Entry`, direct `Group`, standard/custom strings, `Times`, tags, attachment names and history. No external resolver, `document()` access or `kp:*` extension is enabled; invalid syntax/evaluation and size limits are input validation, not integrity failures.
- XPath projections deliberately load the complete bounded search context only for this mode, then clear passwords, custom fields, attachment bytes and history before rows are retained or returned. Values are bounded to 1 MiB, history to 256 items and custom fields to 256 items; the synthetic document is limited to 8 MiB of text.
- UI changes add the XPath mode and localization in WPF/Avalonia. Tests cover standard title predicates, direct group notes, custom fields, attachment names, history count, result cleanup, invalid syntax and the read-only safety path. Documentation and audit checkpoints now mark XPath implemented while retaining the external KeePass/native/accessibility gates.

### Verification and next steps

- Targeted advanced-search/localization tests pass **18/18**; full Debug and Release suites pass **581/581**. `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` and `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` pass with 0 warnings/errors. The UI verifier rendered **1,560 synthetic in-memory layout cases** in `artifacts/verification/search-xpath-20261223-101542` before merge and `artifacts/verification/search-xpath-postmerge-20261223-102444` after merge; it opened no windows and sent no desktop input. `git diff --check` passes.
- Files touched: `SQLitePass.Core/Models/VaultEntryPage.cs`, `SQLitePass.Core/Services/EntrySearchMatcher.cs`, new `SQLitePass.Core/Services/EntryXPathMatcher.cs`, `SQLitePass.Core/Database/VaultBrowsing.cs`, both advanced-search dialogs, five localization JSON files, `SQLitePass.Tests/AdvancedEntrySearchTests.cs`, `SQLitePass.Tests/LocalizationTests.cs`, `docs/ADVANCED_SEARCH.md`, `README.md`, `CHANGELOG.md`, the three audit/roadmap documents, `scripts/Verify-ReleaseArtifacts.ps1` and this handoff.
- PR checks: Windows/Linux, Analyze C#, Semgrep and assemble passed; CodeQL is neutral only because the pre-existing C# configuration `/language:csharp` is missing, with no changed-file alert. Next implementable work remains outside this batch: external KeePass interoperability and native Auto-Type/accessibility verification are still gates; remaining browser/placeholder decisions require their separate contracts. Keep Phase 1 partial until those evidence requirements are met.

## Session update — 23 December 2026 (advanced search history/attachments merged)

### Current branch and batch

- PR #154 from `codex/search-history-attachments` passed all required checks and was squash-merged into `main` as `0c795c159cba5162410816913ca63aaa5f8a90c3` (`Extend advanced search to history and attachments`). The remote and local feature branches were deleted and `main` is synchronized with `origin/main`.
- This batch advances the remaining Phase 1 search gap: WPF/Avalonia can opt into attachment names, bounded UTF-8 attachment text and standard values from entry history.
- `EntrySearchFields` remains additive and the SQLite Format 2 schema is unchanged. Search projections include attachments/history only when selected; attachment bytes and history values are cleared before matched rows are retained or returned from the authenticated read transaction. Attachment content is limited to the first 4 MiB per attachment.
- Targeted advanced-search/localization tests pass **18/18**, the full Debug/Release suites pass **579/579**, shared and Legacy WPF Release builds pass with 0 warnings/errors, the UI verifier rendered **1,560 synthetic in-memory layout cases**, and `git diff --check` passes. PR Windows/Linux, Analyze C#, Semgrep and assemble checks passed; CodeQL is neutral only for the pre-existing missing C# configuration and reported no changed-file alert.

### Verification and next steps

1. Keep Phase 1 partial: XPath, remaining Auto-Type/accessibility gates and external KeePass/native verification remain open.
2. The next implementable batch should target the bounded XPath/search-expression contract or another explicit catalog item with automated behavior/security/interoperability evidence.
3. The UI verifier is headless/in-memory and does not prove that a real desktop client window is interactively usable; native KeePass, screen-reader/DPI and platform-specific checks remain external.

## Session update — 23 December 2026 (persistent advanced-search profiles merged)

### Current branch and batch

- PR #153 from `codex/search-profiles` was marked ready after its required checks and squash-merged into `main` as `3124cc3040639e9a896c34f716ad5e05452a63e6` (`Add persistent advanced-search profiles`). The remote and local feature branches were deleted and `main` is synchronized with `origin/main`.
- This batch closes the concrete Phase 1 residual “search profiles”: WPF and Avalonia now save, load and delete named profiles from the filter toolbar. Profiles contain search text/options, tag, expiry and sorting, and remain local application settings rather than vault/KDBX data.
- Core normalization bounds names to 64 UTF-16 units, search text to 4,096, tags to 256 and the collection to 50 profiles; names are case-insensitively deduplicated and invalid legacy settings are dropped. Regex/input validation happens before persistence, with no SQLite schema change.
- The targeted settings/search tests pass **48/48** and the full Debug/Release suites pass **578/578**. Shared and Legacy WPF Release builds pass with 0 warnings/errors, the UI verifier rendered **1,560 synthetic in-memory layout cases**, `git diff --check` passes, and PR Windows/Linux/Analyze C#/Semgrep checks passed. CodeQL is neutral only for the pre-existing missing C# configuration and reported no changed-file alert.

### Verification and next steps

1. Keep Phase 1 partial: XPath, history/attachment-content search and external accessibility remain open.
2. The next implementable batch should target another explicit catalog item with automated behavior/security/interoperability evidence; do not treat the profile feature as vault schema or KDBX parity.
3. The UI verifier is headless/in-memory and does not prove that a real desktop client window is interactively usable; native KeePass, screen-reader/DPI and platform-specific checks remain external.

## Session update — 23 December 2026 (KDBX database provenance merged)

### Current branch and batch

- PR #152 from `codex/kdbx-database-provenance` passed Verify on Windows/Linux and Semgrep, was marked ready and squash-merged into `main` as `852cddf60df6ab05ee64ff3d8e343d73be29108a` (`Preserve KDBX database provenance metadata`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`.
- KDBX `Generator`, `MasterKeyChanged` and `MasterKeyChangeRec` now travel through optional `VaultMetadata` Format 2 fields and KDBX 3/4 import/export. The KeePass `MasterKeyChangeRec=-1` sentinel is accepted and round-tripped because the real KeePass 2.62 fixture uses it; values below `-1` and generator names above 1,024 UTF-16 units are rejected before authenticated writes. No schema migration or UI change is required.
- `KdbxImportTests` and `KdbxExportTests` cover import/export round-trip and fail-closed validation. Targeted KDBX tests pass **24/24**, full Debug/Release suites pass **577/577**, shared and Legacy WPF Release builds pass with 0 warnings/errors, and `git diff --check` passes.

### Next gates

1. Keep Phase 2 partial: binary dates, other unmodeled properties, the KDBX 3 attachment-flag limitation and KeePass-real multi-version interoperability remain open. The next implementable batch should target another explicit residual property or contract with round-trip evidence.
2. CodeQL completed `neutral` again because GitHub reported the pre-existing missing C# configuration (`/language:csharp`); no alert was reported in changed files. The UI verifier remains intentionally headless/in-memory and does not provide an interactive client window.
3. `scripts/Verify-ReleaseArtifacts.ps1` remains at `ExpectedTests=577`; this batch extended existing tests without adding a test case.

## Session update — 23 December 2026 (KDBX MemoryProtection merged)

### Current branch and batch

- PR #151 from `codex/kdbx-memory-protection` passed Verify on Windows/Linux and Semgrep, was marked ready and squash-merged into `main` as `155d154f59b6426bc4f81ce7d85e45b09d9676a0` (`Preserve KDBX MemoryProtection defaults`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`. Dependabot PRs #25, #26 and #105 remain unrelated and untouched.
- The five KeePass global `MemoryProtection` defaults now travel through optional `VaultMetadata.KeePassMemoryProtection` data and KDBX 3/4 metadata. Existing Format 2 payloads remain compatible because the new metadata is nullable; unknown flag bits are rejected before authenticated writes. No schema migration or UI change is required.
- KDBX import/export tests pass **24/24**, full Debug/Release suites pass **577/577**, and the contract/parity/catalog/README/CHANGELOG documentation was updated.

### Next gates

1. Post-merge gates passed: shared and Legacy WPF Release builds completed with 0 warnings/errors, the Release suite passed **577/577**, and `git diff --check` passed.
2. Keep Phase 2 partial: binary-specific dates, other KeePass properties, KDBX 3 attachment-flag limitation and KeePass-real interoperability remain open. The next implementable batch should target another explicit residual property or contract with round-trip evidence.
3. CodeQL again completed with `neutral` because GitHub reported the pre-existing missing C# configuration (`/language:csharp`); no alert was reported in changed files. The UI verifier remains intentionally headless/in-memory and does not provide an interactive client window.

## Session update — 23 December 2026 (KDBX standard-field protection merged)

### Current branch and batch

- PR #150 from `codex/kdbx-standard-field-protection` passed Verify on Windows/Linux and Semgrep, was marked ready and squash-merged into `main` as `3508c48296d083075200ef0a6dcf41bce411da9f` (`Preserve KDBX standard field protection markers`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`. Dependabot PRs #25, #26 and #105 remain unrelated and untouched.
- KeePass `Protected` markers for `Title`, `UserName`, `Password`, `URL` and `Notes` now travel through optional `PwEntry.StandardFieldProtection` data and KDBX import/export. Existing Format 2 payloads remain compatible: when the optional value is absent, export retains the legacy password-protected default. Unknown bits are rejected as input validation; no schema migration or UI change is required, and native SQLitePass encryption remains independent.
- Focused KDBX tests pass **24/24**, full Debug/Release suites pass **577/577**, and the contract/parity/catalog/README/CHANGELOG documentation was updated.

### Next gates

1. Post-merge gates passed: shared and Legacy WPF Release builds completed with 0 warnings/errors, the Release suite passed **577/577**, and `git diff --check` passed.
2. Keep Phase 2 partial: binary-specific dates, other KeePass properties, KDBX 3 attachment-flag limitation and KeePass-real interoperability remain open. The next implementable batch should target another explicit residual property or contract with round-trip evidence.
3. CodeQL again completed with `neutral` because GitHub reported the pre-existing missing C# configuration (`/language:csharp`); no alert was reported in changed files. The UI verifier remains intentionally headless/in-memory and does not provide an interactive client window.

## Session update — 23 December 2026 (KDBX group dates merged)

### Current branch and batch

- PR #149 from `codex/kdbx-group-dates` passed Verify on Windows/Linux and Semgrep, was marked ready and squash-merged into `main` as `77a3d0cb4bd888b40a958de1c99c7f8cc9f5c8c9` (`Preserve KDBX group dates on import`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`. Dependabot PRs #25, #26 and #105 are unrelated and remain untouched.
- KDBX group `CreationTime` and `LastModificationTime` now travel through `VaultImportGroup` and are applied only when `ImportEntriesAsync` creates a new destination group. Existing destination group dates remain unchanged; no schema migration or UI change is required, and the obsolete unsupported-group-dates report increment was removed.
- Updated group import/export tests and the contract/parity/catalog/README/CHANGELOG documentation. Focused KDBX tests pass **24/24** and the full Debug/Release suites pass **577/577**.

### Next gates

1. Post-merge gates passed: shared and Legacy WPF Release builds completed with 0 warnings/errors, the Release suite passed **577/577**, and `git diff --check` passed.
2. Keep the Phase 2 residual-properties row partial: attachment-specific dates, the KDBX 3 attachment flag limitation, other KeePass properties and KeePass-real multi-version interoperability remain open. The next implementable batch should target another explicit residual property or contract with round-trip evidence.
3. CodeQL again completed with `neutral` because GitHub reported the pre-existing missing C# configuration (`/language:csharp`); no alert was reported in changed files. The UI verifier remains intentionally headless/in-memory and does not provide an interactive client window.

## Session update — 23 December 2026 (KDBX entry usage dates merged)

### Current branch and batch

- PR #148 from `codex/kdbx-entry-usage-dates` passed Verify on Windows/Linux and Semgrep, was marked ready and squash-merged into `main` as `7f6e9ce749d29f0c00579d2bcce3178e8121a171` (`feat: preserve KDBX entry usage dates`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`. Dependabot PRs #25, #26 and #105 are unrelated and remain untouched.
- Added optional `UsageCount` and `LocationChangedAt` to `PwEntry`, with non-negative validation in authenticated writes and KDBX import, plus KDBX export mapping. Existing Format 2 payloads deserialize with `0`/`null`; no schema migration or UI change is required. The obsolete unsupported usage/move-date report increment was removed.
- Updated KDBX import/export tests and the contract/parity/catalog/README/CHANGELOG documentation. Focused KDBX tests pass **24/24** and the full Debug/Release suites pass **577/577**.

### Next gates

1. Post-merge gates passed: shared and Legacy WPF Release builds completed with 0 warnings/errors, the Release suite passed **577/577**, and `git diff --check` passed before this handoff-only update.
2. Keep the Phase 2 residual-properties row partial: attachment-specific dates, the KDBX 3 attachment flag limitation and KeePass-real multi-version interoperability remain open. The next implementable batch should target another explicit residual property or contract with round-trip evidence.
3. CodeQL again completed with `neutral` because GitHub reported the pre-existing missing C# configuration (`/language:csharp`); no alert was reported in changed files. The UI verifier remains intentionally headless/in-memory and does not provide an interactive client window.

## Session update — 23 December 2026 (KDBX attachment protection flags merged)

### Current branch and batch

- PR #147 from `codex/kdbx-attachment-protection` passed Verify on Windows/Linux and Semgrep, was marked ready and squash-merged into `main` as `05621e9b55371118e2b3295fa59e992339f8cf21` (`feat: preserve KDBX attachment protection flags`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`. Dependabot PRs #25, #26 and #105 are unrelated and remain untouched.
- The Phase 2 residual-property batch preserves KDBX `EntryBinary.IsProtected` as optional `PwAttachment.IsProtected` data, removes the obsolete unsupported-flag count, and makes the KDBX binary pool distinguish equal bytes with different protection flags. Existing Format 2 payloads deserialize with `false`; no schema migration or UI change is required.
- Focused KDBX tests pass **24/24** and the full Debug/Release suites pass **577/577**. The contract matrix, parity/catalog/README/CHANGELOG and this handoff were updated; `ExpectedTests` remains 577 because the batch extended existing coverage without adding a test case.

### Next gates

1. Post-merge gates passed: shared and Legacy WPF Release builds completed with 0 warnings/errors, the Release suite passed **577/577**, and `git diff --check` passed before this handoff-only update.
2. Keep the Phase 2 residual-properties row partial: binary-specific dates, the KDBX 3 limitation and KeePass-real multi-version interoperability remain open. The next implementable batch should target another explicit residual property or contract with round-trip evidence.
3. CodeQL again completed with `neutral` because GitHub reported the pre-existing missing C# configuration (`/language:csharp`); no alert was reported in changed files. The UI verifier remains intentionally headless/in-memory and does not provide an interactive client window.

## Session update — 23 December 2026 (KDBX entry colors merged)

### Current branch and batch

- PR #146 from `codex/kdbx-entry-colors` passed Verify on Windows/Linux and Semgrep, was marked ready and squash-merged into `main` as `9ba9d6c099e554df757f10be6a2b30d3566b19c2` (`feat: preserve KeePass entry colors in KDBX`). The remote and local feature branches were deleted; `main` is synchronized with `origin/main`. Dependabot PRs #25, #26 and #105 are unrelated open dependency updates and were left untouched.
- Added optional `ForegroundColor` and `BackgroundColor` fields to `PwEntry`, with bounded `#RRGGBB` validation in authenticated writes and KDBX import/export. Existing Format 2 payloads deserialize with empty defaults; no schema migration or UI change is required. The obsolete unsupported-color report increment was removed because colors are now preserved.
- Updated KDBX import/export tests and the data-contract/parity/catalog/README/CHANGELOG/milestone documentation. Focused KDBX tests pass **24/24**; the full Debug and Release suites pass **577/577**.

### Next gates

1. Post-merge gates passed: shared and Legacy WPF Release builds completed with 0 warnings/errors, the Release suite passed **577/577**, and `git diff --check` passed before this handoff-only update.
2. Keep the KDBX residual-properties row partial: this batch covers entry colors only; other KeePass properties and real KeePass multi-version interoperability remain open. The next implementable batch should target another explicit residual property or contract with round-trip evidence, without claiming the external KeePass gate complete.
3. CodeQL again completed with `neutral` because GitHub reported the pre-existing missing C# configuration (`/language:csharp`); no alert was reported in changed files. The UI verifier remains intentionally headless/in-memory and does not provide an interactive client window.

## Session update — 23 December 2026 (additional Auto-Type environment placeholders merged)

### Current branch and batch

- PR #145 from `codex/autotype-environment-placeholders` passed Verify on Windows/Linux and Semgrep, was marked ready and squash-merged into `main` as `2682e294c6fe3db093201ebc34625a01ac54a851` (`feat: add KeePass environment Auto-Type placeholders`). The remote feature branch was deleted; local `main` is synchronized with `origin/main` before this handoff-only update. CodeQL again completed with `neutral` because GitHub reported the missing pre-existing C# configuration (`language:csharp`) and no alert in the changed files.
- Auto-Type now expands `{ENV_APPDATA}`, `{ENV_LOCALAPPDATA}`, `{ENV_PROGRAMFILES}`, `{ENV_PROGRAMFILES_X86}`, `{ENV_USERPROFILE}` and `{ENV_WINDIR}` from bounded local folder/environment context. Missing values become empty text, the existing x86 fallback remains, and no vault read or process launch is introduced.
- Added one regression test and updated `docs/AUTOTYPE_ASSOCIATIONS.md`, README, CHANGELOG, catalog/parity/milestone reports and `scripts/Verify-ReleaseArtifacts.ps1` to **576** expected tests. Existing Format 2 vaults and API/DB contracts are unchanged.

### Verification and next step

1. Pre-merge and post-merge gates passed: Debug/Release suites **576/576**, shared and Legacy WPF Release builds with 0 warnings/errors, and `git diff --check`.
2. The Phase 3 Auto-Type umbrella remains `[~]` by design: more advanced tokens, native TCATO coverage on additional desktops/Wayland and KeePass-real interoperability remain open. The next implementable batch should target another explicit token/contract or a Phase 1–2 item, with a checkbox change tied to automated evidence.
3. The UI verifier is intentionally headless/in-memory and does not provide an interactive client window. Native KeePass, screen-reader/DPI, Wayland and browser-delivery checks remain external/design-gated.

## Session update — 23 December 2026 (Phase 0 data contract matrix and KDBX 3.1 fixture)

### Current branch and batch

- PR #144 from `codex/phase0-data-contracts` passed Verify on Windows/Linux and Semgrep, was marked ready and squash-merged into `main` as `d6442555466fc9cc794d6679f4d9246b49fab8f0` (`test: document KeePass data contracts and enrich KDBX3 fixture`). The remote feature branch was deleted; local `main` is synchronized with `origin/main` before this handoff-only update. CodeQL completed with `neutral` because GitHub reported a missing pre-existing C# configuration (`language:csharp`); it reported no alert in the changed files.
- Added `docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md`, a field-by-field contract for `PwEntry`, `PwGroup` and `VaultMetadata` against KDBX, including unknown KeePass fields, bounded behavior, controlled-loss report codes and test evidence.
- Expanded the generated KDBX 3.1 fixture and its import assertions with metadata, custom icon, group notes/rules, tags, Auto-Type, attachment and history. The independent KeePass 2.62 KDBX 4.0 fixture remains conservative because KeePass is not installed in this environment; it is not being declared rich or interoperable beyond its existing evidence.
- The Phase 0 formal-matrix checkbox is now marked complete; the richer-fixture checkbox is explicitly partial, and KeePass-real round-trip remains open. No SQLite Format 2 schema or API contract changed.

### Verification and next step

1. Pre-merge and post-merge verification passed: targeted KDBX import tests **15/15**, Debug suite **575/575**, shared and legacy WPF Release builds with 0 warnings/errors, Release suite **575/575**, and `git diff --check`.
2. Phase 0 now has the formal data-contract matrix marked `[x]`; the richer-fixture row is `[~]` because KDBX 3.1/4.1 are covered but the independent KeePass 2.62 KDBX 4.0 producer fixture remains conservative. The next concrete parity task is to complete that 4.0 fixture when KeePass is available, or select another implementable open item in Phases 0–3; KeePass-real interoperability itself must remain open.
3. The UI verifier remains intentionally headless/in-memory and does not provide an interactive client window. Native KeePass, screen-reader/DPI, Wayland and browser-delivery checks remain external/design-gated.

## Session update — 23 December 2026 (external vault change detection merged)

### Current branch and batch

- PR #143 from `codex/external-vault-reload` passed Verify #768, Semgrep #332 and CodeQL #342, was marked ready and squash-merged into `main` as `710bd6d295d09ad0d10c398128a1dce40cd22246` (`feat: detect external vault changes safely`). The remote feature branch was deleted; local `main` is synchronized with `origin/main` before this handoff-only update.
- The batch adds `SqliteStorageProvider.LoadSnapshotStampAsync`, which uses the existing authenticated read transaction and therefore preserves the integrity-failure/read-only path.
- WPF and Avalonia watch the active database plus `-wal`/`-shm`, debounce file-system hints, compare the authenticated snapshot with the displayed page and offer an explicit reload. No copy of an active WAL, automatic merge or silent overwrite is introduced.
- Declining the reload leaves the current view visible; Avalonia disables write commands while the external change is pending, and both clients retain entry/group revision checks as the final write guard. Monitoring is stopped on lock/close and synthetic WPF verification remains isolated.
- Added regression evidence for an unchanged stamp, a write from a second authenticated session and a tampered payload entering the read-only integrity path. The Debug and Release suites pass **575/575**.
- Documentation updated in `README.md`, `CHANGELOG.md`, `docs/EXTERNAL_VAULT_CHANGES.md`, the KeePass catalog/parity reports, `docs/audit/FEATURE_PARITY_1.2.0.md`, five localization catalogs and `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 575`).

### Next gates and open risks

1. Post-merge gates passed on `main`: shared and legacy WPF Release builds passed with 0 warnings/errors, the Release suite passed **575/575**, the verifier rendered **1,560** synthetic cases in `artifacts/verification/external-vault-reload-postmerge-20261223`, and `git diff --check` passed before this handoff-only edit.
2. Push this documentation-only handoff update and leave `main` synchronized. The batch is only the detection/reload slice: UUID/revision merge, conflict history, multi-vault UI, backup/checkpoint protocol and remote providers remain open.
3. KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser credential delivery remain external/design-gated. The UI verifier is intentionally headless and does not provide an interactive client window.

## Session update — 23 December 2026 (implementation of Auto-Type CMD)

### Current branch and batch

- PR #142 from `codex/autotype-cmd` passed Verify #764, Semgrep #329 and CodeQL #339, was marked ready and squash-merged into `main` as `12192ab2728e458c5d36caf39aec9f41bbc0a737` (`feat: support KeePass Auto-Type CMD`). The remote and local feature branches were deleted; local `main` is synchronized with `origin/main` before this handoff-only update.
- KeePass `{CMD}` is a deferred Core step. The safe subset accepts only an absolute executable and direct `M=C`; `M=S`, `V`, documents, relative paths and unknown options are rejected.
- Local settings expose a bounded allowlist of up to 32 absolute executable paths in both Avalonia and legacy WPF. Each client asks for explicit confirmation and runs with `UseShellExecute=false`.
- `O`, `W` and `WS` are validated; captured stdout is bounded to 65,536 characters, waiting is cancellable with a 30-second timeout, and the original target is rechecked before/after command execution. Temporary command fields are cleared with Auto-Type steps.
- Tests added cover command parsing, fail-closed policy, exact allowlist matching, deferred output, missing adapter and cleanup. Targeted tests pass **4/4**; the complete Debug suite passes **574/574**.
- Documentation updated for this batch: `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, the three KeePass audit/roadmap files, `docs/audit/FEATURE_PARITY_1.2.0.md`, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 574`) and this handoff.

### Next gates and open risks

1. Post-merge gates passed: shared and legacy WPF Release builds passed with 0 warnings/errors, the Release suite passed **574/574**, the verifier rendered **1,560** cases in `artifacts/verification/autotype-cmd-postmerge-20261223`, and `git diff --check` passed before this handoff-only edit.
2. No further PR is needed for this batch. Keep `main` synchronized after pushing this documentation-only handoff update.
3. KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser credential delivery remain external/design-gated. The UI verifier is intentionally headless and does not provide an interactive client window.

## Session update — 23 December 2026 (post-merge verification for Auto-Type PASSWORD_ENC)

### Current branch and batch

- PR #141 from `codex/autotype-password-enc` passed Verify, Semgrep and CodeQL, was squash-merged into `main` as `b124b35cd26049d6473044f3bc4647666ff365f5` (`feat: support KeePass Auto-Type PASSWORD_ENC`). The remote and local feature branches were deleted; local `main` is synchronized with `origin/main`.
- The batch adds KeePass `{PASSWORD_ENC}` as a sequence-only deferred step; it does not add schema columns, change Format 2 or launch processes.
- Core defers encryption to an optional callback, keeps the DPAPI/Base64 result in the transient Auto-Type step, refreshes the input layout after materialization and clears the result in the existing `finally` path. Missing adapters are `AutoTypePasswordEncryptionException` input/runtime failures, not storage integrity failures.
- WPF and Avalonia share a UI-boundary Windows DPAPI implementation using KeePass's `A5 74 2E EC` domain-separation tag, `CurrentUser` protection and Base64 output. Non-Windows systems return unavailable; plaintext is never typed or persisted.
- Tests cover deferred adapter execution, missing-adapter fail-closed behavior, step cleanup and the platform adapter's bounded Base64 output. The targeted PASSWORD_ENC tests pass **3/3**; the complete Debug and Release suites pass **571/571**.
- Documentation updated for this batch: `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, the three KeePass audit/roadmap files, `docs/audit/FEATURE_PARITY_1.2.0.md`, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 571`) and this handoff.

### Post-merge verification

```powershell
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
# 571/571 passed
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 571/571 passed
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/autotype-password-enc-postmerge-20261223
# rendered 1,560 cases; no windows shown or desktop input sent
git diff --check
# passed before this handoff edit; rerun after it
```

The batch changes both Windows desktop Auto-Type surfaces. No real credentials are used in tests; KeePass interoperability is represented by the documented DPAPI entropy/Base64 contract and remains an external gate.

### Next task and open risks

1. Select `{CMD}` as the next cohesive process/shell policy batch; define executable allowlists, quoting, cancellation, target re-checks and automated evidence before implementation.
2. Keep KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser credential delivery as external/design-gated work.

## Session update — 23 December 2026 (post-merge verification for Auto-Type clipboard)

### Current branch and batch

- PR #140 from `codex/autotype-clipboard` passed Verify, Semgrep and CodeQL, was squash-merged into `main` as `7d1d1974033b546a7dff7943c7f9fc603255fa17` (`feat: support KeePass Auto-Type clipboard placeholders`). The remote and local feature branches were deleted; local `main` is synchronized with `origin/main`.
- The batch adds KeePass `{CLIPBOARD}` and `{CLIPBOARD-SET:/Text/}` as sequence-only deferred steps; it does not add schema columns, change Format 2 or launch processes.
- Core reads clipboard text only at execution through an optional callback, refreshes the input layout after a dynamic read for X11, writes `CLIPBOARD-SET` text without typing it, and clears both typed and clipboard-command buffers in the existing `finally` path. `CLIPBOARD-SET` parameters use the existing bounded Spr expansion and reject separator reuse, malformed forms and modifiers.
- Avalonia uses the existing `SessionClipboard` lease and configured timeout for writes plus the platform clipboard reader. Legacy WPF uses `ClipboardCoordinator` with the existing privacy formats and timed clearing. Missing adapters or unavailable clipboard fail closed as `AutoTypeClipboardException`; no clipboard text is persisted in the vault.
- Tests cover Spr-compiled writes, deferred reads, no typing of the set value, malformed separators, modifier rejection, missing adapters and step cleanup. Targeted Auto-Type tests pass **73/73**; the complete Debug suite passes **568/568** and the shared Debug build passes with zero warnings/errors.
- Documentation updated for this batch: `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, the three KeePass audit/roadmap files, `docs/audit/FEATURE_PARITY_1.2.0.md`, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 568`) and this handoff.

### Post-merge verification

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 568/568 passed
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/autotype-clipboard-postmerge-20261223
# rendered 1,560 cases; no windows shown or desktop input sent
git diff --check
# passed before this handoff edit; rerun after it
```

This batch changes both desktop clipboard surfaces, so the Release builds and headless UI verifier are required. The verifier intentionally does not prove that the real client window is interactively usable.

### Next task and open risks

1. Select the next cohesive security-gated catalog batch from `{CMD}` or `{PASSWORD_ENC}`; keep process/shell execution and Windows DPAPI compatibility as separate policy/verification tracks.
2. Before implementation, review the corresponding catalog entries and define automated evidence for the security properties and any KDBX/XML interoperability.
3. KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser credential delivery remain external/design-gated.

## Session update — 23 December 2026 (post-merge verification for Auto-Type PICKFIELD)

### Current branch and batch

- PR #139 from `codex/autotype-pickfield` was marked ready after Verify, Semgrep and CodeQL all passed, then squash-merged into `main` as `a85b85b` (`feat: support KeePass Auto-Type PICKFIELD`). The remote and local feature branches were deleted; local `main` is synchronized with `origin/main`.
- The merged batch adds KeePass `{PICKFIELD}` as a deferred, sequence-only Auto-Type step for standard and custom fields.
- Core exposes only non-secret field IDs and display names to the picker, validates the returned ID against the authenticated entry snapshot, materializes the selected value only in the temporary step and clears compiled steps in the existing `finally` path. No SQLite columns, Format 2 changes, persistence or process launch were added.
- Avalonia and legacy WPF use localized modal pickers, return only the selected ID and re-check the original window handle, title and process before typing resumes. Cancellation, malformed/modifier forms, unknown IDs and target loss stop the operation without entering the integrity-failure path.
- Tests cover standard/custom selection, the absence of values in picker options, unknown selections, target loss and sequence-only syntax. Targeted Auto-Type tests pass **71/71**; the complete Debug suite passes **566/566** and the shared Debug build passes with zero warnings/errors.
- Documentation updated for this batch: `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, the three KeePass audit/roadmap files, `docs/audit/FEATURE_PARITY_1.2.0.md`, five localization catalogs and `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 566`).

### Verification

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 566/566 passed
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/autotype-pickfield-20261223
# rendered 1,560 cases; no windows shown or desktop input sent
git diff --check
# passed before this handoff edit; rerun after it
```

The local Release gates passed on the feature commit before merge, and CI Verify passed the shared Windows/Linux jobs including Linux XWayland. The verifier is intentionally headless and does not prove that the real client window is interactively usable.

### Next task and open risks

1. Select the next cohesive security-gated batch from `{CLIPBOARD*}`, `{CMD}` and `{PASSWORD_ENC}`. Keep clipboard retention, process/shell execution and Windows DPAPI compatibility as separate policy/verification tracks; do not combine them with unrelated UI work.
2. Before implementation, review the corresponding catalog entries and define automated evidence for the security properties and any KDBX/XML interoperability.
3. KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser credential delivery remain external/design-gated.

## Session update — 23 December 2026 (Auto-Type PICKCHARS batch)

### Current branch and batch

- PR #138 from `codex/autotype-pickchars` was marked ready after all required CI checks passed and squash-merged into `main` as `938c27f` (`feat: support KeePass Auto-Type character picker`). The remote and local feature branches were deleted; local `main` is synchronized with `origin/main` and the working tree is clean before this handoff update.
- The batch adds KeePass `{PICKCHARS}` with standard/custom fields, bounded `C`/`Count`, `ID` reuse, `Hide`, `Conv=D`, `Conv-Offset` and `Conv-Fmt`. Parsing creates a deferred step descriptor so authenticated reads never open UI or wait on a dispatcher.
- `AutoTypePickCharsRequest` owns a temporary source buffer and `AutoTypePickCharsResult` owns a clearable selected buffer. Both Avalonia and legacy WPF display a modal picker, return a disposable result, and wait until the original window handle, title and process are foreground again before execution continues.
- The implementation does not add SQLite columns, change Format 2, persist picker data or launch processes. Core rejects malformed user syntax as `AutoTypeSyntaxException`; execution rejects missing adapters, invalid counts, unsupported conversion characters and excessive generated key presses.
- Core tests cover standard/custom fields, `ID` reuse, `Conv=D` offset, option validation and target loss during the picker. The solution Debug and Release test suites pass 563/563; both shared and legacy WPF Debug/Release builds pass with zero warnings. CI Verify, Semgrep and CodeQL all passed; Verify rendered the existing 1,560-case UI matrix on Windows and exercised Linux/XWayland.
- Updated `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, both parity catalogs, `docs/audit/FEATURE_PARITY_1.2.0.md`, all five localization catalogs, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 563`) and this handoff.

### Post-merge verification

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 563/563 passed
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/autotype-pickchars-20261223
# rendered 1,560 cases; no windows shown or desktop input sent
git diff --check
# passed before merge; rerun after this handoff edit
```

### Next task and open risks

1. Finish this handoff-only documentation commit and confirm `main` remains clean.
2. Next implementable catalog item is `{PICKFIELD}` only after a focused review of its field-selection contract and UI target re-check. Keep `CLIPBOARD*`, `CMD` and `PASSWORD_ENC` as separate security-gated batches: they require clipboard retention policy, process/shell policy or a Windows DPAPI compatibility contract.
3. KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser credential delivery remain external/design-gated work; do not treat the synthetic UI verifier as an interactive-client test.

## Session update — 22 December 2026 (post-merge verification for Auto-Type environment placeholders)

### Current branch and batch

- PR #135 from `codex/autotype-system-placeholders` was marked ready after all required CI checks passed and squash-merged into `main` as `778ee73` (`feat: support KeePass Auto-Type environment placeholders`). The remote feature branch was deleted; local `main` is synchronized with `origin/main` and the working tree is clean.
- The merged batch adds `{APPDIR}`, `{ENV_DIRSEP}` and `{ENV_PROGRAMFILES_X86}` to Auto-Type sequences, window filters and supported templates. Values come only from local application/platform context, with a `ProgramFiles` fallback; no vault access, clipboard access, process execution, schema change or Format 2 migration was introduced.

### Post-merge verification

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 555/555 passed
git diff --check
# passed
```

### Next task and open risks

1. Review the remaining Auto-Type placeholders/commands and select the next safe cohesive batch; interactive or side-effecting KeePass placeholders require an explicit UI/privilege design.
2. Keep KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser protocol/credential delivery as explicit external or design-gated work.

## Session update — 22 December 2026 (Auto-Type environment placeholders)

### Current branch and batch

- The next cohesive phase-3 batch is implemented on `codex/autotype-system-placeholders`, based on clean `main` at `67a1afb`. It adds `{APPDIR}`, `{ENV_DIRSEP}` and `{ENV_PROGRAMFILES_X86}` to Auto-Type sequences, window filters and supported templates; it does not add vault access, clipboard access, process execution, a schema change or a Format 2 migration.
- `AutoTypeService` resolves the application directory, platform directory separator and the local `ProgramFiles(x86)`/`ProgramFiles` environment fallback. Missing environment values produce empty text; all outputs remain within the existing expansion bound.
- Core tests cover sequence and window-filter expansion. The WPF verifier and desktop UI do not need changes because this is a deterministic Core compilation rule.
- Updated `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, both parity catalogs, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/FEATURE_PARITY_1.2.0.md`, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 555`) and this handoff.

### Next task and open risks

1. Complete local verification, open the focused PR, wait for all required CI checks, merge only when green, then select the next safe Auto-Type token/command batch.
2. Keep interactive/side-effecting placeholders, KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser protocol/credential delivery as explicit external or design-gated work.

## Session update — 22 December 2026 (post-merge verification for Auto-Type comments)

### Current branch and batch

- PR #134 from `codex/autotype-comment-placeholder` was marked ready after all required CI checks passed and squash-merged into `main` as `b8d0a37` (`feat: support KeePass Auto-Type comments`). The remote feature branch was deleted; local `main` is synchronized with `origin/main` and the working tree is clean.
- The merged batch adds deterministic KeePass `{C:Comment}` removal in sequences, window filters and supported templates. Unterminated forms are rejected as input validation; no clipboard, process execution, interactive prompt, schema change or Format 2 migration was introduced.

### Post-merge verification

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 554/554 passed
git diff --check
# passed
```

### Next task and open risks

1. Review the remaining Auto-Type placeholders/commands and select the next safe cohesive batch; interactive or side-effecting KeePass placeholders require an explicit UI/privilege design before implementation.
2. Keep KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser protocol/credential delivery as explicit external or blocked gates.

## Session update — 22 December 2026 (deterministic Auto-Type comment placeholder)

### Current branch and batch

- The next cohesive Auto-Type batch is implemented on `codex/autotype-comment-placeholder`, based on clean `main` at `56acf05`. It adds KeePass `{C:Comment}` removal in Auto-Type sequences, window filters and supported string templates; it does not add clipboard access, process execution, interactive prompts, a schema change or a Format 2 migration.
- `AutoTypeService` removes the comment before producing output and rejects an unterminated `{C:` form as input validation. The comment text is never added to an `AutoTypeStep` or a window-match result.
- Core tests cover sequence/filter removal and malformed-input rejection. The WPF verifier and desktop UI do not need changes because this is a deterministic Core compilation rule.
- Updated `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, both parity catalogs, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/FEATURE_PARITY_1.2.0.md`, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 554`) and this handoff.

### Verification so far

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj --no-restore --filter "FullyQualifiedName~AutoTypeTests" --verbosity minimal
# 59/59 passed
dotnet build SQLitePass.slnx --no-restore --verbosity minimal
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx --no-restore --verbosity minimal
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
# 554/554 passed
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 554/554 passed
git diff --check
# passed
```

### Next task and open risks

1. Review the remaining Auto-Type placeholders/commands and select the next safe cohesive batch; interactive or side-effecting KeePass placeholders require an explicit UI/privilege design before implementation.
2. Keep KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser protocol/credential delivery as explicit external or blocked gates.

## Session update — 22 December 2026 (post-merge verification for Auto-Type associations)

### Current branch and batch

- PR #133, originally implemented from `codex/autotype-window-association-validation`, was marked ready after all required checks passed and squash-merged into `main` as `80e5ea2` (`feat: validate Auto-Type window associations`). The remote feature branch was deleted; local `main` is synchronized with `origin/main` and the working tree is clean.
- The merged batch validates draft window filters and per-window Auto-Type sequences in both desktop editors, while preserving the stored association list when a candidate draft is invalid. It adds Core, Avalonia and WPF-verifier coverage without changing SQLite Format 2, the schema or browser credential delivery.
- The WPF verifier remains an in-memory/headless layout check. It rendered 1,560 synthetic cases in both Debug and Release; it does not open an interactive client window or prove native input delivery.

### Post-merge verification

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 552/552 passed
git diff --check
# passed
```

### Next task and open risks

1. Reconcile the remaining Auto-Type catalog items with the implemented parser and select the next cohesive, testable batch of tokens/commands; keep the change additive and input-validation safe.
2. Keep KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser protocol/credential delivery as explicit external or blocked gates.

## Session update — 22 December 2026 (Auto-Type window-association editing)

### Current branch and batch

- Created `codex/autotype-window-associations` from clean `main`/`origin/main` at `b2e4de3`. The batch hardens the existing dedicated window-association editor in both desktop clients; it does not add browser transport, credential delivery, a schema change or a Format 2 migration.
- Added `AutoTypeService.ValidateWindowAssociations`, which validates bounded filters and every per-window sequence from a candidate list without replacing the entry’s stored association list. WPF and Avalonia pass this validator from their entry editors before accepting the dialog result; invalid syntax remains input validation.
- Added Core regression coverage for draft-list isolation, an Avalonia headless dialog test for rejection/acceptance, and the WPF verifier dialog case across 5 languages, 3 themes and 4 scales. The verifier remains headless and does not prove real-window interaction.
- Updated `README.md`, `CHANGELOG.md`, `docs/AUTOTYPE_ASSOCIATIONS.md`, both parity catalogs, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/FEATURE_PARITY_1.2.0.md`, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 552`) and this handoff.

### Verification so far

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj --no-restore --filter "FullyQualifiedName~AutoTypeTests|FullyQualifiedName~AvaloniaVaultTests.AutoTypeAssociationDialog" --verbosity minimal
# 59/59 passed
dotnet build SQLitePass.slnx --no-restore --verbosity minimal
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx --no-restore --verbosity minimal
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
# 552/552 passed
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 552/552 passed
dotnet run --project SQLitePass.UI.Verification -c Debug --no-build --no-restore -- artifacts/verification/autotype-window-associations-ui-20261222-01
# 1,560 in-memory layout cases; no windows shown or input sent
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/autotype-window-associations-ui-20261222-02
# 1,560 in-memory layout cases; no windows shown or input sent
git diff --check
# passed
```

### Next task and open risks

1. Review the remaining Auto-Type catalog items and select the next cohesive bounded batch, likely an additional token/command or platform verification item with available automated evidence.
2. Keep KeePass-real interoperability, native screen-reader/DPI/accessibility, Wayland and browser protocol/credential delivery as explicit external or blocked gates.

## Session update — 22 December 2026 (group batch properties)

### Current branch and batch

- PR #132 from `codex/group-batch-properties` was marked ready after all required checks passed and squash-merged as `440efb9`. The feature branch was deleted; local `main` is synchronized with `origin/main` at the merge commit before this handoff-only update. The batch adds a cohesive group-property editor in both desktop clients.
- WPF and Avalonia now list non-system groups with checkboxes and apply only explicitly selected fields: standard icon index 0–68, custom-icon UUID, default Auto-Type sequence, Auto-Type rule, search rule and group notes. Existing group names, hierarchy, unselected fields and unknown values are preserved.
- Selected groups are cloned and passed through `SaveGroupsBatchAsync`, preserving authenticated transaction/revision checks. `GroupBatchEdit` validates all field bounds before producing a draft; no schema or Format 2 migration is needed.
- The WPF verifier includes the new dialog and now covers 1,500 in-memory cases; Avalonia and Core tests cover selection, explicit-field behavior, clearing inherited rules and bounds.

### Verification so far

```powershell
dotnet build SQLitePass.slnx --no-restore --verbosity minimal
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx --no-restore --verbosity minimal
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj --no-restore --filter "FullyQualifiedName~GroupBatchEdit" --verbosity minimal
# 2/2 passed
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
# 550/550 passed
dotnet run --project SQLitePass.UI.Verification -c Debug --no-build --no-restore -- artifacts/verification/group-batch-properties-ui-20261222-02
# 1,500 in-memory layout cases; no windows shown or input sent
git diff --check
# passed
```

`scripts/Verify-ReleaseArtifacts.ps1` is now `ExpectedTests = 550`. The verifier remains headless and does not prove that the real client window is interactively usable.

Post-merge verification on `440efb9` passed: both locked restores from explicit NuGet.org, shared and Legacy WPF Release builds with **0 warnings / 0 errors**, the Release suite **550/550**, and `git diff --check`.

### Next task and open risks

1. Continue with the next cohesive parity item: dedicated Auto-Type window-association editing/verification, without adding browser transport or credential delivery.
2. Keep KeePass-real interoperability, native screen-reader/DPI/accessibility and browser protocol work as explicit external or blocked gates.

## Session update — 22 December 2026 (custom-icon desktop maintenance)

### Current branch and batch

- PR #131 from `codex/custom-icon-maintenance-ui` was marked ready after all required checks passed and squash-merged as `8cd018b`. The feature branch was deleted; local `main` is synchronized with `origin/main` at the merge commit before this handoff-only update. The batch connects the existing authenticated custom-icon inventory/pruning APIs to both desktop UIs.
- WPF and Avalonia now expose a Tools-menu maintenance command. The dialog lists only unreferenced icons, supports explicit selection or UTC age pruning, requires a confirmation before deletion and refreshes the workspace after the atomic write.
- `SqliteStorageProvider.RemoveCustomIconsAsync` now requests `pre-custom-icon-maintenance-*` before the write. The Core test verifies the recovery copy is an integral SQLite database and still contains an icon from before maintenance. Existing Format 2 vaults require no migration.
- The stale XML import note and audit wording were corrected: KeePass XML 2.x custom icons are now documented as exchanged; XML 1.x remains unchanged.

Files touched in this batch: `SQLitePass.Core/Database/SqliteStorageProvider.cs`; WPF/Avalonia maintenance dialogs and menu handlers; `SQLitePass.Tests/VaultSecurityTests.cs`, `SQLitePass.Tests/AvaloniaHistoryMaintenanceTests.cs` and `SQLitePass.UI.Verification/Program.cs`; five localization JSON files; `README.md`, `CHANGELOG.md`, `docs/CUSTOM_ICONS.md`, the three audit reports, `scripts/Verify-ReleaseArtifacts.ps1` and this handoff.

### Verification

```powershell
dotnet build SQLitePass.slnx --no-restore --verbosity minimal
# passed, 0 warnings / 0 errors
dotnet build SQLitePass.LegacyWpf.slnx --no-restore --verbosity minimal
# passed, 0 warnings / 0 errors
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj --no-restore --filter "FullyQualifiedName~LocalizationTests" --verbosity minimal
# 18/18 passed
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj --no-restore --filter "FullyQualifiedName~CustomIconMaintenance" --verbosity minimal
# 1/1 passed
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
# 548/548 passed
dotnet run --project SQLitePass.UI.Verification -c Debug --no-build --no-restore -- artifacts/verification/custom-icon-maintenance-ui-20261222-01
# 1,440 in-memory layout cases; no windows shown or input sent
git diff --check
# passed
```

`scripts/Verify-ReleaseArtifacts.ps1` is now at `ExpectedTests = 548` because the Avalonia dialog has a focused headless UI test. The verifier is intentionally headless; it does not prove that the real client window is interactively usable.

Post-merge verification on `8cd018b` passed: both locked restores from explicit NuGet.org, shared and Legacy WPF Release builds with **0 warnings / 0 errors**, the Release suite **548/548**, and `git diff --check`.

### Next task and open risks

1. Continue with the next cohesive parity batch: remaining group batch properties and Auto-Type/window-association coverage. KeePass-real interoperability and native accessibility remain external/manual gates.
2. Keep browser transport, permissions, packaging and credential delivery blocked pending protocol and threat-model review.

The three older open Dependabot PRs remain outside this feature batch. PR #105 fails because SkiaSharp 4.159 is paired with the runner’s native libSkiaSharp 119; PRs #25/#26 have stale CodeQL workflow failures. They were not merged or modified.

## Session update — 22 December 2026 (KeePass XML custom-icon exchange)

### Current branch and batch

- PR #130 from `codex/keepass-xml-custom-icons` was marked ready after all required checks passed and squash-merged as `9b03458d59faa0fb477829787d1d52ef2ffc18e2`. The feature branch was deleted; local `main` is synchronized with `origin/main` at that merge commit before this handoff-only update.
- KeePass 2.x XML import/export now transfers the bounded custom-icon catalog (`UUID`, name, timestamp and Base64 image bytes) and preserves group, entry and history references. XML 1.x is intentionally unchanged.
- `VaultFileImportPlan`, both desktop XML import flows and `SqliteStorageProvider.ImportEntriesAsync` now carry custom icons through the authenticated transaction. Existing catalog items are cloned, exact UUID/data collisions are accepted, conflicting UUID reuse is rejected, references are validated against the merged catalog and temporary icon bytes are cleared.
- XML parsing enforces the existing custom-icon limits (256 items, 512 KiB per image and 8 MiB aggregate through collection validation), rejects duplicate UUIDs and malformed/oversized data, and keeps plaintext XML warnings unchanged. Export validates catalog references and clears custom-icon bytes in all export cleanup paths.
- Automated coverage includes XML round-trip catalog/reference preservation, atomic conflicting-UUID rejection, oversized image rejection and history-reference validation. No SQLite Format 2 schema or payload migration is required.

### Verification so far

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj --no-restore --filter "FullyQualifiedName~KeePassXml" --verbosity minimal
# 24/24 passed
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
# 547/547 passed
git diff --check
# passed
```

The local Release build/test gate passed: shared and Legacy WPF builds completed with 0 warnings/errors and the suite passed 547/547. PR #130 Verify, Analyze C#, Semgrep and both Linux/Windows matrix executions passed; CodeQL was neutral/skipped by the workflow and release attestation was skipped for this non-release run. The UI verifier was not required because no desktop layout, rendering contract or platform hook changed; only the existing XML import data path was wired to preserve the new fields.

### Next steps

1. Complete the post-merge locked-restore/build/test gates below and record their outcome in the final handoff commit.
2. Continue with the next open parity item: an explicitly confirmed desktop workflow for custom-icon catalog maintenance. Keep browser transport/credential delivery blocked pending protocol and threat review.

### Post-merge verification to run on `9b03458`

```powershell
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
git diff --check
```

Post-merge verification passed on `9b03458`: both locked restores completed from explicit NuGet.org, shared and Legacy WPF Release builds completed with **0 warnings / 0 errors**, the Release suite passed **547/547**, and `git diff --check` passed. No UI verifier run was added because this batch changed no desktop layout, rendering contract or platform hook. The remaining working-tree change is this handoff update only.

## Objective & Scope

Continue toward full built-in KeePass 2.x parity using `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md` as the scope and evidence ledger. Done means each in-scope capability has behavioral, security and relevant interoperability evidence or a justified exclusion. Preserve existing Format 2 vaults. SQLite remains native storage, with KDBX/XML at interchange boundaries. Continue autonomously feature by feature while the goal remains active.

For user-visible milestones update README, changelog, the feature guide and both audits. Update the release test count when it changes. Run Release gates, open a draft PR, wait for required checks, mark ready and squash-merge into main. Keep generated artifacts out of commits.

## Session update — 22 December 2026 (custom-icon catalog maintenance)

### Current branch and batch

- PR #129 from `codex/custom-icon-maintenance` was squash-merged as `17b66fe3d2dfed03f7d7fe23b525664e560de7fb`. The remote and local feature branches were deleted; the post-merge handoff commit `8640d73` is now synchronized on clean `main`/`origin/main`.
- Added `CustomIconMaintenanceReport`, reference counts and safe cleanup APIs to `SqliteStorageProvider`. Inventory and removal scan the authenticated vault transaction and project only entry identity/group identity plus `CustomIconUuid`; entry secrets, custom fields, attachments and history are not materialized for this operation.
- `RemoveUnusedCustomIconsAsync` accepts explicit UUIDs and removes only unreferenced catalog items. `PruneUnusedCustomIconsAsync` removes only unreferenced icons with a UTC `LastModificationTime` at or before the cutoff. Referenced icons, missing UUIDs, recent icons and icons without a timestamp are reported and retained.
- Cleanup re-encrypts the catalog atomically and clears decrypted icon bytes, projected entries and group notes in `finally` paths. No SQLite Format 2 schema or payload migration is required. No destructive command has been connected to WPF/Avalonia; the future UI must show the inventory and require explicit confirmation.

### Verification

```powershell
dotnet test SQLitePass.Tests\SQLitePass.Tests.csproj --no-restore --filter "FullyQualifiedName~CustomIconMaintenanceReportsReferencesAndAppliesSafeAgeAndReferenceGuards|FullyQualifiedName~CustomIconsRoundTripThroughEncryptedMetadataAndRejectOversizedCatalogItems" --verbosity minimal
dotnet build SQLitePass.slnx --no-restore --warnaserror
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
git diff --check
```

That previous batch's focused tests passed **2/2**; Debug and Release suites passed **544/544**; shared and legacy Release builds passed with **0 warnings / 0 errors**. `git diff --check` passed. The UI verifier was not rerun because that Core-only batch did not change desktop layouts or platform hooks.

PR checks were all green before merge: `Verify #708`, `Semgrep #287` and `CodeQL #297`. Post-merge gates on `17b66fe` also passed: locked restores from explicit NuGet.org for both solutions, shared and legacy Release builds with **0 warnings / 0 errors**, and the full Release suite **544/544**. No generated release artifacts were committed.

### Documentation updated

The current XML batch updates `README.md`, `CHANGELOG.md`, `docs/CUSTOM_ICONS.md`, `docs/DATA_PROTECTION.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/FEATURE_PARITY_1.2.0.md`, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests = 547`) and this handoff. The six-phase checkpoint now records XML 2.x custom-icon exchange as verified; only confirmed destructive desktop maintenance remains open in this custom-icon slice. Browser transport/permissions/credential delivery remain blocked pending protocol and threat review.

### Next steps

1. The next parity candidate is a confirmed desktop workflow for custom-icon catalog maintenance, or the related group batch metadata/Auto-Type association batch.
2. Do not expose destructive custom-icon UI controls until confirmation and recovery-copy behavior are specified.
3. Keep browser transport, temporary permissions and credential delivery blocked pending a versioned protocol and threat review.

## Current Git & Environment State

At the start of this batch, `main` and `origin/main` were clean at `a827f77` after squash-merging PR #129 and recording the post-merge evidence. The current branch is `codex/keepass-xml-custom-icons` with the XML exchange implementation, tests and documentation intentionally uncommitted until the Release gate is complete. After merge, replace this section with the merge SHA and CI/post-merge evidence. Check `git status`, `git diff`, `git diff --cached` and `git log -n 10` before the next feature.

Recent commits at inspection

```text
17b66fe feat: add safe custom icon catalog maintenance (#129)
f435b9d docs: record custom icon UI merge verification
197b1bb feat: add custom icon desktop UI (#128)
0a0b467 docs: record custom icon merge verification
fa4f878 feat: preserve custom icons across KDBX (#127)
7ed1f73 docs: record advanced batch merge verification
f355e68 feat: add vault print reports (#113)
f181dcd docs: refresh post-merge handoff (#112)
f26d16b feat: add external entry field drag and drop (#111)
864a708 docs: reconcile Auto-Type parity ledger (#110)
9dafcf9 Bump Microsoft.Win32.SystemEvents from 11.0.0 to 11.0.1 (#104)
20ff24e Bump Microsoft.Data.Sqlite from 11.0.0 to 11.0.1 (#102)
2e32297 feat: support KeePass BEEP auto-type command (#109)
e0b12f5 feat: support KeePass APPACTIVATE auto-type command (#108)
f481d86 feat: support KeePass VKEY auto-type command (#107)
8f65212 feat: support KeePass CLEARFIELD auto-type command (#106)
3ee1abc Bump Microsoft.NET.Test.Sdk from 18.12.0 to 18.13.0 (#103)
3598ec1 docs: refresh handoff after URL scheme overrides (#101)
11b47d0 docs: refresh handoff after URL reference support (#99)
ae19103 feat: resolve URL references in authenticated vault context (#98)
15ea5ef feat: add KeePass-style entry URL overrides (#97)
1e927a4 fix: preserve inherited Auto-Type syntax on export (#96)
f0c2cd6 docs: refresh handoff after Auto-Type Enter alias (#95)
c21de1f feat: support KeePass Auto-Type Enter alias (#94)
5aaa0d4 feat: support KeePass Auto-Type modifiers (#93)
c865686 docs: refresh handoff after Auto-Type delay (#92)
e51b878 feat: add KeePass Auto-Type default delay (#91)
```

Windows host used .NET SDK 10.0.404 pinned in `global.json`, PowerShell 7.6.9, Git 2.56.0.windows.3 and GitHub CLI 2.103.2. The local `vpk` tool is pinned in `.config/dotnet-tools.json`. Local builds and tests require no environment variables. CI and optional probes use names including `GITHUB_ACTIONS`, `GITHUB_EVENT_NAME`, `GITHUB_REF`, `GITHUB_SHA`, `GITHUB_OUTPUT`, `GITHUB_REPOSITORY`, `GITHUB_STEP_SUMMARY`, `RUNNER_ENVIRONMENT`, `PACKAGE_IDENTITY`, `UPDATE_SIGNING_PUBLIC_KEY`, `RELEASE_REHEARSAL`, `DISPLAY`, `DBUS_SESSION_BUS_ADDRESS`, `XDG_CURRENT_DESKTOP`, `XDG_SESSION_ID`, `APPIMAGE`, `SQLITEPASS_VERIFY_WAYLAND_CLIPBOARD`, `SQLITEPASS_VERIFY_WINDOWS_CLIPBOARD_HISTORY`, `SQLITEPASS_VERIFY_XWAYLAND_DESKTOP` and `SQLITEPASS_TRAY_PROBE_WATCHER`. Values are omitted.

## Completed Work & Key Files

- PR #100 added `SQLitePass.Core/Services/UrlSchemeOverrides.cs` to parse bounded, case-insensitive local scheme rules, including disabled rules. `EntryUrlService.cs` expands `{BASE}` components and gives entry overrides precedence. `SQLitePass.Core/Database/VaultBrowsing.cs` resolves references and group context in the authenticated snapshot.
- `AppSettingsManager.cs` and `AppSettingsStore.cs` persist rules. `SQLitePass.Desktop/SettingsWindow.axaml` and its code-behind, `SQLitePass.UI/Dialogs/SettingsDialog.xaml` and its code-behind provide validation and editing. Both desktop launch paths pass the settings and confirm the HTTP/HTTPS destination.
- `SQLitePass.Tests/EntryUrlServiceTests.cs`, `KdbxExportTests.cs` and `AvaloniaSettingsTests.cs` cover parsing, precedence, authenticated resolution, rejection and settings validation. `SQLitePass.UI.Verification/Program.cs` checks the WPF settings control.
- PRs #97–#98 added encrypted per-entry URL overrides, KDBX/XML interchange, group context and field references. PR #96 preserves inherited Auto-Type syntax on export. Documentation is in `docs/ENTRY_URL_OVERRIDES.md`, `docs/GROUP_AUTOTYPE_DEFAULTS.md`, README, changelog and both audits. `scripts/Verify-ReleaseArtifacts.ps1` expects 506 tests after the print-report contract tests.

## Architectural Decisions & Trade-offs

- Global rules are local settings and are unencrypted. Never put credentials in rules. Use entry placeholders for sensitive values. Entry overrides take precedence. Existing vaults require no migration.
- Only absolute HTTP/HTTPS destinations without embedded credentials are opened. Overrides require confirmation. Commands and browser executable placeholders remain unsupported. Avoid shell execution of arbitrary strings. Any future support needs explicit consent and safe argument handling.
- URL expansion reuses the bounded placeholder compiler. Keep reference resolution inside authenticated reads, clear temporary secrets, and treat invalid templates as input errors so a vault does not become read-only. Storage integrity failures retain their existing handling.
- Global rules are validated on save and on use. A prior settings validation placement error was corrected before the final test run.

## Verification & Test Results

The following commands passed for PR #100

```powershell
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/url-scheme-overrides-20261222-run1
git diff --check
```

Both builds had zero warnings and errors, 492/492 tests passed, and the UI verifier rendered 1,380 in-memory cases. A targeted URL/settings run passed 6/6. Windows, Linux x64, shared Avalonia assembly, CodeQL analysis and Semgrep checks passed before merge. Release attestation was skipped on non-release runs. No current failing test or stack trace remains. The line-ending warning for AGENTS.md is benign.

## Known Issues, Risks & Open Questions

Nota storica del checkpoint precedente al run CI finale: il catalogo contava **27 complete, 16 parziali, 4 mancanti e 1 fuori ambito** mentre il lease Linux era ancora in verifica. PR #263 ha poi superato entrambi i run Linux/Windows e ha chiuso la voce sessioni simultanee, portando il conteggio a **28 complete, 15 parziali, 4 mancanti e 1 fuori ambito**.

- Full parity remains incomplete. The catalog records 15 complete, 25 partial, 7 missing and one excluded item. Consult the current ledger before changing counts.
- URL command execution and browser executable placeholders remain open. Local settings are plaintext and expanded URLs may be retained by receiving applications.
- Remaining Auto-Type gaps are tracked in the parity catalog; native Wayland and additional desktop coverage remain open.
- Other gaps include synchronization, multiple vaults, browser integration, printing, additional import formats, triggers and automation APIs. External field drag-and-drop is now partial; Wayland and broader receiving-toolkit verification remain open. Review the catalog for exact scope and exclusions.

## Immediate Next Steps (Ordered)

1. Review the parity catalog for the next bounded capability after the completed Auto-Type command set and add failing tests before implementation.
2. Implement the selected capability without changing legacy literal behavior. Add platform-specific execution only where supported, clear temporary buffers, and preserve the vault integrity error boundary.
3. Test relevant KDBX/XML inheritance and round trips if syntax behavior changes. Update the feature guide, README, changelog, both audits and expected test count as needed.
4. Run both Release builds, full tests, UI verification with a unique output directory and `git diff --check`. Open a draft PR, wait for checks, squash-merge and refresh this handoff.

## Session update — 22 December 2026

### Completed in this session

- Cloned `FuryGamingASD/SQLitePass` at `main` commit `3ee1abc` and created branch `codex/autotype-clearfield`.
- Implemented KeePass `{CLEARFIELD}` in `SQLitePass.Core/Services/AutoTypeService.cs`. The bounded command reuses the existing input path as Ctrl+A followed by Backspace, keeps focus/process checks and does not change the SQLite schema or legacy literal behavior. External modifier combinations and malformed forms are rejected as input validation.
- Added execution and validation coverage in `SQLitePass.Tests/AutoTypeTests.cs`.
- Updated `docs/AUTOTYPE_ASSOCIATIONS.md`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md` and `scripts/Verify-ReleaseArtifacts.ps1` (expected suite count 494).

### Verification

The checkout had no NuGet sources configured, so the first locked restore failed with `NU1100`. No dependencies or lockfiles were changed; restore succeeded by explicitly passing `--source https://api.nuget.org/v3/index.json` for both solutions.

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~AutoTypeTests --verbosity minimal
# 49/49 passed
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 494/494 passed
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/clearfield-20261222-run1
# passed
git diff --check
# passed
```

Generated verification output remains under ignored `artifacts/`; no generated artifacts are part of the source diff. The working tree has the eight intended modified files and no unrelated changes.

### Next steps

1. Review and merge this branch through the repository’s normal draft-PR/checks/squash workflow.
2. Continue the next bounded capability only after defining its safety and platform contract.

## Session update — 22 December 2026 (VKEY)

### Completed in this session

- Created branch `codex/autotype-vkey` from merged `main` commit `8f65212` and implemented KeePass `{VKEY X [F]}` without changing the SQLite schema or legacy literal behavior.
- Added bounded decimal virtual-key parsing (`1`–`255`) with KeePass E/N/D/U flags, conflict validation, modifier-key rejection, balanced hold validation and best-effort held-key release during cancellation/target loss.
- Added Windows `SendInput` support for explicit extended/non-extended and key-down/key-up events. X11 resolves the key through the active keymap and accepts E/N as compatibility hints.
- Added parser, execution, invalid-input and cancellation cleanup coverage in `SQLitePass.Tests/AutoTypeTests.cs`.
- Updated `docs/AUTOTYPE_ASSOCIATIONS.md`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md` and `scripts/Verify-ReleaseArtifacts.ps1` (expected suite count 497).

### Verification

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~AutoTypeTests --verbosity minimal
# 52/52 passed
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 497/497 passed
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/vkey-20261222-run1
# passed; generated UI artifacts remain ignored under artifacts/
git diff --check
# passed
```

The explicit NuGet.org source workaround from the previous session was reused because the machine-level NuGet source list remains empty. No dependency, lockfile or database-schema changes were made.

### Next steps

1. Commit and open a draft PR for the VKEY implementation; wait for all required checks before marking it ready and squash-merging.
2. After merge, delete the remote feature branch, fast-forward `main`, and continue with the bounded `{APPACTIVATE ...}` capability. Keep `{BEEP ...}` open until a safe platform contract is defined.

## Session update — 22 December 2026 (APPACTIVATE)

### Completed in this session

- Created branch `codex/autotype-appactivate` from merged `main` commit `f481d86` and implemented KeePass `{APPACTIVATE WindowTitle}` without changing the SQLite schema or legacy literal behavior.
- Added bounded title parsing (non-empty, no control characters, maximum 512 UTF-16 units) and rejects modifier combinations before input.
- Added Windows-only exact, case-insensitive visible-window matching through `EnumWindows` and `SetForegroundWindow`; no process launch, shell execution or arbitrary command handling is involved. After activation, Auto-Type refreshes the verified window handle, title and process ID for subsequent input.
- Added parser, execution and validation coverage in `SQLitePass.Tests/AutoTypeTests.cs`.
- Updated `docs/AUTOTYPE_ASSOCIATIONS.md`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md` and `scripts/Verify-ReleaseArtifacts.ps1` (expected suite count 499). The official KeePass reference is [Auto-Type](https://keepass.info/help/base/autotype.html).

### Verification

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~AutoTypeTests --verbosity minimal
# 54/54 passed
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 499/499 passed
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/appactivate-20261222-run1
# passed; 1,380 in-memory cases, no windows shown or desktop input sent
git diff --check
# passed
```

The explicit NuGet.org source workaround from earlier sessions was reused because the machine-level NuGet source list remains empty. No dependency, lockfile or database-schema changes were made.

### Next steps

1. Commit and open a draft PR for the APPACTIVATE implementation; wait for all required checks before marking it ready and squash-merging.
2. After merge, delete the remote feature branch, fast-forward `main`, and continue with the bounded `{BEEP ...}` capability.

## Session update — 22 December 2026 (BEEP)

### Completed in this session

- Created branch `codex/autotype-beep` from merged `main` commit `e0b12f5` and implemented KeePass `{BEEP X Y}` without changing the SQLite schema or legacy literal behavior.
- Added bounded frequency validation (37–32,767 Hz), per-beep duration validation (0–30,000 ms) and a 30-second cumulative duration limit. Malformed or out-of-range commands are rejected before input.
- Added a Windows native `Beep` adapter; unsupported adapters reject the command through the existing platform boundary, with no process or shell execution.
- Added parser, execution and validation coverage in `SQLitePass.Tests/AutoTypeTests.cs`.
- Updated `docs/AUTOTYPE_ASSOCIATIONS.md`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md` and `scripts/Verify-ReleaseArtifacts.ps1` (expected suite count 501). The official KeePass reference is [Auto-Type](https://keepass.info/help/base/autotype.html).

### Verification

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~AutoTypeTests --verbosity minimal
# 56/56 passed
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
# 501/501 passed
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/beep-20261222-run1
# passed; 1,380 in-memory cases, no windows shown or desktop input sent
git diff --check
# passed
```

The explicit NuGet.org source workaround from earlier sessions was reused because the machine-level NuGet source list remains empty. No dependency, lockfile or database-schema changes were made.

### Next steps

1. Commit and open a draft PR for the BEEP implementation; wait for all required checks before marking it ready and squash-merging.
2. After merge, delete the remote feature branch, fast-forward `main`, and use the parity catalog to select the next bounded gap.

## Session update — 22 December 2026 (parity audit and dependency baseline)

### Completed in this session

- Resumed from merged `main` at `9dafcf9` and confirmed the local branch is `codex/autotype-alias-audit`; no runtime or database files changed.
- Merged the green Dependabot updates for Microsoft.Data.Sqlite (#102) and Microsoft.Win32.SystemEvents (#104). Explicit NuGet.org restore, both Release builds, the full suite and the UI verifier were rerun successfully after the merges: **501/501**, zero build warnings/errors and 1,380 verification cases.
- Reconciled stale audit wording: the KeePass `~` alias is already implemented, configurable, serialized and tested; `{CLEARFIELD}` is also already available. No feature count or schema change was made.
- Rechecked the remaining open Dependabot PRs #105, #28, #26 and #25. They have terminal failing checks, so they remain unmerged and are not a basis for changing the dependency baseline.

### Verification

```powershell
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/dependency-baseline-20261222-run1
git diff --check
```

All commands passed. The machine-level NuGet source list is still empty, so the explicit NuGet.org source remains required. The four failing Dependabot PRs were observed but not merged.

### Next steps

1. This historical dependency-baseline block is superseded by the merged external field drag-and-drop update below.

## Session update — 22 December 2026 (external field drag-and-drop)

### Completed in this session

- Continued from `main` commit `864a708e7a5a935307738388787236e6fd56da00` after PR #110 was squash-merged and its remote branch was deleted.
- Added `SQLitePass.UI/Services/EntryFieldDrag.cs` with a shared field-value contract. WPF and Avalonia now place title, user name, URL and notes in native external drag payloads while retaining the existing internal entry identifier used for entry-to-group moves.
- Password payloads require an explicit temporary reveal: WPF uses the revealed password-column state; Avalonia uses the selected entry preview reveal. Masked passwords are never exported as text. The receiving application may retain the plain-text payload, so the limitation is documented in `docs/EXTERNAL_FIELD_DRAG.md`.
- Added two contract tests in `SQLitePass.Tests/EntryFieldDragTests.cs`. No SQLite schema, vault payload or process-launch behavior changed. The audit now records the capability as partial pending native Wayland and broader receiving-toolkit verification.
- Updated `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_PARITY.md` and `scripts/Verify-ReleaseArtifacts.ps1` (expected suite count 503).
- The first PR CI run exposed a real interaction regression: the field-cell handler did not mark `_activeWorkspaceDrag`, so the existing entry-to-group probe could not show its inside-drop outline. The fix now preserves the internal drag state while also carrying the external text payload; local tests/builds/UI verification were rerun successfully.

### Verification

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~EntryFieldDragTests --verbosity minimal
# 2/2 passed
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
```

The two solution builds must be run sequentially because both compile the shared Windows Avalonia target and otherwise contend for its PDB. The full Release suite passed **503/503**, UI verification rendered 1,380 cases with no windows shown or desktop input sent, and `git diff --check` passed. The release-artifact verifier was not run locally because it requires CI-produced release archives, TRX and vulnerability artifacts.

### Next steps

1. Add native verification for further receiving toolkits and Wayland where available, without weakening the explicit password-reveal contract.
2. Select printing as the next missing capability; define a cross-platform print/report contract, field selection and plaintext warning before implementation.
3. Keep the four failing Dependabot PRs open for upstream/CI resolution and do not force-merge them.

## Session update — 22 December 2026 (print reports)

### Completed in this session

- Created branch `codex/printing-report` from merged `main` commit `f181dcd` after checking the four open Dependabot PRs; none had terminal green checks suitable for merge. PR #113 was then squash-merged as `f355e68` and its remote branch was deleted.
- Added `SQLitePass.Core/Models/VaultPrintReport.cs` with bounded table/detailed rendering, database/current-group/selected-entry scopes, field selection, Recycle Bin exclusion and an explicit plaintext-password consent flag. No SQLite schema, vault payload or existing export contract changed.
- Added WPF options and read-only preview dialogs with the native `PrintDialog`, and an Avalonia options/preview flow with Linux `lp` spooler support and a fixed Windows print verb. Temporary report files use private creation options and are removed in `finally`; no user-controlled executable or command line is accepted.
- Added `SQLitePass.Tests/VaultPrintReportTests.cs` for field selection, password consent, detailed output and group filtering. Updated `README.md`, `CHANGELOG.md`, `docs/PRINT_REPORTS.md`, both parity audits and `scripts/Verify-ReleaseArtifacts.ps1` to expect 506 tests. Printing remains partial until native printer and additional report-format evidence is collected.

### Verification

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~VaultPrintReportTests --verbosity minimal
# 3/3 passed
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
# 0 warnings, 0 errors
dotnet test SQLitePass.slnx -c Release --no-build --no-restore --verbosity minimal
# 506/506 passed
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/printing-20261222-run1
# passed; 1,380 in-memory cases, no windows shown or desktop input sent
git diff --check
# passed
```

The machine-level NuGet source list remains empty, so the complete locked restore still requires the explicit NuGet.org source shown in the repository guidance. The UI verifier generated only ignored artifacts. A stale testhost from an earlier failed run was terminated by PID after the build retry reported the DLL lock; no repository files were removed.

### Next steps

1. Add native printer verification and consider HTML/TXT report formats as a separate bounded follow-up.
2. Select the next missing capability from the current catalog after reviewing open PRs and keeping the print contract stable.
3. Keep Dependabot #28, #105, #25 and #26 open until their failing checks resolve; do not force-merge them.

## Session update — 22 December 2026 (keyboard focus for search)

### Completed in this session

- Resumed from clean `main` commit `97d3f9e` after confirming no open PRs. Created branch `codex/keyboard-focus-search`.
- Added window-level `Ctrl+F` handling to WPF and Avalonia unlocked vaults. The shortcut focuses the entry search box and selects its current text; it does not execute a query, change scope, read protected values or change SQLite Format 2.
- Added a headless workspace regression assertion, `docs/KEYBOARD_ACCESSIBILITY.md`, and updates to README, changelog and both parity audits. The suite count remains **509**.

### Verification

Locked restore for both solutions, both Release builds with zero warnings/errors, the focused workspace test, full suite **509/509**, UI verification **1,380** cases without shown windows or desktop input, and `git diff --check` all passed. The UI verifier output is ignored under `artifacts/verification/`.

### Next steps

1. Commit and open the draft PR for `Ctrl+F`; wait for all terminal checks, mark ready, squash-merge and delete the branch.
2. After merge, continue the accessibility/navigation matrix with a bounded item; native printer verification remains environment-dependent.

## Session update — 22 December 2026 (KeePass 1.x XML import)

### Completed in this session

- Resumed from clean `main` commit `e395cef` after checking open pull requests; no application PRs remained open and Dependabot #28 had already merged. Created branch `codex/keepass-xml1-import`.
- Added a bounded KeePass 1.x XML importer in `SQLitePass.Core/Services/KeePassXml1Import.cs`. It requires UTF-8 through the existing file pipeline, disables DTD/external entities, limits the document to 32 MiB/32 levels/100,000 entries/1 MiB per field, maps standard fields, UUIDs, group trees, dates, expiry and standard icon IDs, and clears staged secrets on failure. The SQLite vault format and KeePass 2.x XML flow are unchanged.
- Added separate KeePass XML 1.x commands, file filters, localization and import notes to WPF and Avalonia. Documented that the plaintext format cannot carry custom fields, attachments, Auto-Type or history. Updated `README.md`, `CHANGELOG.md`, `docs/KEEPASS_XML1.md`, both parity audits and the release-artifact verifier to expect 509 tests.
- Added mapping and rejection tests in `SQLitePass.Tests/KeePassXmlImportTests.cs`.

### Verification

```powershell
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~KeePassXml1Import --verbosity minimal
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/keepass-xml1-d4bf5eb10edf409ab32e7ec3a40cb85c
git diff --check
```

All commands passed: targeted tests **2/2**, full suite **509/509**, both Release builds with zero warnings/errors, UI verification **1,380** in-memory cases without showing windows or sending desktop input, and clean diff check. Localization JSON parsing also passed. The machine-level NuGet source list remains empty, so locked restore requires the explicit NuGet.org source above. Verification images are ignored artifacts.

### Next steps

1. Commit and open a draft PR for the KeePass 1.x XML importer; wait for every check, mark ready, squash-merge and delete the remote feature branch.
2. After merge, select the next bounded parity gap. The most concrete remaining items are the OTP clock-drift warning and native printer evidence; both require preserving the existing security/UX contracts.
3. Keep future dependency PRs subject to terminal green/neutral/skipped checks before merge.

## Session update — 22 December 2026 (TOTP clock warning)

### Completed in this session

- After squash-merging PR #117 (`93c7da6`), confirmed no open PRs, deleted the feature branch and reran the post-merge gates on synchronized `main`.
- Created branch `codex/totp-clock-warning` for the next bounded parity gap. Added a visible warning to the Avalonia TOTP setup and live-code dialogs explaining that codes depend on the device UTC clock and automatic synchronization. No NTP call, external service, new secret, or vault/schema contract is introduced; HOTP is unchanged.
- Added headless assertions for the warning, localized it in all five JSON language files, and updated `docs/OTP.md`, `README.md`, `CHANGELOG.md`, both parity audits and the release-artifact verifier. The existing suite count remains 509 because the change extends existing tests rather than adding a test case.

### Verification

Post-merge verification on `main` commit `93c7da6` passed locked restore for both solutions, both Release builds with zero warnings/errors, the full **509/509** suite, UI verification **1,380** cases and `git diff --check`. On `codex/totp-clock-warning`, localization JSON parsing, the 20-test OTP filter, both Release builds and the full **509/509** suite passed. PR #118 completed all terminal checks (Windows/Linux green, Semgrep green, Analyze C# green, CodeQL neutral, attestation skipped, assemble green), was squash-merged as `b564171`, and its remote/local branches were deleted. Post-merge gates on `main` `b564171` again passed both locked restores, both Release builds with zero warnings/errors, **509/509** tests, UI verification **1,380** cases and `git diff --check`.

### Next steps

1. Keep the warning explicitly informational: do not add an external time service without a separate privacy/availability decision.
2. Select native printer verification when a printer/session is available; otherwise record it as environment-dependent and continue with additional interop/accessibility gaps.
3. Keep future dependency PRs subject to terminal green/neutral/skipped checks before merge.

## Session update — 22 December 2026 (long password quality estimates)

### Completed in this session

- Resumed from clean `main` commit `c233a5c` after PR #115 was merged and confirmed that no pull requests remain open.
- Extended the KeePass 2.62 quality estimator boundary from 256 to 1,024 UTF-16 code units, matching the existing Core generator maximum. The 500 ms pattern-search budget and the unestimated behavior above the boundary are unchanged; no SQLite schema or vault payload changed.
- Added assertions for 257-unit and maximum-length values and updated `README.md`, `CHANGELOG.md`, `docs/PASSWORD_GENERATOR.md`, `docs/CRYPTOGRAPHY.md` and both parity audits. The catalog now closes the specific >256 quality-estimate gap while retaining the broader generator and KeePass-plugin exclusions.

### Verification

```powershell
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~ImportAndSettingsTests.PasswordQualityUsesKeePassEstimatedEntropyBits --verbosity minimal
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/long-password-quality-20261222-run1
git diff --check
```

All commands passed: targeted and full tests passed (the full suite remains **507/507**), both builds reported zero warnings/errors, and the UI verifier rendered 1,380 in-memory layout cases without showing windows or sending desktop input. The explicit NuGet.org source remains required because the machine-level source list is empty. Generated verification output remains ignored.

### Next steps

1. Commit and open the draft PR for the long-password quality estimate change; wait for all required checks, mark ready, squash-merge and delete the remote feature branch.
2. Continue with the next bounded parity item after reviewing the catalog; native printer evidence remains environment-dependent.
3. Keep any future dependency PRs subject to terminal green/neutral/skipped checks before merge.

## Session update — 22 December 2026 (TXT/HTML report export)

### Completed in this session

- Resumed from clean `main` / `origin/main` commit `a744699` and created branch `codex/print-report-files` after confirming the open Dependabot PRs remain unsuitable for merge.
- Extended the existing print-report contract with separate TXT and HTML file export. The export reuses database/current-group/selected-entry scopes, field selection, Recycle Bin filtering, detailed/table modes and the explicit plaintext-password consent. HTML values and labels are encoded before rendering.
- Added atomic private temporary-file export with cleanup in `finally`; the printer flow remains unchanged. WPF and Avalonia expose `File -> Export report` and choose TXT/HTML from the destination extension/filter. No SQLite schema, vault payload or existing export contract changed.
- Added an escaping/atomic-export test and updated `README.md`, `CHANGELOG.md`, `docs/PRINT_REPORTS.md`, both parity audits and `scripts/Verify-ReleaseArtifacts.ps1` (expected suite count 507).

### Verification

```powershell
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/print-report-files-20261222-run1
git diff --check
```

All commands passed: both builds reported zero warnings/errors, the full suite passed **507/507**, and the UI verifier rendered 1,380 in-memory layout cases without showing windows or sending desktop input. The machine-level NuGet source list remains empty, so the explicit NuGet.org source is still required. Generated verification output remains ignored.

### Next steps

1. Commit and open the draft PR for TXT/HTML report export; wait for all required checks, mark ready, squash-merge and delete the remote feature branch.
2. After merge, add native printer verification where hardware/session support exists and then select the next bounded gap from the current parity catalog.
3. Keep Dependabot #28, #105, #25 and #26 open until their failing checks resolve; do not force-merge them.

## Session update — 22 December 2026 (Avalonia workspace accessibility names)

### Completed in this session

- Resumed from clean `main` / `origin/main` commit `e3ce4bc` after the keyboard-focus PR was merged; the post-merge gates passed, the UI verifier rendered 1,380 in-memory cases and no pull requests were open.
- Created branch `codex/accessibility-workspace-names` and assigned localized Avalonia automation names to the workspace search box, search/filter actions and sortable entry-column headers. The search action keeps its existing scope-aware label for active entries versus the Recycle Bin.
- Added headless assertions to `SQLitePass.Tests/AvaloniaWorkspaceTests.cs`. No SQLite schema, vault payload, search grammar, secret handling or keyboard contract changed; the suite remains **509/509**.
- Updated `docs/KEYBOARD_ACCESSIBILITY.md`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_PARITY.md` and `docs/audit/KEEPASS_FEATURE_CATALOG.md`.

### Verification

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~SharedWorkspaceRestoresFolderNavigationAndEntryGestures --verbosity minimal
# passed 1/1
```

The first focused attempt exposed a missing `using Avalonia.Automation` in the test and the next attempt exposed that dynamic-resource automation names were not materialized by headless controls. The final implementation sets names through the localized initialization path and the focused test passed. Full Release gates, UI verification and `git diff --check` remain to be run before the draft PR.

### Next steps

1. Run both locked restores, sequential Release builds, the full 509-test suite, the UI verifier with a unique output directory and `git diff --check`.
2. Commit and open a draft PR for the workspace accessibility names; wait for all terminal checks, mark ready, squash-merge, delete the branch and rerun post-merge gates.
3. Keep native printer evidence environment-dependent and continue the remaining accessibility matrix only in bounded, testable increments.

## Session update — 22 December 2026 (KeePass 1.x XML export)

### Completed in this session

- Resumed from clean `main` / `origin/main` commit `145d9847` after PR #120 was merged. No pull requests were open. The native printer evidence item was checked read-only: Windows exposes PDF24, Microsoft Print to PDF and Kyocera printers, but the desktop computer-use runtime failed to initialize twice because its browser-client module is missing. No print job or desktop input was sent; this remains an environment/tool blocker, not an application failure.
- Created branch `codex/keepass-xml1-export` and added bounded plaintext KeePass 1.x XML export in `SQLitePass.Core/Services/KeePassXml1ExportService.cs`, with an atomic private temporary file, 32 MiB output cap, XML-safe input validation, group-path/UUID/date/expiry/icon mapping and Recycle Bin exclusion. The storage provider clears the loaded snapshot in `finally`.
- Added separate WPF and Avalonia menu commands, localized plaintext warnings in all five languages, an Avalonia workflow test, Core round-trip/escaping/atomicity tests, and updated `docs/KEEPASS_XML1.md`, `docs/DATA_PROTECTION.md`, the README, changelog and KeePass parity audits. No SQLite schema, vault payload or existing KeePass 2.x contract changed. KeePass 1.x-only export omits custom fields, attachments, tags, Auto-Type and history.

### Verification

```powershell
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~KeePassXml1Export --verbosity minimal
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~SharedDesktopImportsSupportedFormatsAndExportsCsvXmlAndKdbx --verbosity minimal
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/keepass-xml1-3f46ab53e8f74f338c6fb613a64494b0
git diff --check
```

All commands passed: restores completed, both Release builds reported zero warnings/errors, the targeted tests passed (2/2 and 1/1), the full suite passed **511/511**, and the UI verifier rendered 1,380 in-memory layout cases without showing windows or sending desktop input. The explicit NuGet.org source remains required because the machine-level source list is empty. Generated verification output remains ignored.

### Next steps

1. PR #121 was marked ready, all remote checks reached terminal success (Verify Linux/Windows/assemble, CodeQL and Semgrep; install/attestation steps skipped by workflow), then squash-merged as `3f8acd2`; the remote feature branch was deleted and `main` was fast-forwarded.
2. Post-merge gates passed on `main`: both locked restores, both sequential Release builds with 0 warnings/errors, full suite **511/511**, UI verifier **1,380** in-memory cases, and `git diff --check`.
3. Keep native printer evidence blocked only by the missing computer-use runtime; retry when that runtime is available, without sending unattended print jobs. Then continue with the next bounded parity item after reviewing the updated catalog; remaining KeePass 1.x limitations and broader native interoperability remain partial by design.

## Session update — 22 December 2026 (WPF workspace accessibility names)

### Completed in this session

- Resumed from clean `main` / `origin/main` after PR #121 and confirmed the remaining open PRs are unrelated Dependabot updates. Created branch `codex/wpf-workspace-accessibility`.
- Added an `AutomationProperties.Name` binding to the existing WPF `DataGridColumnHeader` implicit style. Each entry-grid header now exposes its localized visible content to automation peers, matching the already implemented Avalonia workspace contract. No vault data, SQLite schema, search grammar or keyboard behavior changed.
- Files touched: `SQLitePass.UI/MainWindow.xaml`, `SQLitePass.Tests/LocalizationTests.cs`, `docs/KEYBOARD_ACCESSIBILITY.md`, `README.md`, `CHANGELOG.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_PARITY.md`, `scripts/Verify-ReleaseArtifacts.ps1` and this handoff.
- The first UI verifier run caught a real XAML resource collision because a second implicit `DataGridColumnHeader` style had been added. The change was corrected by extending the existing style; the verifier then passed.

### Verification

```powershell
dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~WpfEntryGridColumnHeadersExposeTheirLocalizedContentToAutomation --verbosity minimal
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/wpf-accessibility-fixed-b0490194d2404f8ab156b3401e06e84e
git diff --check
```

All branch commands passed: focused test **1/1**, both locked restores, both Release builds with zero warnings/errors, full suite **512/512**, UI verifier **1,380** in-memory cases without windows or desktop input, and `git diff --check`. The explicit NuGet.org source remains required because the machine-level source list is empty.

### Next steps

1. PR #122 was committed as `11b6fc4`, marked ready after all remote checks reached terminal success (Verify Linux/Windows/assemble, CodeQL and Semgrep; optional install/upgrade/SBOM/attestation steps skipped by workflow), then squash-merged as `6f5d4011c90cb2515c4e8cb7447918a16ec4d2e2`. The remote and local feature branches were deleted and `main` was fast-forwarded.
2. Post-merge gates passed on `main`: both locked restores, both sequential Release builds with zero warnings/errors, full suite **512/512**, UI verifier **1,380** in-memory cases at `artifacts/verification/post-merge-wpf-accessibility-6f5d4011c90cb2515c4e8cb7447918a16ec4d2e2`, and `git diff --check`.
3. Keep the native printer evidence item environment-dependent because the computer-use runtime is missing; do not send unattended print jobs. Continue the accessibility matrix only where a bounded, testable code contract exists; otherwise review the next parity item, with browser integration and multi-vault synchronization still requiring broader product/security design.

## Session update — 22 December 2026 (parity phase alignment)

### Completed in this session

- Rechecked `main` / `origin/main` at `0486e253f04019b5da4612c4bb118925442205ec`; no feature PR or draft PR was waiting for CI. The only open PRs were unrelated Dependabot updates (#105, #25 and #26).
- Added an explicit six-phase checkpoint to `docs/audit/KEEPASS_PARITY.md`. It records the evidence already present on `main`, separates completed, partial and not-started phases, and names one concrete next gate per phase. It does not mark the broad parity objective complete: Fases 0–3 remain partial, Fasi 4–5 are not started and Fase 6 is an open verification gate.
- Selected the next implementation block from Fase 3: a browser-origin verification prototype kept separate from desktop Auto-Type. The threat model requires canonical-origin matching, temporary user-granted access, SQLitePass confirmation, a tab/origin re-check immediately before filling, exact native-messaging allowlisting, no local HTTP/WebSocket listener and no automatic form submission. No browser code has been implemented yet in this alignment block.

### Post-merge status

- PR #123 was marked ready after its workflows were available; `Verify`, `Semgrep` and `CodeQL` all reached terminal success. It was squash-merged as `896289c6aae64f4fda2dd7e04f2df446c192f707`; the remote feature branch was deleted and `main` was fast-forwarded.
- The next code branch must start from `896289c6aae64f4fda2dd7e04f2df446c192f707`. The phase checkpoint is now visible on `main`; the browser-origin contract remains planned work, not an implemented feature.

## Session update — 22 December 2026 (browser origin contract)

### Completed in this session

- Created branch `codex/browser-origin-contract` from post-merge `main` (`78ed462` after the handoff-only follow-up commit).
- Added `SQLitePass.Core.Services.BrowserOrigin` and `BrowserOriginAllowList`. The contract accepts only absolute HTTP(S) page URLs without embedded credentials, canonicalizes scheme/host/port, rejects ambiguous host forms, and performs exact origin matching. It does not read vault data or secrets.
- Added 14 focused tests covering canonicalization, IDN hosts, exact ports/subdomains, malformed/non-web URLs, allowlist-only origin descriptors and input length limits.
- Added `docs/BROWSER_ORIGIN_CONTRACT.md` and updated the threat model and parity checkpoint. Fase 3 is still partial: only the Core origin boundary is prototyped; no extension, permissions, native messaging, browser connection, credential injection or auto-submit exists.

### Verification

```powershell
dotnet test SQLitePass.Tests\SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~BrowserOriginTests --verbosity minimal
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/browser-origin-contract-f5c3df4
git diff --check
```

Results: focused **14/14** tests passed; both locked restores passed; both Release builds passed with zero warnings/errors; full suite **526/526** passed; UI verifier rendered **1,380** in-memory cases; `git diff --check` passed. The verifier remains headless and does not provide browser or desktop interaction evidence.

### Next steps

1. Open and review the PR for this Core-only contract; no browser integration is included in it.
2. Before any future fill operation, define a versioned extension/native-messaging protocol with an exact extension allowlist, temporary user-granted page access, explicit SQLitePass confirmation and same-tab/same-origin re-check.
3. Keep the native printer and real KeePass multi-version evidence open; do not add a local HTTP/WebSocket listener, persist browser permissions or connect this contract to Auto-Type until the broader security design is reviewed.

### Post-merge status

- PR #124 was marked ready after its workflows were available; `Verify`, `Semgrep` and `CodeQL` all reached terminal success. It was squash-merged as `a9fbfb890185ce8ae57dce6437d9aad2ccd6f89c`; the remote and local feature branches were deleted and `main` was fast-forwarded.
- The six-phase checkpoint now records Fase 3 as partial with the Core origin boundary prototyped. Browser integration, temporary permissions, exact extension/native-messaging allowlisting, confirmation and same-tab/origin re-check remain unimplemented gates.
- The UI verifier result remains intentionally limited: **1,380** in-memory layouts, no shown windows and no desktop input. It is not evidence that a real SQLitePass client window is interactively usable.

### Repository instruction update — 22 December 2026

- `AGENTS.md` was revised on `main` as commit `3924489ca7c60e6205af829fe8c545888c344e83`. The active branch now includes that revision through merge commit `2f21170`.
- The new rule requires cohesive feature batches rather than single micro-fix PRs, and requires one final documentation update per batch covering README, CHANGELOG, the relevant guide, both parity/catalog audits, `scripts/Verify-ReleaseArtifacts.ps1` test expectations and milestone evidence. PR #125 is intentionally kept as a draft until the browser authorization work and this batch documentation satisfy that rule.
- The browser authorization work is being treated as one security-boundary batch with eight independently evidenced conditions: extension identity, origin allowlist, protocol version, positive/same tab, UTC TTL, current-origin recheck, explicit confirmation and secret-free decision output. It remains a prototype boundary, not browser support.

### Verification

```powershell
git status --short --branch
git log -8 --oneline --decorate
git diff --check
```

The repository was clean and synchronized before this documentation branch. The current integrated application evidence remains: both locked restores, both Release builds with zero warnings/errors, **512/512** tests and **1,380** headless layout cases on `main`. The UI verifier does not show a real window or send desktop input.

### Next steps

1. Review and merge this audit-only alignment PR after its documentation checks pass, then create a fresh feature branch from updated `main` for the browser-origin contract.
2. Implement and test only the origin canonicalization/allowlist boundary first; do not add a local network listener or credential injection until the protocol and permission checks are explicit.
3. Keep the native printer evidence environment-dependent because the computer-use runtime is missing. Fases 4–6 remain queued behind their protocol, native-verification and independent-review prerequisites.

## Session update — 22 December 2026 (browser fill authorization contract)

### In progress on branch `codex/browser-fill-authorization-contract`

- Started from synchronized `main` commit `9452083` after the browser-origin contract merge.
- Added `SQLitePass.Core/Services/BrowserFillAuthorization.cs`: a version-1, non-secret decision policy for a future browser fill. It requires an exact browser/extension identity allowlist, allowlisted canonical origin, positive and unchanged tab id, UTC request timestamp within a bounded TTL, revalidation of the current page origin and explicit user confirmation. It returns only an authorization decision and reason; it never opens a vault or returns credential data.
- Strengthened default-struct input validation so an empty extension identity cannot enter a request or policy allowlist.
- Extended `SQLitePass.Tests/BrowserFillAuthorizationTests.cs` with 10 focused cases covering the authorized path, denial reasons, expiry/future timestamps, invalid tab/protocol, current-origin changes, unknown extension/origin and malformed identities.
- Updated `docs/BROWSER_ORIGIN_CONTRACT.md`, `docs/THREAT_MODEL.md` and `docs/audit/KEEPASS_PARITY.md` to record the new decision boundary. No extension, native-messaging transport, browser permission, listener, vault access or credential injection was added.

### Verification so far

```powershell
dotnet test SQLitePass.Tests\SQLitePass.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~BrowserFillAuthorizationTests --verbosity minimal
```

Focused result: **10/10 passed**. The first remote Verify run exposed that `DateTimeOffset.ToLocalTime()` is not a portable way to create a non-UTC test input on UTC Linux runners; the test now uses an explicit `+01:00` offset. The corrected commit needs a new remote Verify run. Full restores, Release builds, the complete test suite, the headless UI verifier and `git diff --check` were already green locally before opening the PR.

### Next steps

1. Run the complete local release gates, using a unique ignored verifier output directory.
2. Commit and open a draft PR; mark it ready only after the branch is pushed, then wait for all remote checks to reach terminal success.
3. Squash-merge, delete the feature branch, sync `main` and record post-merge gates here.
4. Keep the next browser work blocked at the design boundary: define versioned extension/native-messaging transport, temporary permissions and credential-delivery review before any connector or secret path.

### Post-merge status

- PR #125 was expanded to the required browser security-boundary batch, marked ready after all corrected checks reached terminal success (`Verify`, `Semgrep`, `CodeQL`), and squash-merged as `66c897128a30ef068d16784cd2be347b334b4f7d`. The remote and local feature branches were deleted; `main` is synchronized at that commit.
- The first Verify run failed only because a test used `DateTimeOffset.ToLocalTime()` to require a non-UTC offset; UTC Linux runners correctly returned offset zero. Commit `6c3353d` replaced that environment-dependent assertion with an explicit `+01:00` offset, and the corrected Verify run passed on Windows and Linux.
- Post-merge gates passed: both locked restores from the explicit NuGet.org source, legacy and shared Release builds with **0 warnings / 0 errors**, full Release suite **536/536**, UI verifier **1,380** in-memory cases, and `git diff --check`.
- The six-phase checkpoint remains honest: Fase 3 is partial. The Core decision boundary is implemented and tested; extension transport, temporary browser permissions, native messaging, credential resolution/delivery and real-browser interoperability remain unimplemented security gates. The verifier remains headless and is not evidence of an interactively usable desktop window.

### Next concrete batch

Review the remaining catalog gaps and select a cohesive 5–15-item subsystem batch. Do not reopen browser transport or secret delivery until its versioned protocol, exact extension permissions and credential-delivery threat review are specified. Native printer evidence remains environment-dependent because the computer-use runtime is unavailable.

## Session update — 22 December 2026 (advanced batch entry properties)

### In progress on branch `codex/batch-advanced-entry-properties`

- Started from synchronized `main` commit `86b9072` after the browser authorization batch merge.
- Extended `EntryBatchEditPatch` and `EntryBatchEdit` with URL overrides, standard KeePass icon indices 0–68, two-channel Auto-Type, KeePass modifier syntax and the `~` Enter alias. Validation runs before any selected entry is mutated; only changed entries receive history snapshots.
- Added matching explicit controls to the shared Avalonia batch editor and the legacy WPF batch dialog, including localized labels in all five JSON languages and an explicit Automation name for the icon selector.
- Added Core regression coverage for advanced values, invalid icon/URL bounds, history behavior and persistence after provider reopen. Extended the Avalonia dialog test to submit and inspect the new controls.
- No SQLite schema or Format 2 payload migration is required: the new fields already exist in the authenticated entry payload and the batch save keeps revision checks and atomicity.

### Verification

```powershell
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/batch-advanced-entry-properties-20261222
git diff --check
```

Both locked restores passed. Both Release builds completed with zero warnings and errors. The full Release suite passed **537/537**. The UI verifier rendered **1,380** in-memory layout cases and reported no shown windows or desktop input. The first complete test run caught a missing Automation name on the new icon selector; the explicit name was added and the final suite passed. `git diff --check` passed.

### Documentation updated in this batch

`README.md`, `CHANGELOG.md`, `docs/BATCH_ENTRY_OPERATIONS.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md` and `scripts/Verify-ReleaseArtifacts.ps1` now describe the batch and expect 537 tests. The UI verifier remains headless and is not evidence that a real SQLitePass window is interactively usable.

### Next steps

1. Review the diff, commit the cohesive batch, push it and open a draft PR; mark it ready only after the branch checks are available and green.
2. Wait for all required CI/analysis checks, squash-merge, delete the branch, sync `main` and repeat the Release gates post-merge.
3. Select the next cohesive catalog batch. The clearest remaining Fase 1 gap is custom icons, which needs a separate metadata/model, KDBX import/export, assignment UI and safe image rendering design. Group properties and Auto-Type associations remain open.
4. Keep browser transport, temporary permissions and credential delivery blocked until the versioned protocol and threat review are specified.

### Post-merge status

- PR #127 was marked ready after the feature batch was complete and all required checks reached terminal success (`Verify #700`, `Semgrep #281` and `CodeQL #291`). It was squash-merged as `fa4f87845ee74d86b64928cfae254a09e8e8645d`; the remote and local feature branches were deleted and `main` is synchronized at that commit.
- Post-merge gates passed: both locked restores from the explicit NuGet.org source, legacy and shared Release builds with **0 warnings / 0 errors**, full Release suite **538/538**, UI verifier **1,380** in-memory cases without showing windows or sending desktop input, and `git diff --check`.
- The six-phase checkpoint remains honest: the custom-icon preservation boundary is complete for encrypted SQLite metadata and KDBX import/export, while assignment controls, safe preview/rendering, visible workspace references and XML custom-icon exchange remain open. The UI verifier remains headless and is not evidence that a real SQLitePass desktop window is interactively usable.

### Next concrete batch

Implement the follow-up custom-icon UI gate as a cohesive batch: assignment controls in both WPF and Avalonia, safe bounded decoding/preview with a neutral fallback, visible references in the workspace, and regression coverage. Keep XML custom-icon exchange separate until its plaintext limits are specified. Group properties and Auto-Type associations remain open; browser transport, temporary permissions and credential delivery remain blocked pending the versioned protocol and threat review.

## Session update — 22 December 2026 (custom icon desktop UI)

### In progress on branch `codex/custom-icon-ui`

- Started from synchronized `main` commit `0a0b467` after the custom-icon preservation batch merge.
- Added a shared `CustomIconChoice` surface for existing catalog UUIDs. WPF and Avalonia entry editors and group dialogs/folder editors expose the selector; create, edit, template and read-only flows preserve the selected UUID without copying image bytes into the entry/group payload.
- Added `CustomIconImagePolicy` in Core. Before either toolkit decodes bytes, the policy accepts only recognized PNG/GIF/BMP/JPEG headers with positive dimensions no larger than 4096×4096 and 16 megapixels. Avalonia keeps disposable bounded bitmaps at workspace-row scope; WPF uses a 32-pixel `BitmapImage`. Invalid, corrupt or unsupported images use the existing neutral synthetic icon.
- Group tree and entry grid now show the catalog image when the preflight succeeds. Existing SQLite Format 2 vaults and the encrypted catalog contract are unchanged; XML custom-icon exchange and selective catalog maintenance remain explicitly open.

### Verification

```powershell
dotnet build SQLitePass.slnx --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx --no-restore --warnaserror
dotnet test SQLitePass.slnx --no-restore --verbosity minimal
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/custom-icon-ui-20261222
git diff --check
```

Debug and Release suites passed **543/543**. Shared and legacy Release builds completed with **0 warnings / 0 errors**. Targeted custom-icon policy/choice tests passed **5/5**; Avalonia workspace/editor checks passed; the UI verifier rendered **1,380** in-memory cases without showing windows or sending desktop input; `git diff --check` passed.

### Documentation updated in this batch

`README.md`, `CHANGELOG.md`, `docs/CUSTOM_ICONS.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/FEATURE_PARITY_1.2.0.md`, `scripts/Verify-ReleaseArtifacts.ps1` and this handoff now describe assignment, bounded preview/rendering, fallback behavior and the remaining XML/catalog-maintenance gaps. The release-artifact test expectation is **543**.

### Next steps

1. Review, commit and push this cohesive UI batch on `codex/custom-icon-ui`, then open a draft PR and mark it ready only after required checks are available and green.
2. Wait for all CI/analysis checks, squash-merge, delete the branch, synchronize `main` and repeat the Release gates post-merge.
3. Keep XML custom-icon exchange separate until plaintext size/format limits are specified; define selective catalog removal/age maintenance before exposing destructive controls.
4. Group properties and Auto-Type associations remain open. Browser transport, temporary permissions and credential delivery remain blocked pending the versioned protocol and threat review.

### Post-merge status

- PR #128 was marked ready after all required checks reached terminal success (`Verify #704`, `Semgrep #284` and `CodeQL #294`) and was squash-merged as `197b1bb2bf4bbcf3f5d73a4cb4616c7c6305b237`. The remote and local feature branches were deleted and `main` is synchronized at that commit.
- Post-merge gates passed: both locked restores from the explicit NuGet.org source, legacy and shared Release builds with **0 warnings / 0 errors**, full Release suite **543/543**, UI verifier **1,380** in-memory cases without showing windows or sending desktop input, and `git diff --check`.
- The six-phase checkpoint remains honest: custom-icon assignment and bounded workspace rendering are covered in WPF/Avalonia; XML custom-icon exchange, selective catalog maintenance, group batch metadata, Auto-Type associations and external accessibility remain open. The UI verifier remains headless and is not evidence that a real SQLitePass desktop window is interactively usable.

### Next concrete batch

Select a cohesive remaining catalog batch. The clearest custom-icon follow-up is to specify and test selective catalog removal/age maintenance before exposing destructive controls, while keeping XML custom-icon exchange separate until plaintext size/format limits are agreed. Group batch metadata and Auto-Type associations remain open. Do not reopen browser transport, temporary permissions or credential delivery until the versioned protocol and threat review are specified.

### Post-merge status

- PR #126 was marked ready after CI started and all required checks reached terminal success (`Verify` Windows/Linux, `Semgrep` and `CodeQL`). It was squash-merged as `28c81bc7f79bc772024815eb128ee584f60d5665`. The remote and local feature branches were deleted and `main` is synchronized at that commit.
- Post-merge gates on `main` passed again: both locked restores from the explicit NuGet.org source, legacy and shared Release builds with **0 warnings / 0 errors**, full Release suite **537/537**, UI verifier **1,380** in-memory cases and `git diff --check`.
- The six-phase checkpoint remains honest: Fase 1 advanced batch properties are covered, while custom icons, group batch metadata, Auto-Type associations and external accessibility remain open. The UI verifier remains headless and is not evidence that a real SQLitePass desktop window is interactively usable.

## Session update — 22 December 2026 (custom icon preservation boundary)

### In progress on branch `codex/custom-icon-preservation`

- Started from synchronized `main` commit `7ed1f73` after the advanced batch entry-properties merge.
- Added `PwCustomIcon` with bounded name/data validation, UUID references on `PwEntry` and `PwGroup`, and encrypted `VaultMetadata.CustomIconsProtected` storage. The existing SQLite Format 2 schema and encrypted group/entry payload contracts remain unchanged; old vaults read with an empty catalog.
- Added authenticated storage load/save for the catalog, explicit limits of 256 icons, 512 KiB per image and 8 MiB aggregate, duplicate/reference validation, temporary-buffer clearing and catalog re-encryption during credential rotation. `VaultSession` clears loaded icon bytes when disposed.
- KDBX import/export now preserves custom icon metadata and group/entry UUID references, rejects dangling references and transfers bounded image bytes. Import plans and staging preserve the catalog atomically with the new vault.
- Added regression coverage for encrypted metadata persistence, invalid bounds and KDBX round-trip; added localized preserved-data report text in all five languages.

### Verification

```powershell
dotnet restore SQLitePass.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build SQLitePass.slnx --no-restore --warnaserror
dotnet test SQLitePass.Tests\SQLitePass.Tests.csproj --no-restore --filter "FullyQualifiedName~KdbxImportTests|FullyQualifiedName~KdbxExportTests|FullyQualifiedName~LocalizationTests|FullyQualifiedName~VaultSecurityTests.CustomIconsRoundTripThroughEncryptedMetadataAndRejectOversizedCatalogItems" --verbosity minimal
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- artifacts/verification/custom-icons-20261222
git diff --check
```

Locked restores passed; Debug build passed with zero warnings/errors; focused tests passed **42/42**; the complete Debug suite passed **538/538**; both Release builds passed with zero warnings/errors; the complete Release suite passed **538/538**; the UI verifier rendered **1,380** in-memory cases without showing windows or sending desktop input; all localization JSON files parsed; and `git diff --check` passed. The UI verifier remains headless and is not evidence that a real SQLitePass desktop window is interactively usable.

### Documentation updated in this batch

`README.md`, `CHANGELOG.md`, `docs/CUSTOM_ICONS.md`, `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `docs/audit/FEATURE_PARITY_1.2.0.md`, `scripts/Verify-ReleaseArtifacts.ps1` and this handoff now describe the encrypted catalog, KDBX preservation, limits and the remaining UI/XML gaps. The release-artifact test expectation is **538**.

### Next steps

1. Review the diff, commit this cohesive batch, push it and open a draft PR; mark it ready only after the branch checks are available and green.
2. Wait for all required CI/analysis checks, squash-merge, delete the feature branch, sync `main` and repeat the Release gates post-merge.
3. Implement the follow-up custom-icon UI gate: assignment controls in WPF/Avalonia, safe bounded decoding/preview with a neutral fallback, and visible references in the workspace. Keep XML custom-icon exchange explicitly separate until its plaintext limits are specified.
4. Keep browser transport, temporary permissions and credential delivery blocked until the versioned protocol and threat review are specified.
# Session close — 24 December 2026 (phase 0 round-trip audit closure)

- Aggiornata la checklist: la voce fase 0 sui round-trip SQLitePass ↔ KDBX ↔ KeePass passa da `[ ]` a `[x]`, sulla base del verifier reale bidirezionale già eseguito. La voce fase 2 sulla verifica KeePass reale passa da `[ ]` a `[~]`: KeePass 2.61.1.0 è verificato, ma la matrice multi-versione non è ancora chiusa.
- Il batch è documentale/audit-only: nessun codice, schema SQLite, payload Format 2 o contratto API è cambiato. Sono stati riallineati `docs/audit/KEEPASS_PARITY.md`, `docs/audit/KEEPASS_FEATURE_CATALOG.md`, `docs/audit/KEEPASS_GAP_ROADMAP.md`, `README.md` e `CHANGELOG.md`.
- Il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi: il round-trip è un criterio della voce KDBX già parziale, non una nuova voce atomica del catalogo.
- Evidenza: `Verify-KeePassRealInterop.ps1` ha aperto un export SQLitePass con KeePass 2.61.1.0 e verificato l’import della fixture KeePass 2.62 nel Core; gruppi, campo protetto, allegato, storico, Cestino, tag, date e Auto-Type sono coperti senza output di segreti.
- Prossimo blocco: completare un’altra attività implementabile delle fasi 1–3, mantenendo aperto il gate multi-versione finché non sono disponibili ulteriori installazioni KeePass; Phase 4 resta non iniziata.
# Session close — 24 December 2026 (WPF entry-column preferences batch)

- Batch fase 1 implementato: `SQLitePass.UI/MainWindow.ViewPreferences.cs` ora carica, normalizza, salva con debounce e fa flush alla chiusura delle sei larghezze della griglia WPF per `VaultId`, allineandosi al comportamento Avalonia già presente. Le preferenze restano locali e non entrano nel vault SQLite/Format 2.
- Test aggiunto in `SQLitePass.Tests/ImportAndSettingsTests.cs` per chiavi UUID, sei pesi e rifiuto di array malformati; test mirato **1/1**, suite Debug **618/618**, build Debug shared **0 warning/0 errori** e `git diff --check` già passati. `ExpectedTests` aggiornato a **618**.
- Documentazione aggiornata: `docs/KEYBOARD_ACCESSIBILITY.md`, README, CHANGELOG, parity/catalogo/roadmap e questo handoff. Il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi; la fase 1 resta parziale solo per le matrici native/accessibilità non ancora dimostrate.
- Prossimi passi: eseguire le build Release e il verifier UI richiesti dal cambio di layout/persistenza desktop, poi aprire draft PR. Dopo il merge continuare con le attività ancora implementabili delle fasi 1–3; Phase 4 resta non iniziata.

# Post-merge handoff — 24 December 2026 (WPF entry-column preferences)

- PR #207 è stata resa ready e squash-mergiata in `main` come `bf9db34` dopo CI verde per Analyze C#, Linux, Windows, Semgrep e Assemble; CodeQL/attestazione risultano `skipping` come previsto.
- Il batch è integrato: WPF persiste le sei larghezze colonna per `VaultId` con normalizzazione, debounce e flush; la suite verificata resta **618/618** e il verifier UI ha prodotto **1.560** casi sintetici. Il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi.
- Phase 4 non è iniziata. Restano aperti nelle fasi 0–3 soltanto i residui espliciti del catalogo/checklist: gate KeePass reale multi-versione, altre proprietà/adapter modellabili, matrice nativa di accessibilità, Auto-Type nativo multipiattaforma, indicazione di clock TOTP e trasporto/packaging browser con threat model.
- Prossimo blocco: selezionare e implementare un contratto locale della fase 3 senza inventare un percorso browser o una prova nativa non disponibile; aggiornare nuovamente tutti i report solo con evidenza verificata.
# Session close — 24 December 2026 (Linux X11 global Auto-Type batch)

- Batch fase 3 implementato: Avalonia registra l’invocazione globale `Ctrl+Alt+A` su Linux X11 con `X11GlobalAutoTypeHotkey`, sessione locale non remota, thread dedicato, stato bounded, fallback quando X11 non è disponibile e cleanup deterministico. Windows mantiene il percorso `RegisterHotKey`; Wayland e desktop senza X11 non vengono dichiarati supportati.
- File applicativi: `SQLitePass.Desktop/Services/X11GlobalAutoTypeHotkey.cs`, `X11AutoTypeNative.cs`, `VaultWindow.AutoType.cs` e `SQLitePass.Tests/AutoTypeTests.cs`. Documentazione: `docs/AUTOTYPE_ASSOCIATIONS.md`, README, CHANGELOG, parity/catalogo/roadmap, `scripts/Verify-ReleaseArtifacts.ps1` (`ExpectedTests=623`) e questo handoff.
- Test mirati stato hotkey **5/5**, suite Debug **623/623**, build Debug shared senza warning/errori e `git diff --check` passati. Il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi.
- Prossimi passi: eseguire build Release shared/Legacy, verifier UI se necessario, aprire draft PR e attendere CI. Dopo il merge continuare con i residui fasi 0–3; Phase 4 resta non iniziata.

# Post-merge handoff — 24 December 2026 (Linux X11 global Auto-Type)

- PR #208 è stata resa ready e squash-mergiata in `main` come `2fca1f8` dopo CI verde per Analyze C#, Linux, Windows, Semgrep e Assemble; CodeQL/attestazione risultano `skipping` come previsto.
- Il batch è integrato: Avalonia registra global Auto-Type `Ctrl+Alt+A` su Linux X11 locale con fallback fail-closed, senza leggere segreti nel listener. Suite Debug/Release verificata **623/623**, UI verifier **1.560** casi sintetici; il conteggio atomico resta **48 = 16 complete, 25 parziali, 6 mancanti, 1 fuori ambito**, senza pesi.
- Phase 4 non è iniziata. Residui fasi 0–3: KeePass reale multi-versione, proprietà/adapter ancora modellabili, accessibilità nativa, Wayland/ulteriori desktop Auto-Type, clock drift TOTP e trasporto/packaging browser con threat model.
- Prossimo blocco: scegliere il prossimo residuo locale verificabile, aggiornare i report solo con evidenza automatizzata e mantenere separati i gate esterni non disponibili.

Nota di verifica della #251: il collector Cobertura può segnalare `0x01` nei nomi dei tipi XAML generati da Avalonia. I test terminano con successo e il formato JSON del collector produce il report. Il warning non costituisce un gate di copertura.
