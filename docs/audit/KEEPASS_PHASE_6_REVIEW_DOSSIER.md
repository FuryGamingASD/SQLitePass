# Fase 6.4 · Dossier per la revisione indipendente

## Integrazione tecnica del 2 gennaio 2027 · `12f75bf`

Dalla base #315 `c2471b6` cambiano il verifier sintetico, i controlli Windows e la documentazione. Nessuna modifica a Core, formato, UI o dipendenze del prodotto. SDK 10.0.404, restore locked, soluzione condivisa Release con avvisi trattati come errori, Debug e Release 1.192/1.192. La [matrice](KEEPASS_PHASE_6_KDBX_REPORT.md) registra 4/4 verifiche API di ricerca, 6/6 copie KDBX con reimport e 4/4 letture CSV locali. Il verifier rifiuta opzioni incomplete, ingressi storici privi dell’override e destinazioni già esistenti. I primi tentativi in CI di scrittura nello stesso processo PowerShell sono falliti durante l’apertura. Il [run riuscito](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53312138161) usa un processo .NET Framework dedicato.

La 6.4 attende mandato, revisore indipendente, perimetro e SHA concordati. Includere il nuovo workflow e la provenienza delle dipendenze di test nel materiale da esaminare. Nessuna revisione esterna è attestata da questi risultati.

## Controllo tecnico delle PR #312–#314 · 2 gennaio 2027

Candidato Windows x64 `90bb526ec52c9f2fff857a6780b875a85d58d401`. Per ciascuna PR i file del merge coincidono con quelli dell’ultimo commit sottoposto ai check. Il committente deve ancora conferire l’incarico 6.4. Questa verifica locale lascia aperto il mandato.

| PR e merge | Riscontro | CI dopo il merge |
| --- | --- | --- |
| [#312](https://github.com/FuryGamingASD/SQLitePass/pull/312) · `8085bee` | Prenotazione per gruppo aggiornata dopo un indice esplicito. Le due sorgenti Review311 corrispondono agli originali a meno dei terminatori di riga | [Verify 53233027693](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53233027693) fallito su Windows in `KdfSettingsDialogRunsLocalCalibrationBeforeApplyingParameters` per accesso da thread diverso. Linux, CodeQL e Semgrep riusciti |
| [#313](https://github.com/FuryGamingASD/SQLitePass/pull/313) · `aa7c785` | `MachinePolicyTests` entra nella collection `Avalonia headless`. La calibrazione e gli 11 casi della classe passano sul candidato | [Verify 53236027964](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53236027964), [CodeQL 53236028089](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53236028089) e [Semgrep 53236028003](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53236028003) riusciti |
| [#314](https://github.com/FuryGamingASD/SQLitePass/pull/314) · `90bb526` | `WaitNamedPipeW` distingue pipe occupata e assente. Il controllo negativo è obbligatorio per il gate | [Verify 53242110211](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53242110211), [CodeQL 53242110254](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53242110254) e [Semgrep 53242110155](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53242110155) riusciti |

**Riproduzione su una copia pulita del candidato.** SDK 10.0.404, restore locked delle due soluzioni, build Release con `--warnaserror` senza avvisi. Debug e Release **1.192/1.192** ciascuna, Node **51/51**. Per isolare gli otto test usare `dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~Review311_"`. I quattro casi batch fallivano su `6f95fd5`. Tutti e otto passano sul candidato, insieme alle quattro regressioni `MixedEntryOrder*` e alle dieci `Review306_*`. Sono inclusi nel totale ufficiale.

Il verifier WPF Release `--session-only` ha restituito tutte le dieci proprietà di `browser-lock-results.json` vere. SHA-256 `EBF5FA2F65C82BCF7629050DD9029ABF38137070D13CC19BBE8024C0DE816819`. Il rendering di 1.860 casi proviene dal run completo di #314. Le prove browser installati restano separate. I [controlli aggiuntivi KDBX](KEEPASS_PHASE_6_KDBX_REPORT.md) usano dati sintetici e non cambiano il conteggio permanente. Risultati locali in `artifacts/verification/phase6-review-90bb526`, esclusi da Git.

## Evidenze precedenti

**Osservazione precedente · 2 gennaio 2027 · base main `6c088e5`.** La decisione sul KDF nativo è risolta dal committente. Argon2id resta l’unico KDF nativo di Format 2. L’ispezione di Chrome `159.0.8154.113` ha rilevato un warning sul manifest che dichiarava sia `background.scripts` sia `service_worker` con Manifest V3. La PR #311 integrata in `6f95fd5` separa i pacchetti Chromium e Firefox. Node **51/51**, Browser .NET **86/86**, Debug/Release **1.180/1.180** e le build Release con `--warnaserror` passano. Il pacchetto nuovo non è stato caricato in un browser reale e la voce 11 resta parziale. Un tentativo di cross-publish Linux non ha trovato i runtime pack richiesti. Lo staging successivo con HOME e percorsi XDG temporanei ha verificato le directory e i manifest senza toccare il profilo reale. Il package builder Windows ha incluso entrambi i manifest nel preview locale, non pubblicato. Il primo test di staging con host sintetico ha scritto per errore un manifesto temporaneo sotto il profilo Firefox reale. La pulizia puntuale è stata respinta dall’approvazione automatica e resta in attesa, senza ulteriori tentativi.

**Lotto voce 12 · lavoro locale da `main` `5199165`.** I test mirati URL passano 15/15, il nuovo test headless Avalonia passa e le suite complete Debug/Release passano 1.180/1.180. I build delle soluzioni Release shared e Legacy WPF passano con `--warnaserror`, zero avvisi. UI Verification ha reso 1.860 casi e il gate include `url-override-results.json`, con preview sintetica esatta, conferma/annullamento, affinità cattura attiva/disattiva e pulizia. Il primo tentativo live del launcher non era stato completato: il tool UI ha mostrato la finestra WPF corretta nell’albero di accessibilità, mentre gli input non l’hanno attivata e lo screenshot era della finestra chat. Una prova successiva con fixture nuova, descritta nella sezione corrente e nella guida browser, ha osservato il prompt WPF e l’apertura del target locale esatto dopo conferma. KeePass desktop GUI resta 0/6, import CSV desktop non osservato e il mandato 6.4 non è autorizzato.

**Candidato corrente sul main · 1 gennaio 2027 · `016c672ed05ec2848e03ac45bff8dadd49ab7f9b`.** Debug e Release passano **1.180/1.180**, Browser .NET **86/86** e Node **51/51**. Il verifier WPF `--session-only` conferma lock con picker e conferma aperti, chiusura dei dialoghi, nessun frame credenziali, arresto pipe e riconnessione controllata. Chrome Windows 159 ha mostrato un fill sintetico corrente con submit count zero. Un secondo test WPF/Chrome ha mostrato l’OverrideURL assoluto, annullato senza richiesta e confermato con ricezione del path esatto dal listener loopback. Il cambio scheda live è stato annullato senza modifiche e non viene contato come rifiuto automatico. Edge e Firefox restano attestazioni utente sul candidato `3224f7f`; il tentativo Edge corrente è stato fermato davanti al profilo `Personale`. Lo smoke test isolato dello script installer Windows passa. Restano install/aggiornamento browser-managed, Linux, lifecycle live completo e round-trip KeePass GUI del campo, Avalonia live e revisione indipendente restano aperti. Il mandato 6.4 non è stato affidato, nessun materiale è stato inviato e nessuna spesa è stata sostenuta. Provenienza e limiti sono nella [guida browser](../BROWSER_FORM_FILL.md).

### Browser installati Windows · esito osservato e attestato

Il candidato WPF Release `3224f7f5d798167a34f619d7454600ab2becfb5f` ha usato una fixture SQLite sintetica locale e una pagina su `127.0.0.1`. Chrome `159.0.8154.113` è stato osservato dopo la conferma finale con username e password nei campi e `Submit attempts: 0`. Edge `159.0.4402.78` è attestato dall’utente con entrambi i campi compilati e submit count zero. Firefox `162.0.2` è attestato dall’utente come fill riuscito; il contatore non è stato registrato e il runtime non ha prodotto uno screenshot indipendente. La tabella di provenienza, gli eseguibili e gli hash sono nella [guida browser](../BROWSER_FORM_FILL.md).

Il tentativo Chrome include attestazioni dell’utente per annullamento, diniego dopo lock e fill dopo riconnessione, ma non una cattura indipendente di ciascuno stato. L’isolation del profilo Chrome non è stata dimostrata; un profilo Edge con nome temporaneo è stato usato, mentre il risultato Firefox resta solo attestato. Tutti i test hanno caricato l’estensione unpacked e usato host staged. Non coprono installazione/upgrade tramite installer, Linux, cambio live di scheda o finestra, chiusura, redirect, URL/revisione modificati, né l’intera matrice di lock/reconnect. L’ordinaria azione “Apri URL” non prova il percorso di conferma `OverrideURL`.

**Aggiornamento candidato · [PR #304](https://github.com/FuryGamingASD/SQLitePass/pull/304), codice `0d939bf` · 1 gennaio 2027.** La prova dell’utente sul vault sintetico ha mostrato che il primo tentativo non chiudeva il login e il successivo segnalava il vault già aperto. `WpfLoginLeaseVerification` riproduce la causa prima del fix, con autenticazione e trasferimento della lease riusciti mentre la chiusura veniva annullata. Dopo il fix il test conferma `DialogResult`, chiusura, lease trasferita e rifiuto duplicato. Node passa 51/51, Browser .NET 86/86, il test project Debug/Release 1.156/1.156 e UI Verification rende 1.860 casi. I build delle soluzioni aggregate e `dotnet test SQLitePass.slnx` falliscono localmente sul target Windows di `SQLitePass.Desktop`, dove `WindowsBase` v4 e v10 confliggono e `VaultWindow.Transfer.cs` manca di un riferimento `PresentationFramework` v10. I build Release mirati di `SQLitePass.UI` e UI Verification passano senza warning. La voce browser 11 resta parziale e il mandato 6.4 resta in attesa.

**Chiarimento URL live · 1 gennaio 2027.** Dopo la correzione della fixture da `/login` a `/login/`, l’utente ha chiarito che l’azione “Apri URL” è andata direttamente all’URL memorizzato, senza un dialogo. Il test non ha stabilito che fosse impostato un `OverrideURL`. Il codice richiede conferma per la destinazione risolta quando `EntryUrlResolution.IsOverride` è vero, mentre l’URL ordinario viene aperto direttamente. In quel test la conferma dell’override non era stata osservata e la voce 12 resta parziale. Un successivo test WPF/Chrome sul main 016c672 ha mostrato il prompt, annullato senza richiesta e confermato il path esatto al ricevitore sintetico, come documentato nella guida browser. La voce resta parziale per il round-trip KeePass GUI del campo e la sessione Avalonia live.

**In attesa di mandato · 31 dicembre 2026.** La base integrata verificata resta [`a46d96dd870f5dced4a0de7daad2cdf885a8760a`](https://github.com/FuryGamingASD/SQLitePass/commit/a46d96dd870f5dced4a0de7daad2cdf885a8760a), PR [#299](https://github.com/FuryGamingASD/SQLitePass/pull/299). Il lotto WPF della PR [#301](https://github.com/FuryGamingASD/SQLitePass/pull/301) è integrato in [`24ff7d18ee4da1e43ac051a7996953fab91d86d3`](https://github.com/FuryGamingASD/SQLitePass/commit/24ff7d18ee4da1e43ac051a7996953fab91d86d3). Debug/Release passano 1.156/1.156, Browser .NET 86/86, Node 51/51 e UI Verification 1.860; la CI post-merge [Verify 53053690442](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53053690442), [CodeQL 53053690517](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53053690517) e [Semgrep 53053690426](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53053690426) è verde. I risultati locali e la prova Chrome aggiornata sono riportati sotto. Il mandato 6.4 resta da autorizzare. Nessun revisore incaricato, materiale inviato a terzi o spesa sostenuta.

## Scopo e perimetro proposto

Valutare i confini di sicurezza e affidabilità tra storage Format 2, transazioni e recovery, import/export KDBX, autorizzazioni e isolamento delle estensioni, trigger, CLI e confini browser. Il [modello di minaccia](../THREAT_MODEL.md) definisce asset, avversari e limiti dichiarati. Questo dossier è un indice di materiale per una revisione futura e non equivale a una revisione indipendente.

## Baseline e prove già disponibili

| Area | SHA/PR e rapporto | Evidenza archiviata |
| --- | --- | --- |
| Matrice Windows/Linux 6.1 | PR #279, `2c97e93`, [rapporto piattaforme](KEEPASS_PHASE_6_PLATFORM_MATRIX.md) | Verify Windows/Linux [52707223533](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707223533) e [52707228719](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707228719). Accessibilità nativa, session lock e altri limiti sono distinti |
| Storage 6.2 | PR #280, `d343944`, [rapporto storage](KEEPASS_PHASE_6_STORAGE_REPORT.md) | Verify [52718624776](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52718624776), Windows/Linux/Assemble, 1.126 test Release per sistema. Copie, WAL, interruzione, autenticazione e recovery |
| Interoperabilità KDBX 6.3 | PR #281, `2ab11ea`, [rapporto KDBX](KEEPASS_PHASE_6_KDBX_REPORT.md) | Import Core e KeePassLib 2.61.1.0/2.62.0.0, export e reimport profili 3.1/4.0/4.1, test 1.130/1.130. GUI KeePass resta non verificata |
| Correzione attachment WPF | PR #290, `583fee1`, [lifecycle verifier](../KDBX_INTEROPERABILITY.md) | Regressione riprodotta prima del fix. WPF salva, chiude e riapre il vault, Avalonia prova selezione/rimozione e KDBX 3.1 conserva il marker nel reimport. Verify su main [52858486806](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52858486806) verde |
| Diagnostica recovery Windows | PR #291, `cb36dcc`, [rapporto storage](KEEPASS_PHASE_6_STORAGE_REVIEW.md) | Diagnostica estesa SQLite e handle DB/WAL/SHM, marker atomici, nessun retry. Dieci cicli Release post-fix 30/30 e run mirato 3/3, dopo dieci cicli pre-fix 30/30; suite Debug/Release 1.147/1.147. Verify post-merge [52863382574](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52863382574) verde. Causa dell’Error 10 ancora aperta |
| Auto-Type peer Windows | PR #292, `0b7feb5`, [rapporto Auto-Type](KEEPASS_PHASE_6_AUTOTYPE_REVIEW.md) | Marker atomico dopo finestra attiva e focus effettivo, attesa per HWND/PID/titolo e assert su set/paste/clear/ripristino. I due Verify PR e Verify post-merge [52867599568](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52867599568) sono verdi. Il gate locale continua a richiedere desktop GitHub-hosted isolato |
| Automatizzazioni Fase 5 | PR #277, `f3b4c37`, [revisione Fase 5](KEEPASS_PHASE_5_REVIEW.md) | Quattro regressioni indipendenti e correzioni passate. La copertura del rapporto è limitata ai casi elencati lì |
| Browser diretto e riconciliazione 6.5 | PR #293, #296, #299, #301, #304, #308 e #309, [inventario](KEEPASS_PHASE_6_PARTIALS_INVENTORY.md) | La verifica indipendente su scheda attiva passa 8/8. Il candidato `3224f7f` ha prova Chrome osservata e attestazioni utente Edge/Firefox in Windows. Sul main `016c672`, Chrome ha fill sintetico osservato con submit count zero e il verifier WPF lock/reconnect passa. Restano install/upgrade, Linux, lifecycle live completo e prove con attestazione osservabile nei browser. |
| Coverlet dopo #296 | `e195739`, `scripts/Invoke-CoreTests.ps1` | Run `artifacts/verification/phase6-coverage-post296-20261231-01`: Release **1.155/1.155**, una JSON valida, 22.810/31.382 linee (72,7%) e 14.339/24.256 branch raggiungibili (59,1%). Nessun filtro, esclusione o gate percentuale |
| Limiti di parità | [catalogo](KEEPASS_FEATURE_CATALOG.md), [parità](KEEPASS_PARITY.md), [roadmap](KEEPASS_GAP_ROADMAP.md) | 39 complete, 8 parziali, 0 mancanti e 1 fuori ambito. La voce 11 include ora l’implementazione WPF. Le verifiche esterne restano esplicite; nessuna promozione deriva dalla sola CI |

## Ripetizione delle prove su `6c5d31e` · 31 dicembre 2026

Le PR [#290](https://github.com/FuryGamingASD/SQLitePass/pull/290), [#291](https://github.com/FuryGamingASD/SQLitePass/pull/291), [#292](https://github.com/FuryGamingASD/SQLitePass/pull/292), [#293](https://github.com/FuryGamingASD/SQLitePass/pull/293) e [#294](https://github.com/FuryGamingASD/SQLitePass/pull/294) sono integrate. Per ogni PR, i file del commit integrato coincidono con quelli dell’ultimo commit del branch. Per ciascuna, 11 controlli riusciti prima del passaggio a ready, riepilogo CodeQL neutro e due attestazioni di release escluse. Verify, CodeQL e Semgrep sono riusciti su main dopo ogni merge.

| Prova | Risultato osservato |
| --- | --- |
| Allegati WPF | Ripetuto due volte il programma sintetico che riproduceva il difetto su `51a20ec`. I casi con protezione appena attivata, preesistente o allegato deselezionato mantengono `IsProtected=true` dopo la chiusura e alla riapertura. Il verifier permanente passa anche rimozione intenzionale, cambio selezione, annullamento e lock |
| Interruzioni SQLite | [30 cicli di tre casi e controllo diretto del checkpoint](KEEPASS_PHASE_6_STORAGE_REVIEW.md). La causa dell’errore 10 originale rimane aperta |
| Input nativo | [Auto-Type](KEEPASS_PHASE_6_AUTOTYPE_REVIEW.md) ripetuto in ambiente GitHub isolato. Confrontare [Verify dopo il merge](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52882297772) con [Verify 52931038232](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52931038232) sullo stesso SHA. Passano anche Linux e la sessione XWayland |
| CI sullo stesso SHA | Windows e Linux 1.154/1.154 ciascuno, nessun test saltato. Coverlet JSON su Windows rileva 22.776/31.347 linee e 14.328/24.256 rami raggiungibili, su Linux 22.787/31.347 e 14.341/24.256. Assemblaggio riuscito. Nessuna prova di rilascio o attestazione richiesta in questa esecuzione |
| Suite Windows locale | SDK 10.0.404, restore locked, due build Release con `--warnaserror` senza avvisi. TRX Debug e Release 1.154/1.154 ciascuno, inclusi 18 casi BrowserDirectFill. UI Release 1.740 layout, 105 confronti di contrasto e dieci verifiche multi-vault positive |
| Estensione | Node 11/11 con simulazione dei worker Chromium e Firefox. Servono ancora prove del flusso autenticato su Chrome, Edge e Firefox installati |

## Follow-up direct-fill · PR #296 integrata in `e195739`

Il worker precedente deduceva Firefox dalla presenza di `globalThis.browser`. Chrome 159 espone sia `browser` sia `chrome`, quindi il suo request risultava Firefox e il native host Chromium rifiutava la connessione. Il test Node permanente `Chrome with both browser and chrome namespaces identifies as Chromium` riproduce il caso e falliva prima del fix. Il worker ora usa `runtime.getBrowserInfo()` quando disponibile per identificare Firefox e considera Chromium il default.

Quando il vault era bloccato, il desktop pipe server non esisteva e il native host non gestiva `NamedPipeClientStream.ConnectAsync` timeout. I log Windows avevano registrato l’uscita anomala del processo host. Il nuovo test `NativeHostReturnsGenericDenialWhenDesktopPipeIsUnavailable` inietta un `TimeoutException`, verifica `desktop_unavailable` associato al request ID e controlla che la risposta non contenga i dati sintetici dell’eccezione. La connessione fallita viene disposta; non sono stati aggiunti retry né cambiati controlli di autorizzazione.

| Prova | Risultato osservato |
| --- | --- |
| Node estensione | 12/12. Test precedente falliva perché il request Chrome riportava `firefox`; il test aggiornato verifica `chromium` con entrambe le API globali |
| Host e pipe | `BrowserDirectFillPipeServerTests` 8/8, inclusa la risposta generica su timeout del pipe desktop |
| Suite e build | Debug e Release 1.155/1.155. Build Release `SQLitePass.slnx` e `SQLitePass.LegacyWpf.slnx` con `--warnaserror`, zero warning/errori |
| Chrome reale | Chrome 159.0.8154.113, profilo Windows temporaneo, localhost `127.0.0.1:8765`, vault e account sintetici. Cancel lascia i campi invariati; seconda conferma riempie username/password; il submit counter resta zero. Dopo lock, la richiesta è negata e i campi restano vuoti |
| Integrità dell’artefatto locale | SHA-256 worker `158CBF3D63815950C8395B36A00B5C68AA256E76573EC286FCC866F712A150A8`; host `SQLitePass.BrowserNativeHost.dll` staged `36CAB8EEE988F31B8BDB98AC1E0A045D24A6344D0E8E54C2F807C704A8A1BEA9` |

La sessione Chrome ha usato una copia unpacked temporanea dell’estensione e un host staged, senza verificare il flusso dell’installer né l’aggiornamento da un’installazione precedente. I risultati non attestano Edge, Firefox, Linux, i casi live di tab/origine/revisione cambiati, le prove di aggiornamento o l’intera matrice. I check della PR e i workflow post-merge sono passati. Un successivo tentativo di avviare Edge in profilo isolato con estensione temporanea è stato respinto dall’auto-review locale prima dell’avvio e non produce evidenza. La voce 11 resta parziale e il dossier non dichiara completata la revisione indipendente 6.4.

## Cambio della scheda attiva · PR #299 verificata su `a46d96d`

Il 31 dicembre 2026 la stessa prova locale `active-tab.test.mjs` è stata eseguita con Node 24.22.1 su due copie isolate del repository. Il worker e il codice che modifica i campi sono quelli di ciascun commit. API browser, messaggi, pagina e dati sono sintetici.

| Scenario per Chromium e Firefox | `e823544` | `a46d96d` |
| --- | --- | --- |
| Scheda invariata | Una compilazione per browser | Una compilazione per browser |
| Redirect verso altra origine | Nessuna compilazione | Nessuna compilazione |
| Altra scheda prima della richiesta di controllo desktop | Compilazione sulla scheda inattiva | `page-changed`, zero chiamate a `executeScript`, campi invariati |
| Altra scheda dopo la risposta di contesto | Compilazione sulla scheda inattiva | `page-changed`, zero chiamate a `executeScript`, campi invariati |

Le ultime due righe coprono i quattro fallimenti originali. Ripetuti anche separatamente, passano **4/4**. Il totale della prova passa da **4/8** a **8/8**. Se rileva il cambio prima di confermare il contesto, il worker interrompe la richiesta senza rispondere al desktop. Dopo la risposta, se arrivano dati, li scarta prima della compilazione. I controlli della scheda e l’iniezione nel browser sono operazioni distinte.

- La versione finale di [active-tab.test.js](../../browser/extension/test/active-tab.test.js) passa 8/39 sul vecchio worker e 39/39 sul nuovo. La prima versione di sviluppo aveva 33 casi. I 39 test permanenti sono inclusi nei 51/51 test Node. Per ripeterli dalla radice usare `node --test browser/extension/test/active-tab.test.js`.
- Windows, SDK 10.0.404, restore in modalità locked, due build Release con `--warnaserror` senza avvisi. Test BrowserDirectFill 19/19, suite Debug e Release 1.155/1.155 ciascuna. Coverlet JSON misura 22.809/31.382 linee (72,7%) e 14.339/24.256 rami raggiungibili (59,1%), senza soglia.
- Le prove locali sono archiviate in `artifacts/verification/phase6-review-a46d96d`, fuori da Git. Il manifest dell’estensione è invariato. Il blob Git di `service-worker.js` con terminatori LF ha SHA-256 `ce97c6d4cc1ec7da85632366bb2529babe3cf637bd5c13f7b9793d9181d699e2`. Per le prove su browser installati annotare separatamente gli hash dei file caricati.
- Nessuna osservazione su browser installati per il nuovo worker. Il [rapporto KDBX](KEEPASS_PHASE_6_KDBX_REPORT.md) distingue le due versioni di KeePass rilevate in sessioni diverse. Le verifiche desktop rimangono 0/6.

**Nota operativa** — Eseguire in sequenza le due build che condividono file generati. Evitare collector Coverlet concorrenti sugli stessi binari. Le prove mirate sono conteggiate a parte.

## Integrazione direct-fill WPF e nuova osservazione Chrome · `9bdf3fa345d264d774e475803b505bc09fdc3832`

Il client WPF usa `SQLitePass.BrowserIntegration`, che contiene il relay pipe limitato all’utente corrente condiviso con Avalonia. Una sola finestra attiva e sbloccata possiede il server. Lock e chiusura annullano l’autorizzazione UI pendente prima del teardown dello storage. Il flusso WPF usa un picker esplicito, una seconda conferma locale e i controlli broker autenticati per origine, tab e revisione. Le finestre non mostrano password. Il controllo della generazione rifiuta il lavoro restituito da una finestra chiusa o bloccata. Anche il percorso di chiusura dopo un cambio master key obbligatorio arresta il server prima della chiusura dello storage. Format 2 e i permessi browser non cambiano.

`BrowserFillVerification` controlla la selezione con uno o più candidati e il testo di conferma. Il test pipe avvia un handler di autorizzazione in attesa di cancellazione, elimina il server e verifica che non venga restituito alcun frame con credenziali. Il verifier UI ha renderizzato **1.860** layout. La suite .NET Browser mirata passa **86/86**, Node **51/51**, e le suite complete Debug e Release **1.156/1.156** ciascuna. Le due build Release della soluzione passano con warning trattati come errori e zero warning. Questi risultati sono automatici e sintetici. Non attestano un fill live tramite WPF.

Il 31 dicembre 2026 l’estensione corretta del commit `e92014d2b5c8095e3b8d2e9be99651ff30c6ecd4` è stata caricata temporaneamente nel profilo Chrome Windows isolato `SQLitePass Test`. L’eseguibile osservato era `C:\Program Files\Google\Chrome\Application\chrome.exe`, versione `159.0.8154.113`, SHA-256 `15462C6D9BFD83F047F47944637C605A0493E0DD973007D936A36678D6C001D4`. Il candidato di codice era `e92014d2b5c8095e3b8d2e9be99651ff30c6ecd4`. Lo SHA-256 dell’host staged era `4C52B1D943462763CCD9BCD1F0C7D17D994F0AF825DB9E329BBBF817FD4FDD6B`; l’hash aggregato dell’albero estensione era `354A45194B15194F1699CD08FA511BCC676CCAF52A5BBBA2BB842769B6CAE67B`.

Con il vault sintetico sbloccato e la pagina `http://127.0.0.1:51327`, l’utente ha confermato origine e voce mostrate e poi ha autorizzato il fill singolo. Chrome ha visualizzato username e password sintetici nei campi; la pagina ha mantenuto `No submission`. Il reload ha svuotato entrambi i campi senza incrementare il contatore. Una richiesta con vault bloccato è stata negata e i campi sono rimasti vuoti. Dopo il fill Chrome ha mostrato una richiesta di salvataggio password, che non è stata accettata. Il profilo temporaneo è stato lasciato su una pagina locale vuota e il popup dell’estensione è stato chiuso. La prova ha usato un’estensione unpacked e un host staged. Non copre installazione o aggiornamento tramite installer, Edge, Firefox, Linux, cambi live di tab/finestra, redirect, modifiche di revisione, lock mentre è aperto un dialogo WPF o fill live via WPF.

## Controllo delle PR integrate · 30 dicembre 2026

| PR | Ultimo commit PR → squash | Ultimo check riuscito → ready → merge, UTC | Verify su main |
| --- | --- | --- | --- |
| [#279](https://github.com/FuryGamingASD/SQLitePass/pull/279) | `f440ad4` → `953c387` | 08:20:09 → 08:20:23 → 08:20:27 | [52710746773](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52710746773) |
| [#280](https://github.com/FuryGamingASD/SQLitePass/pull/280) | `9975b21` → `4e353fc` | 09:48:46 → 09:48:59 → 09:49:03 | [52724618731](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52724618731) |
| [#281](https://github.com/FuryGamingASD/SQLitePass/pull/281) | `d010b6f` → `2ab11ea` | 10:52:17 → 10:52:38 → 10:52:41 | [52734818319](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52734818319) |

Per ogni PR, i file dell’ultimo commit coincidono con quelli integrati. Le differenze da `2c97e93` e `d343944` alle rispettive versioni finali riguardano solo Markdown. Su ciascuna PR risultano 11 controlli riusciti, incluso Analyze C#, due attestazioni di release escluse e il riepilogo CodeQL neutro per una configurazione mancante. Verify, CodeQL e Semgrep sono riusciti su ciascuno dei tre commit di main. Nessuna review GitHub registrata sulle tre PR. Restano distinti il controllo degli esiti e la futura revisione del prodotto.

## Verifiche storiche sul candidato 6.3 · `2ab11ea`

Windows x64, SDK 10.0.404, restore locked. Sulla CI del candidato sono stati esaminati anche i due TRX Release (1.130/1.130 ciascuno), i quattro JSON dei benchmark, il rapporto Clipman, il manifest Linux e i log dei verifier di estensione. Il verifier UI locale ha prodotto 1.680 layout, 105 confronti di contrasto e dieci verifiche multi-vault positive. Per le misure e le esclusioni consultare i tre rapporti sopra.

- Suite Debug e Release 1.130/1.130 ciascuna.
- I casi mirati sono inclusi nella suite. La matrice separata ha superato 6/6 letture delle fixture e 6/6 degli export con KeePassLib. `git diff --check c800010 2ab11ea` superato.
- Otto test mirati KDBX superati. `git diff --check` superato.
- `ExpectedTests=1130` verificato sulla suite rilevata.
- Format 2, schema SQLite e `user_version` non cambiano.

## Aggiornamenti dopo il candidato 6.3

Il candidato `0b7feb5` contiene PR #290, #291 e #292. PR #290 ha chiuso la regressione WPF del marker allegato con una riproduzione red sul codice precedente e un round-trip persistente. PR #291 non cambia recovery di produzione o autenticazione. Il test di checkpoint osserva il task non completato e pubblica il segnale con rename atomico; i processi `before-commit`, `after-commit` e checkpoint usano signal file atomici. Dopo l’uscita del processo vengono controllati accesso esclusivo, file e sidecar. Al fallimento, vengono registrati errore SQLite primario/esteso, runtime, sistema e stato/attributi del DB/WAL/SHM. Il test continua a propagare Error 10 in `CheckDatabaseIntegrityAsync`; non aggiunge retry, skip o ritardi fissi. Dieci cicli Release post-fix passano 30/30 e il run mirato successivo 3/3, dopo dieci cicli iniziali pre-fix 30/30. La causa del failure GitHub precedente non è stata riprodotta e resta non determinata fra sincronizzazione storica del test, SQLite/VFS, handles Windows e runner/storage.

Il primo tentativo PR #289 [52844506965](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52844506965) ha superato i probe special keys e modifier, poi fallito nella ricezione dei due campi TCATO Windows. Il vecchio log non conserva contatori e stato di focus. Il peer accodava focus a priorità `Background`, mentre il padre sincronizzava soltanto foreground/PID/titolo. Il rapporto Auto-Type espone questa causa come ipotesi test-side supportata dal codice, non come fatto retroattivo. PR #292 aggiunge marker atomico dopo focus reale, pulizia dei marker stantii, attesa con identità finestra completa e diagnosi di set/paste/clear/ripristino. Entrambi i workflow PR e quello post-merge passano; i verifier Windows isolati hanno osservato la nuova readiness. Il desktop locale continua a rifiutare il probe per il guard `RUNNER_ENVIRONMENT=github-hosted`; non è stato aggirato. KeePass GUI 0/6 rimane aperta.

## Limiti da mantenere espliciti

- La prova [KeePass desktop](KEEPASS_PHASE_6_KDBX_REPORT.md) resta aperta. Registrare le combinazioni effettivamente osservate.
- Gli accessi con screen reader, alto contrasto/DPI, session lock nativo, altri prodotti KeePass, server WebDAV reali e hardware restano separati nei rispettivi rapporti.
- Otto voci restano parziali. Per le differenze implementabili e le verifiche esterne consultare la [matrice delle 14 voci iniziali](KEEPASS_PHASE_6_PARTIALS_INVENTORY.md).
- Gli arresti di processo non simulano guasti di alimentazione o hardware. Per la copertura usare i report JSON introdotti da #283 dopo l’errore XML di Cobertura.

## Decisioni del committente e consegna

1. Confermare il commit da revisionare e il perimetro. Documentare le differenze rispetto al codice verificato in `a46d96d` e alla base storica `2ab11ea`. Dichiarare le prove esterne mancanti.
2. Scegliere o approvare un revisore competente indipendente dagli autori del lavoro esaminato. Registrare ruolo, eventuali conflitti e modalità per garantire l’indipendenza. Il piano non impone un fornitore a pagamento. L’autovalutazione di Luna e un altro passaggio della CI non soddisfano la voce.
3. Concordare incarico, tempi, accessi minimi, condizioni di riservatezza, materiali condivisibili e costo eventuale. Chiedere autorizzazione esplicita prima di affidare l’incarico, trasmettere materiale o impegnare spese. Usare solo dati sintetici e riferimenti a prove privi di segreti.
4. Richiedere un rapporto datato con commit, perimetro effettivo, metodi, evidenze, limiti e rilievi ordinati per impatto. Registrare anche un eventuale esito senza rilievi. Per ogni correzione ottenere e archiviare la nuova prova.

| Ambito del mandato | Verifiche da richiedere |
| --- | --- |
| Storage e recovery | Transazioni autenticate, revisioni, lock, isolamento tra copie, errori, continuità dei commit e recupero |
| Import ed export | Compatibilità dichiarata, gestione delle perdite, limiti di risorse, protezione dei dati e pubblicazione atomica |
| Estensioni e automazione | Autorizzazione e revoca, sandbox, scadenze, separazione delle sessioni, trigger, CLI, broker browser e riempimento diretto |

**Registro da compilare dopo autorizzazione** — Inserire committente, riferimento al mandato, data, revisore e dichiarazione di indipendenza, commit e rapporto. Per ciascun rilievo conservare `ID | impatto | evidenza | responsabile | decisione motivata | PR e SHA | nuova prova | stato`. Oggi mancano incarico e rapporto. La 6.4 resta aperta. In attesa delle decisioni si possono consolidare le evidenze e proseguire le verifiche delle otto parziali senza chiudere 6.5.
