# Changelog

## Unreleased · Interoperabilità KeePass della Fase 6

- Aggiunta una [matrice Windows](docs/audit/KEEPASS_PHASE_6_KDBX_REPORT.md) per SearchFields, XPath e salvataggio di tre profili KDBX per ciascuna versione KeePassLib.
- Il verifier può creare campioni con ordine misto e override URL e rileggerli dopo l’import in un nuovo vault SQLite. Le prove desktop restano aperte. Nessuna modifica al formato nativo.

## Unreleased · Verifica pipe WPF per direct fill · Fase 6.5

- La PR [#314](https://github.com/FuryGamingASD/SQLitePass/pull/314) è integrata in `90bb526`. Il [controllo sul merge](docs/audit/KEEPASS_PHASE_6_REVIEW_DOSSIER.md) conferma le dieci asserzioni di sessione del report browser-lock e gli otto casi di ordine misto di #312.

- Sul verifier di arresto pipe è stato riprodotto un falso positivo mantenendo un client collegato all’unica istanza disponibile. Il vecchio probe trattava il timeout della seconda connessione come prova che il server fosse assente.
- Il controllo sintetico usa ora `WaitNamedPipeW` per distinguere pipe assente, istanza occupata e istanza disponibile. Errori non classificati restano inconcludenti e fanno fallire il verifier. I lock durante picker e conferma chiudono il client originale prima della verifica dello stop; la cancellazione del test principale non viene conteggiata come timeout atteso.
- Il risultato permanente `browser-lock-results.json` include `BusySingleInstancePipeWasNotReportedStopped` e il gate release lo richiede. Prima della correzione il controllo negativo falliva; dopo passa con gli altri casi di lock e riconnessione. UI Verification Release ha reso **1.860** casi; Node passa **51/51** e Debug/Release passano **1.192/1.192**. I build Release shared, Legacy WPF e UI Verification hanno zero avvisi.
- Il test è soltanto WPF sintetico. Non sono state ripetute prove con browser installati e la voce 11 resta parziale. Format 2, permessi, credenziali e comportamento del direct fill non sono cambiati.

## Unreleased · Ordine transazionale e perimetro XPath · Fase 6.5

- PR **#312** è stata integrata in `main` al merge `8085bee`; il workflow Windows post-merge ha rilevato una collisione nei test Avalonia headless. PR **#313** ha serializzato `MachinePolicyTests` nella collection UI esistente, è stata integrata al merge `aa7c785` e ha superato Verify, CodeQL e Semgrep post-merge.
- L’assegnazione automatica dell’ordine KeePass resta staged fino al commit SQLite confermato. Un rollback non modifica l’istanza del chiamante; un retry dopo un inserimento intermedio riceve l’indice disponibile aggiornato. Nello stesso batch, la prenotazione per gruppo avanza anche dopo ordini espliciti, mantenendo contigui gli indici automatici disponibili e preservando l’ordine esportato. Gli ordini espliciti e i payload Format 2 legacy restano invariati.
- XPath proietta in streaming lo snapshot autenticato e applica i limiti di oggetti e contenuto durante la raccolta. La vista normale esclude il Cestino e tutti i suoi discendenti dal documento XPath. La vista Cestino mantiene il proprio documento separato; `CurrentGroup` e le impostazioni di ricerca dei gruppi continuano a filtrare i risultati dopo la valutazione del contesto visibile.
- Prima della correzione i test indipendenti Review311 hanno riprodotto **4/8** casi falliti su ordini espliciti e automatici intercalati. I test permanenti Review311 passano **8/8** dopo il fix. Altre quattro regressioni coprono più gruppi, rollback e retry, inserimento intermedio, riapertura, XPath, KDBX, limite numerico e ordine legacy. Le suite complete Debug e Release passano **1.192/1.192**; entrambe le build Release passano con `--warnaserror` e zero avvisi.
- KeePass desktop resta 0/6 osservazioni GUI e l’import CSV desktop non è stato eseguito. La voce 4 resta parziale. Il catalogo resta **39 complete, 8 parziali, 0 mancanti e 1 fuori ambito**.

## Unreleased · Manifest browser-specifici per direct fill

- Separati i manifest Manifest V3: Chrome/Edge usano solo `background.service_worker`, Firefox usa `background.scripts` con il proprio Gecko ID. Gli installer Windows e Linux preparano directory unpacked distinte e sovrascrivono ciascun manifest con la variante corretta.
- Un profilo Chrome 159 mostrava l’avviso che `background.scripts` richiede manifest versione 2 o inferiore. I test Node ora rifiutano la combinazione incompatibile. L’estensione aggiornata non è stata ricaricata nel browser, quindi questa modifica non promuove la voce 11.
- Lo staging Linux isolato verifica directory e manifest Chromium/Firefox sotto percorsi temporanei. `Build-AvaloniaCandidate.ps1 -Runtime win-x64` ha incluso entrambi i manifest nel pacchetto preview locale. Nessuna prova del nuovo pacchetto in un browser installato è stata eseguita.
- Node **51/51**, Browser .NET **86/86**, Debug e Release **1.180/1.180**. Entrambe le build Release passano con `--warnaserror` e zero avvisi.

## Unreleased · Conferma e apertura degli override URL

- La conferma WPF e Avalonia mostra l’URL assoluto dopo l’espansione, poi passa lo stesso oggetto `Uri` al launcher solo dopo il consenso e il ricontrollo della sessione, della voce selezionata e della revisione.
- Il dialogo WPF è una finestra dedicata sulla quale viene applicata la protezione cattura configurata. Il verifier sintetico controlla l’URL esatto, conferma e annullamento, l’affinità di cattura richiesta e la pulizia della preview alla chiusura. Avalonia usa il dialogo di proprietà già protetto e pulisce il controllo preview dopo la chiusura.
- Un test headless Avalonia verifica la preview assoluta, il consenso e l’annullamento, oltre alla pulizia del controllo in entrambi i casi.
- L’annullamento non avvia il launcher. Destinazioni non HTTP/HTTPS o con credenziali incorporate vengono rifiutate prima di qualunque callback.
- Dieci regressioni coprono preview esatta, annullamento, cambio sessione prima e dopo il prompt, cancellazione, apertura fallita, URL normale e un ricevitore HTTP sintetico su loopback. Il ricevitore controlla la richiesta esatta senza avviare un browser reale.
- La preview può includere valori sensibili espansi e lo comunica. La protezione cattura dipende dai limiti del sistema operativo e non certifica ogni strumento di screenshot. Il launcher predefinito di Windows/Avalonia resta una verifica esterna separata. La voce 12 resta parziale.
- Debug e Release passano **1.180/1.180**, i build Release shared e Legacy WPF passano con `--warnaserror`, zero avvisi e UI Verification rende **1.860** casi.

## Unreleased · Verifica WPF direct-fill dopo lock

- Integra un verifier permanente nel flusso Release UI Verification. Esegue il lock mentre sono aperti sia il picker sia il dialogo di conferma e richiede che entrambi si chiudano.
- La verifica accetta soltanto un frame `denied` completo o una disconnessione senza byte. Un timeout di lettura o un frame parziale è inconcludente e fa fallire il test. Il deadline separato della prova pipe-stopped non viene confuso con la cancellazione del test principale.
- Dopo entrambi i lock, il verifier apre una nuova sessione sintetica e conferma che la pipe accetti una riconnessione controllata. `Verify-ReleaseArtifacts.ps1` controlla ogni asserzione del risultato JSON.
- Release UI Verification passa e rende **1.860** casi. I risultati registrano dialoghi aperti/chiusi, assenza di credenziali, pipe fermata e riconnessione. Nessuna voce del catalogo cambia stato; il direct fill resta parziale per le prove install/upgrade e lifecycle reali.

## Unreleased · Evidenza browser installati Windows · 1 gennaio 2027

- Sul candidato WPF `3224f7f`, una sessione Chrome 159 su pagina e vault sintetici ha mostrato i campi compilati con `Submit attempts: 0`. Edge 159 e Firefox 162 hanno completato il flusso secondo attestazione dell’utente. La provenienza distingue osservazione della pagina, risultati riferiti e casi non verificati.
- I test hanno usato un’estensione unpacked e un host staged. Installazione, aggiornamento, Linux e i cambi live di scheda/finestra, redirect e revisione restano aperti. Il catalogo mantiene 39 complete, 8 parziali, 0 mancanti e 1 fuori ambito.
- Formato Format 2, autorizzazioni dell’estensione e controlli di origine/revisione non sono cambiati. Il conteggio aggiornato della suite è 1.169.

## Unreleased · XPath sul documento autenticato completo

- La ricerca XPath bounded ora vede le voci e i gruppi fratelli dello stesso snapshot autenticato. I risultati vengono correlati alle voci correnti senza aggiungere ID interni al documento XPath, poi intersecati con cestino, ambito e filtri esistenti.
- L’ordine diretto delle voci KeePass è un campo opzionale cifrato nel payload Format 2. Import ed export KDBX e XML KeePass 1.x/2.x preservano l’ordine. I payload esistenti restano validi e usano data di creazione e UUID autenticati come fallback. Nessuna modifica di schema o migrazione.
- Test di regressione coprono `position()`, assi sibling, gruppi fratelli, budget del documento, serializzazione legacy, append, spostamento, riapertura del vault ed export/reimport in KDBX e nei due profili XML. Verifica GUI KeePass resta 0/6 e la voce di catalogo resta parziale.
- Le suite complete passano **1.159/1.159** in Debug e Release. Il build Release di `SQLitePass.Core` con `--warnaserror` termina con 0 warning ed errori.

## Unreleased · WPF login lease closure reliability · PR #304

- Close the WPF login dialog after successful authentication and transfer of the vault session lease. Previously, the busy-state close guard cancelled `DialogResult = true`, leaving the authenticated lease owned by a login dialog that appeared not to respond. A repeated click then reported that the vault was already open.
- Add a permanent synthetic WPF modal-dialog verifier. It failed before the fix with successful authentication and lease transfer while the dialog stayed open, and passes after the fix by confirming dialog closure and duplicate-session rejection. No real credentials or browser permissions are involved.
- Node passes **51/51**, Browser .NET passes **86/86**, and the test project passes **1,156/1,156** in both Debug and Release. UI Verification renders **1,860** layout cases and includes the new WPF lifecycle assertion. The aggregate solution build still reports the existing `WindowsBase` v4/v10 and missing `PresentationFramework` errors in `SQLitePass.Desktop`.
- Format 2, the SQLite schema, browser permissions, authentication checks and revision checks are unchanged. At merge time installed-browser fill using this candidate remained unverified. Later Windows browser evidence is recorded in the newest entry above.

## Unreleased · WPF browser-pipe startup reliability · PR #303

- Start WPF desktop integration ownership when `MainWindow` finishes loading. Its first activation can occur before `IsLoaded`, so activating ownership only from `Activated` could leave the browser pipe unavailable after a fresh unlock.
- Add a synthetic WPF UI regression that failed before the change with a five-second named-pipe connection timeout and passes afterward. It connects without sending a credential request and closes the synthetic window before returning.
- Align the release-artifact verifier with the observed **1,860** UI layout cases. The full Debug and Release test projects each pass **1,156/1,156**, the Browser .NET suite passes **86/86**, and the Node extension suite passes **51/51**. Installed-browser lifecycle and post-fix live fill remain unverified.
- Format 2, the SQLite schema, browser permissions and authorization checks are unchanged.

## Unreleased · Phase 6 WPF browser fill · PR #301

- Add direct browser fill to the legacy WPF client using the shared current-user pipe transport in `SQLitePass.BrowserIntegration`. WPF starts one pipe only for its active unlocked vault, stops it before storage closes, and offers a candidate picker plus a second local confirmation. Authenticated entry/revision and browser-context checks remain in the shared broker. The UI never submits the page. Format 2 and extension permissions are unchanged.
- WPF dialog verification covers one and multiple synthetic candidates, explicit selection and confirmation contents. The pending-authorization transport test verifies cancellation closes the pipe without returning credentials. UI Verification rendered **1,860** layouts. The direct-fill path has not yet been observed in a live WPF browser session.
- Debug and Release pass **1,156/1,156** tests, the targeted Browser .NET suite passes **86/86**, and the Node extension suite passes **51/51**. Both Release solution builds pass with `--warnaserror` and zero warnings. Chrome 159 on the updated `e92014d` worker filled a localhost-only synthetic form with no submission. Edge, Firefox, Linux, installation/upgrade and live WPF checks remain open.

## Phase 6 browser active-context reliability

- [#299](https://github.com/FuryGamingASD/SQLitePass/pull/299) merged at `a46d96d`. The independent probe passed 8/8, including all four tab switches that failed on `e823544`. The worker now rechecks the active tab and window before desktop authorization, when answering the desktop context challenge, after credentials return and immediately before page-script compilation. Tab/window switches, closure, redirects and unverifiable state fail closed. Late and protocol-invalid credential payloads are cleared, cancellation and native-host disconnects remain handled, and no persistent extension permission was added.
- Permanent lifecycle tests cover Chromium and Firefox, **51 Node tests pass** and the targeted Browser .NET suite passes **19/19**. Full Debug and Release suites pass **1,155/1,155**. The shared and Legacy WPF Release builds pass with `--warnaserror`, zero warnings and zero errors. Installed-browser lifecycle tests for the corrected worker remain separate from the simulated tests.
- The [KeePass desktop report](docs/audit/KEEPASS_PHASE_6_KDBX_REPORT.md) records different local versions across sessions. All six desktop combinations remain unobserved.

## Phase 6.5 browser batch and reconciliation

- [PR #296](https://github.com/FuryGamingASD/SQLitePass/pull/296) merged at `e195739`. Verify on Windows and Linux, candidate assembly, Analyze C# and Semgrep passed on the PR. The PR's summary CodeQL check was neutral and release attestations were skipped for the non-release candidate. Post-merge Verify, CodeQL and Semgrep passed in runs [52956233326](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52956233326), [52956233340](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52956233340) and [52956233317](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52956233317). The release-attestation job remained skipped.

- Fix Chromium identity detection for Chrome versions that expose both `chrome` and `browser` namespaces. The extension asks Firefox's `runtime.getBrowserInfo()` when available and otherwise keeps Chromium identity. Return a generic, credential-free `desktop_unavailable` denial when the desktop named pipe is absent, instead of letting the native host terminate on the connect timeout. Permanent tests cover the Chrome namespace overlap and unavailable desktop pipe.
- A real Chrome 159 isolated-profile run completed the synthetic Avalonia picker and confirmation flow. Cancel left the page unchanged; confirmed fill populated the two synthetic fields and did not submit. Locking the vault produced a generic denial and left fields blank. The session used a temporary unpacked extension copy. Packaged install/upgrade verification, Edge, Firefox, Linux and lifecycle checks remain pending.
- At PR #296, the extension suite passed **12/12**, targeted browser host tests passed **8/8**, and full Debug and Release passed **1,155/1,155**. Both Release solution builds passed with `--warnaserror` and zero warnings. `ExpectedTests=1155`. Format 2 and the SQLite schema were unchanged.

- Rechecked the WPF attachment regression, Windows recovery tests and native Auto-Type after #294. Reconciled the two audit tables with all 48 catalog markers. The [verification record](docs/audit/KEEPASS_PHASE_6_REVIEW_DOSSIER.md) tracks remaining external checks and the unresolved historical SQLite I/O error.

- Add Firefox native messaging to the direct-fill extension and native host, preserving the existing authenticated Avalonia picker, exact-origin confirmation, revision checks, lock behavior and no-submit contract. Chrome and Edge keep their packaged Chromium identity. Tests cover each browser identity, Firefox's manifest-path launch arguments, context recheck and a synthetic worker run using only its browser API.
- On the PR #293 baseline, extension tests passed **11/11** and targeted browser .NET tests passed **18/18**. UI Verification rendered **1,740** cases in `artifacts/verification/phase6-browser-reconciliation-20261231-020714`. The follow-up Chrome 159 synthetic flow is recorded above. Firefox was unavailable for a live run. No store publication is included.
- Reconcile all 14 Phase 6.5 entries. Six now meet their documented implementation criteria, while eight remain partial for a KDF-format decision, XPath document scope, external transfer/capture checks, live browser/URL behavior and real KeePass CSV acceptance. The counts are **39 complete, 8 partial, 0 missing and 1 out of scope**. This does not close Phase 6.3, 6.4 or 6.5.
- On the PR #293 baseline, Debug and Release passed **1,154/1,154**. The follow-up including the two browser regressions passes **1,155/1,155**. Both Release builds pass with `--warnaserror` and zero warnings. `ExpectedTests=1155`. Format 2 and the SQLite schema are unchanged.
- `scripts/Invoke-CoreTests.ps1` produced and validated a new Release Coverlet JSON report on `e195739`. It aggregates **22,810/31,382 lines (72.7%)** and **14,339/24,256 reachable branches (59.1%)** in `artifacts/verification/phase6-coverage-post296-20261231-01`. The run passed **1,155/1,155** tests. No filter, exclusion or percentage gate was added.
- The original Windows SQLite Error 10 remains unattributed. The failed run's archived TRX does not include contemporaneous sidecar state; post-#291 workflows and local suites pass without reproducing it. No retry, skip or weakened integrity check was added. The #292 Auto-Type verifier passed isolated Windows jobs and post-merge Verify `52867599568`.
- PR #290 keeps WPF attachment cleanup separate from model changes and verifies protection across save, close, reopen, selection changes, cancellation and lock. Avalonia and KDBX 3.1 marker round trips are covered. PR #291 adds failure diagnostics and bounded DB/WAL/SHM handle checks without changing recovery behavior.

## Integrated · Phase 6.5 lot E · PR #288

- Preserve the direct-fill scope for Avalonia with Chrome/Edge, exact-origin matching, explicit local confirmation, authenticated revision checks, lock/replay safeguards and no automatic submission. Add a localhost-only synthetic login page and a permanent extension test for its one-form/no-submit contract. Add URL storage regression coverage for a descendant whose group ancestor moves to the Recycle Bin and for unsupported schemes and embedded destination credentials. Keep HTTP/HTTPS, no embedded credentials, confirmation, same-snapshot reference/group resolution, Format 2 and local-only global rules.
- Add a precise installed-browser procedure for Chrome and Edge on Windows and Linux using synthetic data, a temporary profile and a localhost server. The installed-browser E2E was not observed in this session. No native-host registration or extension installation was made. Do not mark the catalog entries complete from the unit tests or synthetic fixture.
- Coverlet JSON is valid at **22,771/31,314 lines (72.7%)** and **14,319/24,224 reachable branches (59.1%)** for the Release suite, with no exclusions or percentage gate. The collector ran in PowerShell 7 because Windows PowerShell 5 does not provide the path API used by the script.
- Debug and Release pass **1,146/1,146**. The extension suite passes **9/9**. `ExpectedTests=1146`. The 14 partial catalog items remain **33/14/0/1**. Installed-browser and URL-launch observations, KeePass desktop GUI, receiver/capture checks, native Wayland, and independent review remain distinct and pending. No new Format 2 schema or payload was introduced.

- PR #288 merged at `26e1032`. Windows/Linux/Assemble, Analyze C# and Semgrep passed. CodeQL and release attestation were skipped for preview/non-release configuration.

## Integrated · Phase 6.5 lot D · PR #287

- Share bounded generation of up to 50 password previews and quality estimates across Core, WPF and Avalonia. WPF supports explicit selection among preview results and a temporary profile derived from the current editor draft without persisting it automatically. Preserve cancellation and stale-preview clearing. Add Core regression tests and WPF UI-verifier assertions. Keep existing Auto-Type, TCATO and hotkey policy unchanged.
- Assess XDG portal paths for Wayland. GlobalShortcuts can support a user-mediated global shortcut, while RemoteDesktop does not expose enough target-window identity for the current Auto-Type safety checks. No native Wayland input or hotkey backend is implemented or claimed. Preserve X11/XWayland, Windows clipboard, standard-keyboard fallback and Format 2 behavior.
- Debug and Release pass **1,144/1,144**, both Release builds pass with warnings as errors, and UI Verification renders **1,740** cases in Debug and Release. Coverlet JSON reports **22,775/31,314 lines (72.7%)** and **14,315/24,224 reachable branches (59.1%)**, without exclusions or a percentage gate. Compared with the lot C run 2 report, 36 covered lines and 60 reachable branches are added, with totals increasing by 3 lines and 10 branches. PR #287 merged at `4aed63b`; Windows/Linux/Assemble, Analyze C# and Semgrep passed. The 14 partial catalog items remain **33/14/0/1**. External receiver, real capture, KeePass desktop GUI, native Wayland/compositor and independent-review checks remain open.

## Integrated · Phase 6.5 lot C · PR #286

- Add WPF/Avalonia custom-field clipboard actions that list only field names and protection markers, then read one explicitly selected value through the authenticated storage API with an entry revision check and current group-ancestry check. Descendants moved to the Recycle Bin are rejected even when the entry revision itself did not change. Clear SQLitePass-owned temporary references after the action and use the existing clipboard timeout and ownership behavior. Keep the five standard drag fields, explicit password reveal, temporary OTP copy deadlines and Format 2 unchanged.
- Preserve regression tests for field-name-only projections, one-field value projection, stale revisions, protected markers, selection requirements and WPF/Avalonia copy flows. Extend the Windows native probe to inspect the capture-affinity flag on the main and settings windows. CI verified that API flag, but this does not establish that every recorder produces a blank or hidden capture. Linux capture has no implemented backend.
- Debug and Release pass **1,141/1,141**, both Release builds pass with warnings as errors, and UI Verification renders **1,740** cases in Debug and Release. Coverlet JSON reports **22,739/31,311 lines (72.6%)** and **14,255/24,214 reachable branches (58.9%)**, without exclusions or a percentage gate. Compared with the lot B report, 173 covered lines and 44 reachable branches are added, with totals increasing by 190 lines and 96 branches. PR #286 merged at `46abb0c`; Windows/Linux/Assemble, Analyze C# and Semgrep checks passed. The 14 partial catalog items remain **33/14/0/1**. External receiver, real capture, KeePass desktop GUI and independent-review checks remain open.

## Integrated · Phase 6.5 lot B · PR #285

- Make XPath advanced search honor the selected field set and load optional password, protected custom values, entry/group metadata, history and attachments only when selected. Keep the synthetic KeePass context bounded to one entry and its ancestor groups, reject over-limit subtrees as input validation, and remove password, override URL and custom metadata used only by explicit advanced searches before returning non-grid results. Preserve the existing quick-search read behavior. Add seven search-field controls in WPF/Avalonia, translations in five languages, tests for nine KeePass help examples, limit rejection and sensitive projection cleanup. Format 2 and the vault schema are unchanged. PR #285 merged at `2ba3815`. Debug and Release pass **1,139/1,139**, both Release builds pass with warnings as errors, and UI Verification renders **1,740** cases in Debug and Release. Coverlet JSON reports **22,566/31,121 lines (72.5%)** and **14,211/24,118 reachable branches (58.9%)**, without exclusions or a percentage gate. The six KeePass desktop GUI checks remain external and unperformed.

## Integrated · Phase 6.5 lot A · PR #284

- Add WPF/Avalonia controls for KeePass `MaintenanceHistoryDays`, database `Color` and the five global standard-field `MemoryProtection` defaults. History maintenance pre-fills its age from vault metadata, and new standard entry drafts apply the selected defaults without changing existing entries or template drafts. Add per-attachment KeePass protection-marker editing with an explicit explanation of its scope.
- Load settings from a minimal authenticated snapshot and reject stale metadata/group updates in the same transaction. Preserve untouched provenance values during partial metadata writes, while KDBX import explicitly replaces the imported provenance set. Format 2 and its schema remain unchanged.
- Add regression coverage for stale settings, metadata retention, entry defaults, template preservation, history age zero, rekey/reopen and attachment markers. Debug and Release pass **1,135/1,135**. Both Release solution builds pass with warnings as errors, and UI Verification renders **1,680** cases in Debug and Release. Coverlet JSON reports **22,430/30,954 lines (72.5%)** and **14,105/23,936 reachable branches (58.9%)**, with no exclusions or percentage gate. PR #284 merged as `a98ac32`; Windows/Linux/Assemble, Analyze C# and Semgrep checks passed.

- Prepare the Phase 6.5 inventory on `d8b0295`. Document the implementation, tests, remaining differences, format and security limits, external checks, completion criteria, decisions and complete subsystem batches for all 14 partial catalog items without changing their status. Verify the official KeePass 2.61.1 and 2.62 portable archives against published SHA-256 and size values. The UI tool rejects launching either binary, so all six desktop combinations remain pending. Switch `Invoke-CoreTests.ps1` to Coverlet JSON, validate new reports and summarize line and reachable-branch coverage without exclusions or a percentage gate. The suite count and `ExpectedTests=1130` remain unchanged. [Inventory](docs/audit/KEEPASS_PHASE_6_PARTIALS_INVENTORY.md) · [Phase 6 plan](docs/audit/KEEPASS_PHASE_6_PLAN.md).

- Reviewed #279–#281 on `2ab11ea`, reconciled the first two Phase 6 checkboxes and documented the outstanding KeePass desktop checks and [independent review brief](docs/audit/KEEPASS_PHASE_6_REVIEW_DOSSIER.md). Documentation only.

- Verify the automated KDBX interoperability matrix for Phase 6.3. KeePass 2.62-produced 3.1/4.0 fixtures and a KeePass 2.61.1-produced 4.1 fixture imported into new authenticated SQLitePass vaults. KeePassLib 2.61.1.0 and 2.62.0.0 each read all three producer profiles and all three SQLitePass export profiles, with Core reimport checks. Tests cover attachments, history, protected OTP fields, reference templates, group Auto-Type defaults, tombstones, Recycle Bin and export templates. The 4.1 cases include custom icons. Corrected the XML tombstone element to KeePass's `DeletedObject` spelling while retaining read compatibility for earlier SQLitePass `Object` exports. Debug and Release pass **1,130/1,130** tests, and both Release builds pass with warnings as errors. Format 2 is unchanged. The KeePass desktop GUI check remains external, and no partial catalog item was promoted. [KDBX report](docs/audit/KEEPASS_PHASE_6_KDBX_REPORT.md) · [KDBX guide](docs/KDBX_INTEROPERABILITY.md) · [Phase 6 plan](docs/audit/KEEPASS_PHASE_6_PLAN.md)

- Verify Phase 6.2 storage resilience in PR #280. The Windows and Linux Verify jobs passed on `d343944`, each running **1,126/1,126** Release tests and producing benchmark evidence for a 96-entry attachment/history vault and a 10,000-entry vault. Permanent synthetic tests cover interruption before/after commit, a committed WAL with an older reader, a blocked WAL checkpoint, recovery-copy nonpublication, cancellation, authentication, Format 2 and `user_version=2`. Local Debug and Release pass **1,126/1,126**. Timing and heap observations are machine-specific and are not regression thresholds. A first Windows run failed after killing a child that also held the older reader. The test now keeps that reader in the parent and the final matrix passed. Coverlet's Cobertura serializer still rejects XML character `0x01`, a condition also present in the #279 baseline. No coverage percentage is claimed. [Storage report](docs/audit/KEEPASS_PHASE_6_STORAGE_REPORT.md) · [Backup and recovery](docs/BACKUP_AND_RECOVERY.md) · [Phase 6 plan](docs/audit/KEEPASS_PHASE_6_PLAN.md)

- Record the automated Phase 6.1 Windows/Linux platform matrix in PR #279. Verify runs [52707223533](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707223533) and [52707228719](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707228719) passed Windows x64 and Linux x64 on `2c97e93`. Both jobs ran the 1,123 Release tests, including the CLI idle-stdin timeout and extension deadline after ACK. Native Windows Auto-Type, Linux Xfce Clipman retention/guard, and XWayland clipboard, tray, Auto-Type and session transport passed. The local UI verifier rendered 1,680 layouts and the Release WPF trigger checks passed. A prior Windows candidate run failed the clipboard-restoration probe. The verifier now reads clipboard state on an STA thread and reports its assertions separately. Native screen readers, OS high contrast/DPI and session lock remain external. Public-release upgrade checks were skipped because CI used the preview identity. Format 2 is unchanged, and the 14 partial catalog items remain visible.

- Verified the four Phase 5 fixes independently on `f3b4c37` after [#277](https://github.com/FuryGamingASD/SQLitePass/pull/277). Recorded the [results](docs/audit/KEEPASS_PHASE_5_REVIEW.md) and [Phase 6 verification plan](docs/audit/KEEPASS_PHASE_6_PLAN.md). No runtime or format changes in this documentation update.

- Correct four Phase 5 issues from the independent review of `87cb644` in PR #277 (merged as `f3b4c37`). The CLI now applies administrative policy before file or credential selection and includes idle redirected stdin in the operation timeout. Trigger dispatch uses independent gates per local scope and vault and records a session only after acquiring its gate, so concurrent copies do not consume one another's events. Windows extension exit waiting honors the cancellation deadline after ACK. Permanent regressions cover policy states, CLI timeout, same-vault concurrent trigger scopes and revocation isolation. WPF trigger-rule coverage now checks accessible names, validation, rule lifecycle, preview, persistence and audit retention. Debug and Release pass **1,123/1,123** tests, both Release builds pass with warnings as errors, the UI verifier rendered **1,680** layouts, and the published Windows extension verifier passed timeout and sandbox checks. Format 2 is unchanged. The real-WebDAV-server audit remains separate. [Review report](docs/audit/KEEPASS_PHASE_5_REVIEW.md) · [Phase 5 plan](docs/audit/KEEPASS_PHASE_5_PLAN.md).

- Merge bounded local trigger automation for both desktop clients in PR #274 at `f9d2fa0`. Rules are bound to a path-derived local scope and vault identity, start disabled, and only support an authenticated active-entry count condition and a generic local notice. Preview has no action or audit side effect. A redacted local audit records opaque IDs, UTC time and outcome. Session lock, rule revocation, timeout and unavailable audit fail closed. Existing Format 2 vaults are unchanged. [Trigger automation](docs/TRIGGER_AUTOMATION.md) · [Phase 5 plan](docs/audit/KEEPASS_PHASE_5_PLAN.md).

- Add a separately packaged, authenticated, read-only CLI in PR #275. `vault summary` requires explicit file selection and a fresh credential, emits only an aggregate active-entry count, and uses stable redacted error codes. Credential buffers are cleared, busy vault leases are rejected, and timeout/cancellation are bounded. Unix uses POSIX SIGINT registration for headless cancellation. Linux waits for redirected stdin through a 100 ms `poll` loop so cancellation is observed even when the pipe is idle. Local Debug and Release pass **1,117/1,117** tests, both Release builds pass with warnings as errors, and the UI verifier rendered **1,680** layouts. Windows/Linux CI, test suites, self-contained packages, Analyze C#, Semgrep and Assemble passed in [run 52595556507](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52595556507) and associated checks. Existing Format 2 vaults are unchanged. PR #275 includes the documentation reconciliation. Its required checks cover the updated head. [CLI automation](docs/CLI_AUTOMATION.md) · [Compatibility matrix](docs/audit/KEEPASS_AUTOMATION_COMPATIBILITY.md) · [Phase 5 plan](docs/audit/KEEPASS_PHASE_5_PLAN.md).

- Merge the Phase 5.1 extension contract and sample client in PR #273 at ab49f38. Avalonia launches a selected executable with a per-run SHA-256 identity, consent for every request and a fail-closed OS sandbox. The v1 protocol supports protocol information and an aggregate active-entry count, with strict bounded frames, replay rejection, revocation and authenticated Core reads. Windows and Linux sandbox verifiers pass in [Verify run 52541656874](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52541656874). The Ubuntu 24.04 job uses the packaged Bubblewrap AppArmor profile without disabling the system-wide user-namespace restriction. Existing Format 2 vaults are unchanged. [Extension API](docs/EXTENSION_API.md) · [Threat model](docs/THREAT_MODEL.md#phase-5-extension-api).

- Verified the five Phase 4 regressions after [#271](https://github.com/FuryGamingASD/SQLitePass/pull/271) on `8f7cd5e`. Reconciled the WebDAV checklist, catalog subtotals and handoff. The [Phase 5 plan](docs/audit/KEEPASS_PHASE_5_PLAN.md) covers extension isolation, triggers, CLI and a KeePass workflow comparison. This documentation update leaves runtime behavior and Format 2 unchanged.

- Preserve merge idempotence for repeated `KeepDestination` decisions after the protected audit write and vault reopen. Audit records now bind the decision to a fingerprint of the resulting authenticated destination content, normalized for merge-audit metadata and transaction update metadata. A real destination edit still permits a deliberate second `UseSource`. Added permanent regressions for both paths, including close/reopen, unchanged snapshot and one-record audit assertions. `VaultMergeTests` pass **25/25** and full Debug and Release suites pass **1,083/1,083**. Format 2, schema and `user_version=2` remain unchanged. [Merge guide](docs/MULTI_VAULT_MERGE.md) · [Phase 4 register](docs/audit/KEEPASS_PHASE_4_PLAN.md).
- Correct Phase 4.5 WebDAV upload verification after the independent review. The version returned by an upload is now bound to the exact strong ETag used to GET and hash the published bytes. If the resource changes before the following HEAD, the upload reports a remote conflict and does not return the unverified version. Added a synthetic final-GET/HEAD race regression. `WebDavVaultProviderTests` pass **13/13**, and full Debug and Release suites pass **1,082/1,082**. Release shared and Legacy WPF builds pass with warnings treated as errors, and the UI verifier rendered **1,680** layouts. The real-server interoperability audit remains open. Format 2 and `user_version=2` remain unchanged. [WebDAV support and limits](docs/WEBDAV_REMOTE_VAULTS.md) · [Phase 4 register](docs/audit/KEEPASS_PHASE_4_PLAN.md).
- Correct Phase 4.4 merge reliability after the independent review of commit `8934310`. Authenticated merge-decision history is re-encrypted with the replacement vault key and remains readable after key rotation, close and reopen. Recycle-bin conflict checks cover source and destination transitions, restore and nested descendants, and apply the selected subtree state. Decision fingerprints include the destination snapshot so a later `UseSource` can be applied again after a new destination edit while unchanged repeats remain idempotent. Seven regression cases were added, including preservation of destination recycle state when that side is selected. `VaultMergeTests` pass **24/24** in Debug and Release and the full Debug suite passes **1,081/1,081**. Format 2, the schema and `user_version=2` remain unchanged. [Merge guide](docs/MULTI_VAULT_MERGE.md) · [Phase 4 register](docs/audit/KEEPASS_PHASE_4_PLAN.md).

- Implement authenticated WebDAV vault opening and transfer in Phase 4.5. Avalonia and WPF download an HTTPS resource to a new local file, verify strong ETag stability, SQLite integrity, Format 2, `user_version=2`, the supplied vault credential and authenticated contents, then open the local copy. Uploads use a verified SQLite Online Backup snapshot, unique staging resource, hash readback, class 2 locks, conditional `COPY` recovery and `MOVE` publication. No live remote SQLite session, background sync or stored WebDAV credential is introduced. Synthetic Debug/Release suites pass **1,074/1,074**, both Release builds pass without warnings and the UI verifier rendered **1,680** layouts. A real WebDAV server interoperability audit remains pending. Format 2 and `user_version=2` remain unchanged. [WebDAV support and limits](docs/WEBDAV_REMOTE_VAULTS.md) · [Phase 4 register](docs/audit/KEEPASS_PHASE_4_PLAN.md).

- Implement compare-first merge for three authenticated SQLite Format 2 copies in merged PR #266. The user selects a common base, source and destination; SQLitePass cannot prove the selected base’s ancestry. Native IDs, KeePass UUIDs, local revisions and KeePass DeletedObjects remain distinct. Independent changes apply automatically, while concurrent edits, recycle-bin moves, ambiguous UUIDs, icon collisions and invalid hierarchies are explicit conflicts. Absence never implies deletion. Decisions are kept in an encrypted, bounded root CustomData trace. After confirmation, snapshot stamps are rechecked, a verified recovery copy is created and all changes are applied to the destination in one authenticated transaction. There is no cross-file atomicity. Debug and Release pass **1,061/1,061**, both Release builds pass without warnings and the UI verifier rendered **1,620** layouts. Format 2 and `user_version=2` remain unchanged. [Merge guide](docs/MULTI_VAULT_MERGE.md) · [Phase 4 register](docs/audit/KEEPASS_PHASE_4_PLAN.md).

- Complete verified vault copy and recovery in PR #265 (code commits `16f7c78` and `95190f2`). The secondary backup copy is rechecked for SQLite integrity, vault identity and authentication before replacement. Recovery uses a private staging directory, authenticates the copied database and publishes it only after validation to a new unused path. Tests cover committed WAL data while an older reader is open, complete vault hierarchy and content, occupied destinations, simulated I/O failure, cancellation and abrupt process termination before publication. Debug and Release pass **1,044/1,044**, both Release builds pass with zero warnings and the UI verifier rendered **1,620** layouts. Format 2 remains unchanged. [Backup and recovery](docs/BACKUP_AND_RECOVERY.md) · [Phase 4 register](docs/audit/KEEPASS_PHASE_4_PLAN.md).

- Complete the per-vault external-change batch in merged PR #264. WPF and Avalonia recheck watcher notifications through authenticated snapshot reads, refresh only the affected session after an explicit choice, and retain dirty drafts when the user chooses to keep editing. Revision checks continue to reject stale writes. Integrity failures preserve the protected read-only state, and physical-file replacement locks only the affected session. Synthetic tests cover two-window isolation, benign timestamp changes, external revisions, integrity failures and replacement. Debug and Release pass **1,038/1,038**, both Release builds pass with zero warnings, and the UI verifier rendered **1,620** layouts. Existing Format 2 vaults need no migration. [Guide](docs/EXTERNAL_VAULT_CHANGES.md) · [Phase 4 register](docs/audit/KEEPASS_PHASE_4_PLAN.md).

- Complete the independent vault-session batch in PR #263. Avalonia and WPF keep separate authenticated sessions with per-window and global lock actions. Cross-process physical-file leases reject duplicate writers through aliases, including immediately after vault creation. Linux uses device, mount, inode and birth time, pinning the inode only where birth time is unavailable. Windows identities include creation time. A single active window owns the Auto-Type hotkey and direct-browser pipe. Global Auto-Type gathers candidates from unlocked sessions, displays each owning vault, requires an explicit selection when needed, then rechecks the target and selected session before credential use. The browser pipe remains single-owner and does not search other vaults. Existing Format 2 vaults need no migration. Debug and Release pass **1,031/1,031**, both Release builds pass with zero warnings and the UI verifier rendered **1,620** layouts. Both Linux x64 and Windows CI jobs passed on the two Verify runs. [Guide](docs/RECENT_VAULTS.md) · [Phase 4 register](docs/audit/KEEPASS_PHASE_4_PLAN.md).

- Reconcile the Phase 1–3 checklists and catalog subtotals after #261. Document the verified scope, pending external checks and [Phase 4 implementation order](docs/audit/KEEPASS_PHASE_4_PLAN.md). This documentation update leaves runtime behavior and the vault format unchanged.

- Complete the bounded KeePass Phase 2 interoperability contracts. KDBX import/export supports Argon2 v1.0 and v1.3 for both Argon2d and Argon2id, with the existing resource limits retained. Four synthetic round trips pass, and KeePass 2.61.1.0 opens a v1.0 export. All 45 file-based KeePass import profiles pass the KeePass 2.61.1 verifier, both XML profiles pass the independent exchange script, and the synthetic Windows UI Automation verifier passes. Residual product, hardware and format-specific checks are listed after the phase plan. [KDBX](docs/KDBX_INTEROPERABILITY.md) · [XML](docs/KEEPASS_XML_INTEROPERABILITY.md) · [import inventory](docs/KEEPASS_IMPORT_INVENTORY.md).

- Close the automated Phase 1 accessibility contract. Focus, selection, localized names, keyboard shortcuts, per-vault columns, and simulated contrast/DPI behavior are verified. The focused suite passes **19/19** and the UI verifier rendered **1,620** in-memory layouts. Live screen-reader and native operating-system checks remain in the final external-audit notes. [Guide](docs/KEYBOARD_ACCESSIBILITY.md).

- Add partial direct browser fill for the Avalonia client and Chromium-based Chrome/Edge on Windows and Linux. A Manifest V3 extension uses temporary active-tab access and a bounded native-messaging host. The app requires exact-origin entry selection and local confirmation, rechecks the current tab and entry revision in an authenticated read, fills only an unambiguous username/password pair and never submits. Locking the vault stops the app pipe. Browser-focused .NET tests pass **77/77**, extension tests **8/8**, and Debug/Release suites pass **1,020/1,020**. Installed-browser end-to-end, install/upgrade and other client/browser checks remain open. [Guide](docs/BROWSER_FORM_FILL.md).

- Reconcile the Phase 1 evidence for PRs #237 and #238. Verify that a custom icon referenced only by entry history remains protected from manual and age-based maintenance, survives KDBX/XML round trips, and returns when the revision is restored. Record the exact database-setting gaps separately from templates. Re-run focused suites for icons/templates (**17/17**), search/selection (**13/13**), and accessibility/localization (**19/19**), plus **1,620** simulated UI layouts. The full Debug suite passes **1,003/1,003**. Native assistive-technology and DPI checks remain pending. [Phase plan](docs/audit/KEEPASS_PHASES_1_3_PLAN.md).

- Preserve KeePass `PreviousParentGroup` through KDBX 3.1/4.0/4.1 and `QualityCheck=False` through KDBX 4.1, including history. Preserve per-item modification times for `Meta/CustomData` in KDBX 4.1 and reject downgrade exports that would discard these properties. Group/entry custom-data timestamps remain report-only because the KeePass 4.1 specification defines this timestamp under `Meta/CustomData`. KeePass 2.61.1.0 opens the synthetic round-trip fixture; the Debug suite passes **1,003/1,003** and existing Format 2 vaults require no migration. [KDBX interoperability](docs/KDBX_INTEROPERABILITY.md).

- Add KeePass per-vault master-key recommendation, required-change and one-time force settings to both desktop clients. Preserve the policy through KDBX/XML and clear one-time force only after a successful credential rotation. Serialize `MasterKeyChangeForceOnce` using KeePass's exact `True` text and verify that KeePass 2.61.1.0 reads it as enabled. Debug and Release pass **997/997**, both Release builds have zero warnings, and the UI verifier passes **1,620** layouts. Existing Format 2 vaults need no migration. [Vault defaults](docs/VAULT_DEFAULTS.md).

- Add a non-secret browser authorization broker bound to the authenticated entry and revision, with local confirmation, one-use tickets and current-tab checks. The direct-fill MVP is tracked separately and remains partial pending installed-browser verification. [Contract](docs/BROWSER_ORIGIN_CONTRACT.md).

- Add an offline, user-supplied UTC reference comparison for OTP, with bounded uncertainty and expired-sample detection. [OTP guide](docs/OTP.md).

- Verify native two-channel Auto-Type transfer and external clipboard replacement. Preserve Windows text and locale formats and release partially sent paste chords. [Auto-Type guide](docs/AUTOTYPE_ASSOCIATIONS.md).

- Add bounded KeePass import profiles, protected custom fields, KDB 1.x and verified-prefix KDBX recovery. Add user-reviewed Windows import for PassKeeper and Steganos. [Import inventory](docs/KEEPASS_IMPORT_INVENTORY.md).

- Bound report rendering, protect SQLite files from report replacement, and clean up spooler files after errors or cancellation. [Guide](docs/PRINT_REPORTS.md).

- Import active and recycled XML data in a single transaction. Preserve entry colors and usage timestamps, report unsupported XML properties and write DeletedObjects under Root. [Guide](docs/KEEPASS_XML_INTEROPERABILITY.md).

- Harden KDBX headers, KDF parameters and protected-value ordering. Add the 4.0 export profile, preserve inherited group rules and write deleted objects in the KeePass root section. Report unrepresented properties and historical attachment losses. [Guide](docs/KDBX_INTEROPERABILITY.md).

- Verify localized accessible names in five languages, workspace contrast and responsive columns. Record pending native accessibility checks. [Guide](docs/KEYBOARD_ACCESSIBILITY.md).

- Invalidate stale cross-page selections when the vault snapshot changes. Restore an explicitly updated HOTP row only after checking its revision. Add Ctrl+A selection in both clients. [Search guide](docs/ADVANCED_SEARCH.md).

- Preserve custom icons referenced only by entry history during maintenance and restore historical icons in both clients. Validate KDBX references on import and export. [Guide](docs/CUSTOM_ICONS.md).

- Add a Switch Vault action to both desktop clients. Lock and clear the current session before showing the next vault’s login. [Guide](docs/RECENT_VAULTS.md).

- Add recent-vault management to both login screens. Stage individual removals or a confirmed clear before saving local preferences, without accessing vault files. [Guide](docs/RECENT_VAULTS.md).

- Add group name, group path and entry UUID search fields to both clients. Match individual inherited tags in quick and advanced search, with KeePass interoperability checks. [Search guide](docs/ADVANCED_SEARCH.md).

- Resolve XPath searches through the current entry’s ancestor group chain. Match selected entry nodes and their descendants, and verify group queries against KeePass 2.61.1. [Search guide](docs/ADVANCED_SEARCH.md).

- Add KeePass `kp:matches` and `kp:string-compare` to bounded advanced XPath search, with culture options and inline validation in both clients. Bound document construction and clear search-only passwords from returned pages. [Search guide](docs/ADVANCED_SEARCH.md).

- Add KeePass-style quick search terms, exclusions, quoted phrases and `//regex//` to both clients. Reject invalid expressions inline and clear stale results. Search profiles validate the same syntax. [Search guide](docs/ADVANCED_SEARCH.md).

- Unify new-entry defaults across both desktop clients and enable WPF to manage named generator profiles. Give duplicates and template drafts fresh KeePass identities. Verify 688 tests, 1,560 headless layouts and the template reference with KeePass 2.61.1. [Templates](docs/ENTRY_TEMPLATES.md).

- Preserve deleted folder trees, including empty groups and metadata, and restore them from either desktop client. Keep KDBX system-group navigation and XML 2.x recycled hierarchy, exclude recycled subtrees from search and Auto-Type, and reject overdeep moves. Verify with 683 tests, 1,560 headless layouts and KeePass 2.61.1. Older clients may require a pre-upgrade backup. [Compatibility guide](docs/RECYCLE_HIERARCHY.md).

- Use the KeePass per-entry size estimate in new KDBX vaults. Preserve the size of sparse revisions and keep existing Format 2 vaults on their original policy. Both desktop clients identify the estimate. Verified with KeePass 2.61.1 on three producer files, 676 tests in each configuration and 1,560 headless layouts.

- Fix a KDBX round-trip that could reactivate deleted entries when recycling was disabled. Preserve root and recycle-bin metadata with revision checks. Tests cover invalid group references, protected import, empty and populated bins, and verification with KeePass 2.61.1. Debug and Release pass 671/671.

- Complete the Phase 0 fixture matrix with a KeePass 2.61.1 KDBX 4.1 file and shared checks for three KeePass-produced versions. The 661 tests include checks for preserved group and entry icons, protection flags and history after vault creation. Correct the catalog count for the adapters already introduced in #168.

- Add bounded Enpass JSON, Mozilla Bookmarks JSON and Firefox Password Exporter CSV importers to both desktop clients. Enpass preserves the original item and non-modeled fields as protected data; Mozilla bookmarks remain URL-only; encrypted/obfuscated Password Exporter exports are rejected. Focused tests pass **4/4**, the Debug suite target is **660/660**, and the atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add bounded Password Safe XML import to Core, WPF and Avalonia. Standard fields, dotted group paths, dates and source-specific fields are mapped explicitly; source commands are never executed, custom fields preserve their sensitivity marker, malformed XML/DTD, duplicate fields and oversized values fail before materialization. Focused tests pass **3/3**, the Debug suite passes **656/656**, and the atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add checked-in synthetic KeePass CSV and browser CSV fixtures. A two-case file-import regression exercises `VaultImportFormat.KeePassCsv` and `VaultImportFormat.BrowserCsv` through the bounded pipeline, verifying standard fields, URL, notes and the KeePass group path; the Debug suite target is **653/653**. The atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Align the checked-in KeePass 1.x XML fixture regression with its name: the test now copies the synthetic resource to a temporary file and exercises `ImportFromFileAsync`/`VaultImportFormat.KeePassXml1`, while retaining the bounded field, escaping, icon and expiry assertions. The suite count remains **651/651** and the atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add a file-based regression for the checked-in KeePass 2.x XML fixture produced by KeePass 2.61.1. The bounded pipeline now verifies the real fixture through a temporary file, including Unicode title, protected password, URL, tag and group path; the Debug suite target is **651/651**. The atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add checked-in synthetic CSV fixtures for LastPass, 1Password, Dashlane, Keeper and Norton Identity Safe. A five-case file-import regression routes every documented CSV adapter through the bounded registry path and verifies standard fields, group paths and protected unmapped data; the Debug suite target is **650/650**. The atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add a checked-in synthetic Bitwarden JSON export fixture. The bounded file import regression covers nested folders, login fields, a secondary URI, TOTP note retention, protected custom fields and unknown card data; the Debug suite target is **645/645**. The atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add a checked-in synthetic headerless 1PW / 1Password Pro TSV fixture. The explicit profile is exercised through the file path with fingerprint verification, positional mapping and protected retention of an unmapped source column; the focused regression and Debug suite target are **644/644**. The atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add a regression for plain-text report export. TXT output replaces an existing destination atomically, keeps literal text instead of HTML escaping, excludes passwords unless explicit consent selected them, and cleans the private temporary file. The focused report tests and Debug suite target are **643/643**; the atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add a checked-in plaintext KeePass 1.x XML fixture containing only synthetic values. The file-based regression covers nested group paths, XML escaping, standard fields, standard icons and expiry dates through the bounded importer; the focused test passes **1/1** and the Debug suite target is **642/642**. The atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add a checked-in encrypted KDBX 4.1 fixture covering file-based import of synthetic password, tag, attachment, history and Recycle Bin data. The fixture test does not expose the password; the Debug suite target is **641/641**, and the atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Preserve the KDBX outer-header `Comment` field for KDBX 3/4 through the authenticated Format 2 metadata payload. Strict UTF-8, a 16 KiB bounded length and control-character validation apply before storage/export; the import report and all supported localizations identify the preserved field. Focused KDBX/localization tests pass **19/19**; no schema migration is required and the atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Preserve KDBX 4 `PublicCustomData` VariantMap bytes opaquely across KDBX import/export and the authenticated Format 2 metadata payload. The boundary validates the bounded VariantMap before retaining it, rejects the field for KDBX 3 export, and zeroizes temporary buffers on success and failure. Focused KDBX/localization tests pass **35/35**; no schema migration is required and the atomic parity count remains **48 = 16 complete, 25 partial, 6 missing, 1 out of scope**.

- Add a bounded KeePass CodeWallet UTF-16LE TXT importer to Core, WPF and Avalonia. Standard fields and multiline continuations are mapped, unknown fields remain protected custom fields, and invalid encoding or oversized values are rejected before materialization. The Debug suite target is 637 tests.
- Add a bounded Norton Identity Safe CSV import adapter to Core, WPF and Avalonia. The official `url`, `username`, `password`, `name` and `group` columns map explicitly; unknown columns remain protected custom fields and invalid/ambiguous layouts fail before materialization. The Debug suite target is 634 tests.
- Preserve optional KeePass source UUIDs for KDBX groups, entries and the Recycle Bin in the authenticated Format 2 payload. KDBX export reuses the retained UUIDs and remaps navigation metadata; empty or duplicate UUIDs are rejected before materialization. SQLitePass internal IDs remain unchanged and existing vaults require no migration. The Debug suite passes 633 tests.

- KeePass interoperability verification now covers the same rich synthetic KDBX scenario with real KeePass 2.61.1.0 and 2.60.0.0 in both directions. Groups, protected fields, attachments, history, Recycle Bin, tags, dates and Auto-Type pass without secret output; the phase-2 multi-version checklist item is closed while the broader KDBX atomic catalog item remains partial for unmodeled properties.

- Defined a Core-only browser native-messaging framing prerequisite: version-1 little-endian length-prefixed UTF-8 JSON, bounded envelope fields, non-secret payload objects and an allowlist for `hello`, `authorize` and `error` only. Truncated, oversized, invalid and credential-bearing frames fail closed; no extension, native host, permission or credential delivery was added. Focused tests pass **8/8**, the Debug suite target is **631/631**, and the atomic parity count remains **48 = 16 complete, 25 partial, 6 missing and 1 out of scope**.

- KeePass XML 2.x export/import now preserves Recycle Bin entries: exports include the `RecycleBinUUID` group, and imports stage its entries into the protected SQLitePass Recycle Bin without activating them or recreating child groups. XML 1.x remains active-entry-only; focused XML tests pass **5/5** and the full Debug suite remains **631/631**.

- Added `scripts/Verify-KeePassRealInterop.ps1` and `SQLitePass.InteropVerifier` for reproducible real-KeePass boundary checks. The harness uses KeePass 2.x `KeePassLib` for the Windows-side open/export path and SQLitePass Core for the reverse import path, checks the rich payload contract without logging secrets, and records the installed KeePass version. The local run passed with KeePass **2.61.1.0** and synthetic data; more KeePass versions remain required before the parity gate can close.

- Closed the phase-0 bidirectional round-trip criterion with the real-KeePass harness: SQLitePass → KDBX → KeePass and KeePass → KDBX → SQLitePass both pass for the installed KeePass 2.61.1.0 / KeePass 2.62 fixture combination. The phase-2 multi-version gate remains open and the atomic catalog count stays **48 = 16 complete, 25 partial, 6 missing and 1 out of scope**, without complexity or impact weighting.

- WPF now restores and saves the six entry-grid column widths per vault UUID, with finite-positive normalization, debounced local settings writes and a close-time flush. This completes the local column-preference behavior shared with Avalonia; the Debug suite passes **618/618** and the atomic catalog count remains **48 = 16 complete, 25 partial, 6 missing and 1 out of scope**.

- Avalonia now registers global Auto-Type `Ctrl+Alt+A` on local Linux X11 sessions as well as Windows. The X11 listener accepts only the expected modifier state, rejects remote/absent displays, cleans up its grab deterministically and leaves entry-triggered Auto-Type as the fallback; targeted state tests pass **5/5**, the Debug suite passes **623/623**, and the atomic catalog count remains **48 = 16 complete, 25 partial, 6 missing and 1 out of scope**.

- Preserve bounded KeePass `DeletedObjects` tombstones in authenticated Format 2 metadata and KDBX 3/4. KeePass XML export now writes the root-level section and XML import exposes it for review; duplicate/invalid/oversized tombstones are rejected before materialization. No schema migration is required and the atomic parity count remains **48 = 16 complete, 25 partial, 6 missing and 1 out of scope**.

- Preserve bounded KeePass global `Meta/CustomData` key/value pairs in encrypted Format 2, KDBX 3/4 and KeePass XML. Import, export and authenticated storage writes share the duplicate/control-character/size limits; XML import exposes source metadata for review without overwriting an existing vault. Targeted KDBX/XML regressions pass **32/32** and the Debug suite remains **614/614**; no schema migration is required.

- Preserve bounded KeePass group `CustomData` key/value pairs for root and active groups in encrypted Format 2, KDBX 3/4 and KeePass XML. Import, export and authenticated storage writes validate the same duplicate/control-character/size limits as entry CustomData; existing tests remain **614/614** and no schema migration is required.

- Preserve bounded KeePass entry `CustomData` key/value pairs in encrypted Format 2, KDBX 3/4 and KeePass XML. Duplicate keys, control characters and oversized values are rejected before materialization; existing vaults require no schema migration, targeted KDBX/XML regressions pass **32/32**, and the Debug suite passes **614/614**.

- KDBX import now preserves deleted entries by placing them in the protected SQLitePass recycle bin of a newly created vault. Entries remain inactive, child groups under the source recycle bin are intentionally flattened into the system recycle bin, and the previous unsupported-loss report is removed; targeted KDBX import tests pass **15/15**.

- KDBX import/export now preserves KeePass `RecycleBinEnabled` in optional authenticated Format 2 metadata. Legacy vaults retain the previous fallback behavior, while an explicit disabled value exports `RecycleBinEnabled=False` and an empty `RecycleBinUuid`; targeted KDBX regressions pass **27/27**.

- KDBX import staging no longer emits the generic `KdbxUnsupportedDatabaseMetadata` loss for metadata already modeled and validated by SQLitePass. The report now keeps only actual bounded losses, with a regression test covering the false-positive path.

- Completed the supported entry batch-editing contract across WPF and Avalonia: standard fields, alternate URL, tags, colors, KeePass protection markers, icons, Auto-Type, window associations, expiry and exact-key custom fields. Core validation, revision checks, selective snapshots and attachment/history preservation are covered by existing Core/Avalonia tests; attachments and history remain intentionally outside batch editing.

- WPF and Avalonia now expose timed, fail-closed copy actions for the selected entry's title, username, password, URL and notes. The actions reuse the existing native clipboard privacy and ownership lease, while OTP, generator and Auto-Type clipboard flows remain separate. The UI regression uses synthetic values only; no SQLite Format 2 change is required.

- Added an explicit WPF/Avalonia import profile for legacy 1PW / 1Password Pro tab-delimited, headerless exports. The profile applies KeePass's documented tab/quoted/no-header settings and requires an explicit mapping for every column; it never guesses the source field order. Format 2 and existing generic/external CSV contracts remain unchanged.

- WPF and Avalonia now allow setting or clearing the existing group expiry date in the batch group editor. The Core validates and applies only explicitly selected properties through the existing atomic, revision-checked save; the full Debug suite remains **610/610**.

- KeePass XML import now exposes bounded source `Meta` data for review without overwriting destination-global metadata; invalid global values fail before entry materialization. XML export preserves the same modeled metadata, and the full Debug suite at that batch was **610/610**.

- KeePass CSV export now has an explicit opt-in SQLitePass extension column, `SQLitePassCustomFields`, preserving bounded custom-field values and protection markers on reimport. Existing CSV output remains byte-compatible by default; malformed, duplicate, reserved or oversized payloads fail before mutation. WPF and Avalonia expose the option, and the full Debug suite target is **610/610**.

- Complete KeePass XML group presentation round-trip for `IsExpanded`; absent XML values retain the backward-compatible expanded default. Targeted XML tests pass **4/4** and the full suite target remains **606/606**.

- Complete KeePass XML group presentation round-trip for standard icon indices. `Icon` and the writer-compatible `IconID` are accepted only in the bounded 0–68 range; malformed values fail as import validation. Targeted XML tests pass **4/4** and the full suite target remains **606/606**.

- Preserve bounded KeePass sibling order when KDBX/XML import plans create groups. Existing destination groups remain unchanged, and the optional `VaultImportGroup.SortOrder` field keeps older callers compatible. Targeted import tests pass **15/15**; the full suite target remains **606/606**.

- Preserve KeePass root-group times during KDBX new-vault imports and retain all group times when XML import plans are copied into UI transfer payloads. The additive Format 2 fields remain backward-compatible; `SaveGroupAsync` now has an optional `preserveUpdatedAt` flag for faithful interchange writes. Targeted KDBX/XML tests pass **31/31** and the full suite remains **606/606**.

- Preserve KeePass group secondary times and usage metadata: KDBX/XML now round-trip `LastAccessTime`, `ExpiryTime`/`Expires`, `UsageCount` and `LocationChanged` through additive Format 2 fields. Negative usage counts fail closed and existing destination groups are not silently overwritten; the full suite remains **606/606** tests.

- Align KDBX import reporting with the supported Auto-Type reference contract: string values containing valid KeePass `{REF:...}` placeholders are preserved without the obsolete `KdbxUnsupportedKeePassReferences` loss report. Malformed, cyclic or unresolved references still fail during bounded Auto-Type preparation; the full suite remains **606/606** tests.

- WPF and Avalonia now allow editing bounded group tags in the single-group and batch editors. Core validation rejects oversized/control-character input before the existing atomic revision-checked save, while unselected batch groups/properties remain unchanged. The full Debug suite passes **606/606** tests; no SQLite Format 2 migration is required. See [group notes and tags](docs/GROUP_NOTES.md).

- Preserve bounded KeePass 4.1 group tags through the encrypted SQLitePass group payload and KDBX/XML boundaries. Exact tag filtering includes inherited parent-group tags; KDBX 3.x fails closed instead of silently discarding tags. The full suite target is **605/605** tests; no schema migration is required.

- Tighten KDBX group icon validation to the supported 0–68 range and remove the obsolete unsupported-data report for standard icons now preserved by import. The full suite remains **604/604** tests.

- Preserve KeePass group `IconId` and `IsExpanded` during KDBX import for newly created groups, while retaining the existing export mapping and avoiding silent overwrites of existing destination groups. The full suite remains **604/604** tests; no schema or UI change is required.

- Preserve KeePass KDBX `LastSelectedEntry` and `LastTopVisibleEntry` through optional authenticated Format 2 metadata. Import uses transient source UUIDs only for source-to-destination mapping, while the vault stores authenticated SQLitePass entry IDs and export validates them. The full suite remains **604/604** tests; no schema or UI change is required.

- Preserve KeePass KDBX `LastSelectedGroup` and `LastTopVisibleGroup` through optional authenticated Format 2 metadata. Imports remap active source paths into the new vault and reject ambiguous or recycle-bin destinations; exports validate stable group IDs. The full suite remains **604/604** tests and no schema or UI change is required.

- Preserve KeePass KDBX `DatabaseNameChanged`, `DatabaseDescriptionChanged` and KDBX 4 `SettingsChanged` through optional authenticated Format 2 metadata. Import/export tests cover independent reopen and reimport; legacy payloads remain compatible and no schema or UI change is required. The full suite remains **603/603** tests.

- Preserve the KDBX `MaintenanceHistoryDays` and database `Color` metadata values through optional authenticated Format 2 metadata and KDBX 3/4 import/export. Non-negative maintenance days and empty/`#RRGGBB` colors are validated before writes; KDBX round-trip tests cover preservation and invalid input. The full suite remains **603/603** tests and no schema migration or UI change is required.

- Preserve four additional KeePass KDBX metadata values: `DefaultUserNameChanged`, `RecycleBinChanged`, `EntryTemplatesGroupChanged` and `MasterKeyChangeForce`. They are stored as optional authenticated Format 2 metadata, round-trip through KDBX 3/4, preserve the KeePass `-1` sentinel and reject invalid force values before writes. The full suite remains **603/603** tests; no schema migration or UI change is required.

- Complete the KDBX 3.1 protected binary write path: emit the KeePass `Protected` marker, encrypt protected metadata binaries in stream order and retain compression for plain binaries. Export tests verify both forms after reopen and reimport; the full suite remains **603/603** tests.

- Fix bounded KDBX 3 import of KeePass-protected metadata binaries: decrypt the binary pool before protected strings, preserve its protection flag and verify the real KeePass 2.62 fixture with attachment and history. The full suite remains **603/603** tests.

- Harden the bounded Bitwarden JSON importer: reconstruct nested folders, reject duplicate/cyclic/missing-parent graphs, and preserve additional URIs, source type, card/identity properties and original JSON as protected custom fields. The full suite passes **603/603** tests.

- Refresh the encrypted KeePass 2.62 producer fixtures with synthetic group metadata, tags, Auto-Type, a protected attachment and history for KDBX 4.0 and KDBX 3.1. No real credentials are used and the full suite remains **603/603**.

- Add a bounded Keeper CSV adapter to both desktop clients. The documented Folder, Title, Login, Password, Website Address and Notes columns are mapped explicitly, while Shared Folder and custom source data remain protected custom fields. The full suite passes **601/601** tests. See [external import adapters](docs/EXTERNAL_IMPORT_ADAPTERS.md).

- Add a bounded Dashlane CSV adapter to both desktop clients. The documented `name`, `username`, `password`, `url`, `note` and `collections` fields are mapped explicitly; `otpSecret`, item type and other unsupported columns remain protected custom fields. The full suite passes **600/600** tests. See [external import adapters](docs/EXTERNAL_IMPORT_ADAPTERS.md).

- Extend the reusable bounded external-import adapter registry for LastPass CSV and modern 1Password CSV. The native 1Password `tags` column is mapped, while OTP, favorite/archived state and other unsupported columns remain protected custom fields; oversized custom headers and ambiguous/incomplete CSV headers fail before vault mutation. The full suite passes **599/599** tests. The legacy headerless 1PW/1Password Pro tab export remains explicitly unsupported because its public specification does not define a stable field order. See [external import adapters](docs/EXTERNAL_IMPORT_ADAPTERS.md).

## [Unreleased]

- KeePass-compatible CSV export now offers optional Group, URL and Notes columns in WPF and Avalonia while keeping Title, Username and Password required. The Core/file APIs retain the legacy all-column default, atomic staging and plaintext-export warning; no SQLite Format 2 migration is required. The regression suite is **593/593**. See [data protection](docs/DATA_PROTECTION.md).

- WPF and Avalonia group batch editing can now explicitly rename selected non-system groups. Names are trimmed and bounded by the Core before the existing revision-checked atomic save; no SQLite Format 2 migration is required and the regression suite remains **591/591**.

- Batch custom-field editing in WPF and Avalonia can now explicitly apply the KeePass protection marker to existing matching fields. The default preserves existing markers, while new fields retain the protected-by-default behavior; history, revision checks and atomic saves are unchanged. The regression suite is **591/591**.

- WPF and Avalonia group batch editing now applies the KeePass-compatible expanded/collapsed state to selected non-system groups. The explicit property is validated before the existing revision-checked atomic save; no SQLite Format 2 migration is required and the regression suite remains **590/590**.

- Auto-Type sequences and window filters now support KeePass browser path placeholders `{EDGE}`, `{FIREFOX}`, `{GOOGLECHROME}`, `{INTERNETEXPLORER}`, `{OPERA}` and `{SAFARI}`. Resolution is limited to known local executable paths and PATH entries, returns empty text when unavailable, and never starts a process or delivers credentials. The SQLite Format 2 contract is unchanged; the regression suite is **590/590**. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Auto-Type sequences and window filters now support KeePass `{GROUP_SEL}`, `{GROUP_SEL_PATH}` and `{GROUP_SEL_NOTES}`. SQLitePass resolves them from the authenticated direct-group context of the selected entry, without a second vault scan or process access; the SQLite Format 2 contract is unchanged. The regression suite is **589/589**. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- The Core KDBX export contract now accepts additive export profiles for KDBX 3.1 with AES-KDF and KeePass-compatible Salsa20 protected streams, plus explicit KDBX 4.1 cipher/KDF settings. The historical KDBX 4.1 ChaCha20/Argon2id profile remains the default; unsafe ranges and incompatible KDF/format combinations fail before output. The regression suite is **588/588**. See [data protection](docs/DATA_PROTECTION.md).

- WPF and Avalonia batch entry editing now sets KeePass per-entry `ProtectInMemory` markers for Title, UserName, Password, URL and Notes. Unknown bit flags are rejected before mutation, existing history/revision semantics are preserved and SQLitePass encryption remains independent; no Format 2 migration is required. The regression suite is **586/586**. See [batch entry operations](docs/BATCH_ENTRY_OPERATIONS.md).

- WPF and Avalonia batch entry editing now applies or clears KeePass foreground and background colors for selected entries. Values are limited to empty or `#RRGGBB`; Core validation runs before mutation, unchanged entries receive no history snapshot, and no SQLite Format 2 migration is required. The regression suite is **585/585**. See [batch entry operations](docs/BATCH_ENTRY_OPERATIONS.md).

- WPF and Avalonia batch entry editing now replaces the complete Auto-Type window-association list for selected entries. Existing bounded filter and sequence validation runs before mutation, and Core assigns deep copies while preserving history only for changed entries and using the existing revision-checked atomic save. No SQLite Format 2 migration is required; the regression suite is **584/584**. See [batch entry operations](docs/BATCH_ENTRY_OPERATIONS.md).

- WPF and Avalonia batch entry editing now applies a selected custom icon UUID from the authenticated icon catalog, including an explicit **None** choice that clears the reference. Core creates history snapshots only for changed entries and reuses the existing revision-checked atomic save; no SQLite Format 2 migration is required. The regression suite is **583/583**. See [batch entry operations](docs/BATCH_ENTRY_OPERATIONS.md).

- KeePass XML import/export now preserves per-entry `ProtectInMemory` markers for the five standard fields and emits the configured global `MemoryProtection` defaults. Missing markers retain the legacy Password-only export behavior; malformed boolean markers are rejected as input, and no SQLite Format 2 migration is required. The regression suite is **582/582**.

- Add KeePass-shaped bounded XPath 1.0 advanced search to WPF and Avalonia. Expressions run against the current entry and direct group in an in-memory synthetic XML context with no external resolver or `kp:*` extension; syntax and document-size limits fail as input validation. Sensitive projection data is cleared before results leave the authenticated read transaction. No SQLite schema migration is required; the full suite passes 581 tests. See [advanced-search usage and limits](docs/ADVANCED_SEARCH.md).

- Extend advanced search with explicit attachment-name, bounded UTF-8 attachment-content and entry-history fields in WPF and Avalonia. Search-only attachment/history data is projected only when selected, cleared before results leave the authenticated read transaction, and never changes the vault schema or Format 2 payload. Release verification now covers 579 tests. See [advanced-search usage and limits](docs/ADVANCED_SEARCH.md).

- Add bounded named advanced-search profiles to the WPF and Avalonia filter toolbars. Profiles persist locally with search text/options, tag, expiry and sorting, are validated and deduplicated before storage, and never enter the vault or KDBX/XML exchange. No SQLite schema migration is required; the full suite passes 578 tests. See [advanced-search usage and limits](docs/ADVANCED_SEARCH.md).

- Preserve KeePass KDBX database provenance metadata `Generator`, `MasterKeyChanged` and `MasterKeyChangeRec` in optional Format 2 metadata and KDBX 3/4 import/export. The KeePass `-1` change-count sentinel remains valid; values below it and oversized generator names fail before authenticated writes. No schema migration or UI change is required; release verification remains 577 tests. See [the data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md).

- Preserve KeePass KDBX group creation and modification dates during staged import, applying them only to newly created destination groups. Existing destination groups are not overwritten; no schema migration or UI change is required. Release verification remains 577 tests.

- Preserve KeePass KDBX `Protected` markers for the five standard entry strings in an optional Format 2 field and on KDBX import/export. Existing vaults retain the legacy export default when the new field is absent; SQLitePass encryption remains independent. Release verification remains 577 tests. See [the data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md).

- Preserve KeePass KDBX `MemoryProtection` defaults for Title, UserName, Password, URL and Notes in optional Format 2 metadata and KDBX 3/4 import/export. Invalid flag combinations fail before authenticated writes; no schema migration or UI change is required. Release verification remains 577 tests. See [the data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md).

- Preserve KeePass KDBX entry `UsageCount` and `LocationChanged` in the optional SQLite Format 2 payload and import/export boundary. Negative usage counts are rejected and SQLitePass does not increment the imported values implicitly. No schema migration or UI change is required; release verification remains 577 tests.

- Preserve KeePass KDBX attachment `IsProtected` flags in the optional SQLite Format 2 payload and KDBX 4 binary pool, including distinct handling for identical bytes with different protection flags. Binary-specific dates remain unsupported; no SQLite schema migration or UI change is required. Release verification remains 577 tests. See [the data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md).

- Preserve KeePass entry foreground and background colors in the encrypted SQLite payload and KDBX import/export. Only empty values or bounded `#RRGGBB` colors are accepted; malformed KDBX input is rejected before it becomes stored data. Existing Format 2 vaults require no migration. Release verification remains 577 tests. See [the data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md).

- Add deterministic KeePass Auto-Type environment placeholders `{ENV_APPDATA}`, `{ENV_LOCALAPPDATA}`, `{ENV_PROGRAMFILES}`, `{ENV_USERPROFILE}` and `{ENV_WINDIR}`. Values come only from bounded local folder/environment context, missing values expand to empty text, the existing `ProgramFiles(x86)` fallback remains, and no vault data or process execution is involved. Release verification covers 576 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Document the formal `PwEntry`/`PwGroup`/metadata-to-KDBX contract matrix, including bounded fields, unknown KeePass properties and controlled-loss report codes. Expand the generated KDBX 3.1 fixture with metadata, custom icon, group rules, tags, Auto-Type, attachment and history coverage; the independent KeePass 2.62 KDBX 4.0 fixture remains conservative until it can be regenerated with KeePass. Release verification remains 575 tests. See [the data contract matrix](docs/audit/KEEPASS_DATA_CONTRACT_MATRIX.md) and [the parity roadmap](docs/audit/KEEPASS_PARITY.md#fase-0--inventario-e-contratti-dati).

- Detect external SQLite vault changes in WPF and Avalonia by checking an authenticated snapshot after debounced notifications for the database and WAL/SHM artifacts. Offer an explicit reload without silent overwrite or automatic merge; existing revision checks remain the write guard. No SQLite Format 2 migration is required. Release verification covers 575 tests. See [external vault changes](docs/EXTERNAL_VAULT_CHANGES.md).

- Add KeePass Auto-Type `{CMD}` as a bounded direct-process step. Only absolute executables in the local allowlist can run; WPF and Avalonia require explicit confirmation and use `M=C` without a shell. `M=S`, `V`, documents, relative paths and unallowlisted files fail closed. `O`, `W`, `WS`, output size, cancellation, timeout and target re-checks are validated, and no SQLite Format 2 migration is required. Release verification covers 574 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Add KeePass Auto-Type `{PASSWORD_ENC}` as a deferred sequence step. Windows UI adapters produce KeePass-compatible current-user DPAPI/Base64 output with the fixed domain-separation tag; the value stays transient, plaintext is never typed, and unsupported systems/adapters fail closed. Release verification covers 571 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Add KeePass Auto-Type clipboard placeholders `{CLIPBOARD}` and `{CLIPBOARD-SET:/Text/}` for sequences. Reads are deferred and fail closed when no adapter is available; writes use the existing WPF/Avalonia timed-clear clipboard policy, never enter the typed output and are cleared from transient Core steps. Release verification covers 568 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Add KeePass Auto-Type `{PICKFIELD}`. Avalonia and legacy WPF present standard and custom field labels without exposing their values to the picker; Core validates the returned field ID, clears the transient value and re-checks the original target window/process before typing resumes. Release verification covers 566 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Add KeePass Auto-Type `{PICKCHARS}` with standard/custom field selection, bounded count, `ID` reuse, `Hide`, `Conv=D`, `Conv-Offset` and `Conv-Fmt`. Avalonia and legacy WPF use an explicit modal picker; the selected value is held in clearable temporary buffers and the original target window/process must be re-confirmed before typing resumes. Release verification covers 563 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Add KeePass Auto-Type `{NEWPASSWORD}` for sequence-only generation. It resolves the configured new-entry profile, a named local profile, a password-derived profile (`~`) or a bounded `#` pattern with optional random permutation, and evaluates once per Auto-Type sequence so repeated placeholders agree. Generated values remain transient and do not mutate the vault. Release verification covers 559 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Add KeePass Auto-Type database placeholders `{DB_PATH}`, `{DB_DIR}`, `{DB_NAME}`, `{DB_BASENAME}` and `{DB_EXT}`. Resolve them from the authenticated storage context without serializing the path, opening files or exposing vault content; missing context produces empty text. Release verification covers 556 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Add deterministic KeePass Auto-Type environment placeholders `{APPDIR}`, `{ENV_DIRSEP}` and `{ENV_PROGRAMFILES_X86}`. Values come only from the local application/platform context, with a `ProgramFiles` fallback, and do not read vault data or launch processes. Release verification covers 555 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Support the deterministic KeePass `{C:Comment}` Auto-Type placeholder in sequences, window filters and supported templates. Comments are removed during compilation and unterminated forms fail input validation before execution; no clipboard, process or SQLite Format 2 change is involved. Release verification covers 554 tests. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Harden Auto-Type window-association editing in WPF and Avalonia. Both dialogs now validate bounded filters and each draft sequence before accepting changes, while Core validation leaves the stored association list untouched. Invalid user syntax remains an input-validation failure; no SQLite Format 2 migration is required. Release verification covers 552 tests and the WPF verifier rendered 1,560 synthetic cases. See [Auto-Type syntax and limits](docs/AUTOTYPE_ASSOCIATIONS.md).

- Add group batch editing to WPF and Avalonia. Users select non-system groups and explicitly apply standard icon indices, custom icons, default Auto-Type sequences, inherited Auto-Type/search rules and group notes; unchecked properties remain unchanged. Core validation covers icon, sequence and note bounds, and `SaveGroupsBatchAsync` keeps the revision-checked atomic write. Release verification covers 550 tests and the WPF verifier rendered 1,500 synthetic cases.

- Complete custom-icon catalog maintenance in WPF and Avalonia. The authenticated inventory shows reference counts without projecting entry secrets; users can explicitly remove selected unreferenced icons or prune by UTC age, with confirmation and an automatic `pre-custom-icon-maintenance-*` recovery copy before each atomic write. Referenced, recent and undated icons remain protected. Release verification covers 548 tests and the WPF UI verifier rendered 1,440 synthetic cases. See [custom icon limits](docs/CUSTOM_ICONS.md).

- Add bounded custom-icon catalog exchange to KeePass 2.x XML import/export. Preserve UUIDs, names, timestamps, image bytes, group/entry references and history references; merge the catalog atomically, accept exact collisions and reject conflicting UUID reuse, dangling references, duplicate UUIDs and oversized data. XML 1.x remains intentionally unchanged, and no SQLite Format 2 migration is required. Release verification covers 547 tests. See [custom icon limits](docs/CUSTOM_ICONS.md).

- Add authenticated custom-icon catalog maintenance APIs. Inspect reference counts without projecting entry secrets, remove only explicitly selected unreferenced icons, and prune unreferenced icons by a UTC modification-time cutoff. Referenced icons and icons without a timestamp are retained; cleanup is atomic and clears temporary buffers. No SQLite Format 2 migration or destructive desktop command is added yet. Release verification covers 544 tests. See [custom icon limits](docs/CUSTOM_ICONS.md).

- Complete the custom-icon desktop UI gate in WPF and Avalonia. Entry and group editors can assign existing catalog UUIDs; the tree and entry grid render only bounded, dimension-checked images and fall back to neutral synthetic icons on invalid data. Existing Format 2 vaults require no migration. XML custom-icon exchange and selective catalog maintenance remain explicitly open. Release verification covers 543 tests. See [custom icon limits](docs/CUSTOM_ICONS.md).

- Add a Core-only browser-fill authorization boundary. Require exact extension and canonical-origin allowlists, protocol version, positive and unchanged tab id, bounded UTC request age, current-page origin recheck and explicit user confirmation. Return only a decision and reason; do not add browser transport, permissions, listeners, vault access or credential delivery. Release verification covers 536 tests. See [browser origin and authorization limits](docs/BROWSER_ORIGIN_CONTRACT.md).

- Extend WPF and Avalonia batch entry editing with URL overrides, standard KeePass icon indices and the existing KeePass Auto-Type modifier, Enter-alias and two-channel options. Explicit apply controls preserve mixed values, changed-entry history and revision-checked atomic saves; icon indices are limited to 0–68 and URL overrides use the existing template length limit. Existing Format 2 vaults require no migration. Release verification covers 537 tests. See [batch editing usage and limits](docs/BATCH_ENTRY_OPERATIONS.md).

- Add an explicit WPF `DataGridColumnHeader` automation-name binding so localized entry-grid headers are exposed to screen readers and automation peers, matching the Avalonia workspace contract. Leave vault data, search grammar and keyboard behavior unchanged.

- Add KeePass 1.x XML export to the WPF and Avalonia interfaces. Preserve standard plaintext fields, group paths, UUIDs, dates, expiry and standard icons, omit Recycle Bin and KeePass 2.x-only data, validate XML-safe input and use a bounded private atomic temporary file. Release verification now covers 512 tests; the SQLite vault format and KeePass 2.x XML flow remain unchanged.

- Add the window-local `Ctrl+F` shortcut to focus and select the entry search box in unlocked WPF and Avalonia vaults. Keep query execution, protected values, storage and existing keyboard commands unchanged.

- Add localized accessibility names to the Avalonia workspace search box, search/filter actions and sortable entry-column headers. Keep the search action scope-aware and leave vault data, search grammar and keyboard behavior unchanged.

- Add an explicit UTC clock-synchronization warning to the TOTP setup and live-code dialogs. SQLitePass does not contact an external time service or change the OTP generation contract.

- Add KeePass 1.x XML import to the WPF and Avalonia interfaces. Map standard fields, group paths, UUIDs, dates, expiry and standard icons with bounded UTF-8/DTD-safe parsing; reject malformed identifiers and excessive structure. Custom fields, attachments, Auto-Type and history are not represented by this plaintext format. Keep the SQLite vault format and existing KeePass 2.x XML flow unchanged; release verification covers 509 tests.

- Add TXT and HTML report export beside printing. Export reuses the authenticated scopes, field selection, detailed/table layouts, plaintext warning and private atomic temporary-file handling; existing CSV/XML/KDBX contracts are unchanged.

- Extend KeePass-compatible password quality estimation from 256 to 1,024 UTF-16 code units, matching the Core generator maximum. Keep the 500 ms estimator budget and leave longer values unestimated.

- Add vault printing in WPF and Avalonia with authenticated report rendering, database/group/selected-entry scopes, table or detailed layout, selectable fields and a read-only preview. Passwords require an explicit clear-text warning and confirmation. WPF uses the native print dialog; Avalonia uses the system spooler with a private temporary file and no user-controlled command execution. [Print report limits](docs/PRINT_REPORTS.md)

- Add external entry-field drag-and-drop on Windows and Linux desktop builds for title, user name, URL and notes. Require an explicit temporary password reveal before exporting a password payload, preserve existing drag-to-group moves, and document that receiving applications may retain dragged plain text. No vault schema or process-launch behavior changes.

- Add KeePass `{BEEP X Y}` Auto-Type support on Windows with validated frequency/duration limits and a bounded total duration. Unsupported adapters reject the command without invoking external processes.

- Add KeePass `{APPACTIVATE WindowTitle}` Auto-Type support on Windows. Match an exact window title case-insensitively, bound the title input and update focus/process checks after activation without launching commands or processes.

- Add KeePass `{VKEY X [F]}` Auto-Type commands with bounded decimal virtual-key codes, extended/non-extended hints and balanced key down/up events. Reject conflicting flags, direct modifier keys, unbalanced holds and malformed input; release held keys on cancellation where the platform supports it.

- Add KeePass `{CLEARFIELD}` Auto-Type support. The command selects all text in the focused edit control with Ctrl+A and clears it with Backspace, reusing the existing input and focus checks. Reject malformed forms and external modifier combinations; existing Format 2 vaults require no migration.

- Add configurable local URL scheme overrides in both desktop settings dialogs. Support `{BASE}` components, entry-override precedence and confirmed HTTP/HTTPS destinations. Disabled rules remain editable. Do not store credentials in the settings.

- Resolve URL override field references and group placeholders in the same authenticated snapshot as the entry. Invalid templates leave vault integrity state unchanged.

- Add per-entry URL overrides in WPF and Avalonia, preserve them through KDBX/XML and history, and resolve supported KeePass placeholders for confirmed HTTP/HTTPS destinations. Reject unsupported schemes and templates. Existing Format 2 vaults need no migration.

- Preserve inherited Auto-Type sequences in KDBX/XML exports by writing entry overrides when legacy literal keys require KeePass escaping. Group defaults and entries already using matching syntax retain inheritance.

- Add an independent per-entry option to interpret unescaped `~` as Enter. KeePass imports enable it, while existing entries retain literal tildes. Escape legacy literal tildes in KDBX/XML entry exports and preserve `{~}` as literal text.
- Add opt-in KeePass Auto-Type Shift, Ctrl and Alt modifiers, combinations and nested groups. Enable the syntax on KeePass import and escape legacy literal modifiers when exporting entry sequences. Preserve existing Format 2 behavior and validate native keyboard layouts before modified input.
- Add KeePass {DELAY=X} to configure the interval between subsequent Auto-Type key presses, alongside the existing {DELAY X} one-time wait. Apply the setting to following text, special keys and repeats. Limit a single key interval to 10 seconds and additional configured sequence waiting to 30 seconds. Preserve the existing default delay and Format 2 vault behavior.
- Add KeePass Auto-Type special-key codes for navigation, editing, function and numeric-keypad keys, including documented aliases. Support case-insensitive key names, bounded repeats such as `{TAB 5}`, and escaped special characters such as `{{}` and `{}}`. Keep existing literal `~` sequences unchanged and preserve Format 2 vaults without migration.
- Extend KeePass two-channel Auto-Type to Linux X11 and XWayland. Require an empty `CLIPBOARD` selection and no detected clipboard manager, add the KDE sensitive-data hint, verify selection ownership and the in-process transfer identity, and clear the temporary selection only while the lease remains valid. Use normal keyboard typing when the clipboard session cannot start. Document the X11 race between the initial empty check and assigning the selection, plus the lack of native Wayland support. Verify the synthetic destination text and empty final selection in the isolated XWayland desktop.
- Add KeePass two-channel Auto-Type obfuscation through the per-entry `DataTransferObfuscation` flag. WPF and Avalonia expose the option on Windows. The transport interleaves safe text fragments between clipboard paste and keyboard input, applies Windows clipboard privacy metadata, clears transient fragments and restores the prior plain-text clipboard only while its lease remains valid. Unsupported, busy or replaced clipboard state detected before paste falls back to regular typing. A lease change during paste aborts the remaining Auto-Type sequence without overwriting a newer clipboard value. Persist and round-trip the setting through encrypted SQLite entry payloads, KDBX and KeePass XML. Existing Format 2 vaults remain compatible without migration. Both Release solutions built without warnings or errors, all 472 tests passed, and the WPF verifier rendered 1,380 layout cases.
- Add KeePass `{REF:<WantedField>@<SearchIn>:<Text>}` references to Auto-Type sequences and window filters. Resolve standard fields across entries and allow `O` searches over custom-field names and values while keeping custom fields unavailable as return values. Apply KeePass-style simple terms, phrases and exclusions, with stable SQLite row-order first-match selection. Prepare the confirmed sequence and references in one authenticated snapshot, clear temporary records, and reject malformed, cyclic or unresolved references before input is sent. Preserve existing vaults without migration. Align the release-artifact verifier with the 467-test suite. Shared and legacy WPF Release builds passed without warnings or errors, all 467 tests passed, and the WPF layout verifier rendered 1,380 cases.
- Compile Auto-Type environment variables and KeePass `{T-CONV}` and `{T-REPLACE-RX}` placeholders in sequences and window-match text. Support case conversion, Base64, hexadecimal, URI escaping/unescaping and raw text, including nested placeholder parameters. Bound regex replacements to 100 ms and expanded text to 4,096 UTF-16 code units. Preserve undefined environment variables and existing vaults. Align the release-artifact verifier with the 463-test suite. Shared and legacy WPF Release builds passed without warnings or errors, all 463 tests passed, and the WPF layout verifier rendered 1,380 cases.
- Compile supported KeePass entry, group, URL, UUID, date/time and custom-string placeholders in Auto-Type entry titles, URLs and target-window filters. Load password, notes and custom-field values only when a matching pattern needs them, within the same authenticated read transaction, then clear the temporary entry. Keep the 4,096 UTF-16-code-unit expanded-filter limit and existing vault schema. Align the release-artifact verifier with the 461-test suite. Shared and legacy WPF Release builds passed without warnings or errors, all 461 tests passed, and the WPF layout verifier rendered 1,380 cases.
- Add KeePass local and UTC Auto-Type date/time placeholders, including sortable `DT_SIMPLE` forms and separate year, month, day, hour, minute and second components. Capture one local timestamp when expanding the sequence, derive UTC from that same instant, and use invariant formatting. Keep the existing SQLite vault format and expanded-text limit. Align the release-artifact verifier with the 459-test suite. Shared and legacy WPF Release builds passed without warnings or errors, all 459 tests passed, and the WPF layout verifier rendered 1,380 cases.
- Add KeePass `{UUID}` and `{URL:...}` Auto-Type placeholders for URL components, including scheme-free URL, scheme, host, port, path, query, user information, username and password. Format UUIDs as KeePass's 32-character uppercase hexadecimal representation of the UUID bytes. Invalid or relative URLs resolve unavailable components to empty text. Preserve existing vaults and the 4,096 UTF-16-code-unit expanded-text limit. Align the release-artifact verifier with the 458-test suite. Shared and legacy WPF Release builds passed without warnings or errors, all 458 tests passed, and the WPF layout verifier rendered 1,380 cases.
- Add KeePass `{GROUP}` and `{GROUP_PATH}` Auto-Type placeholders alongside `{GROUP_NOTES}`. Load the parent group name, KeePass-style dotted path and notes with the confirmed entry in one authenticated SQLite snapshot, then clear the execution context references after use. Keep the 4,096 UTF-16 code-unit expanded-text limit and preserve existing vaults without schema migration. Add tests for nested paths, root-group entries, case-insensitive placeholders and context cleanup. Align the release-artifact verifier with the 456-test suite. Shared and legacy WPF Release builds passed without warnings or errors, all 456 tests passed, and the WPF layout verifier rendered 1,380 cases.
- Add encrypted group notes to WPF and Avalonia, preserve existing SQLite vaults without migration, and round-trip root, active-group and recycle-bin notes through KDBX and KeePass XML where supported. XML merge imports preserve notes already on matching destination groups and warn that source root notes are not applied to an existing vault. Bound notes to 1,048,576 UTF-16 code units. Add an explicit advanced-search field for direct parent group notes and implement KeePass `{GROUP_NOTES}` in Auto-Type. Search remains opt-in, and expanded Auto-Type text remains limited to 4,096 UTF-16 code units. Align the release-artifact test gate with the 454-test suite. Shared and legacy WPF Release builds passed without warnings or errors, all 454 tests passed, and the WPF layout verifier rendered 1,380 cases. CI completed with 110 coverage reports despite the known Coverlet U+0001 Cobertura diagnostic.
- Add editable database names and encrypted descriptions to WPF and Avalonia vault defaults. Show the name in the unlocked window title, preserve name and description through KDBX import/export and credential rekey, and include them in KeePass XML export. The readable SQLite metadata header continues to expose the name, while descriptions stay encrypted. Existing XML imports still merge entries without overwriting destination-wide metadata. Fix the WPF unlock path so it reloads the saved description. Keep existing SQLite vaults compatible without a schema migration. Release and legacy WPF builds passed without warnings or errors, all 448 tests passed, and the WPF layout verifier covered 1,380 cases. Coverlet emitted its known U+0001 Cobertura diagnostic, while CI completed and found 110 reports.
- Allow WPF and Avalonia to change Argon2id iterations, memory and parallelism while rotating an existing vault credential. Re-encrypt entries, groups and authenticated metadata through the existing atomic rekey and create a pre-rekey recovery copy. Retain the prior KDF and credentials in existing backups, preserve data and vault schema, verify reopen with the replacement credential, and close the KDF dialog safely when the vault locks. Release and legacy WPF builds passed without warnings or errors, all 444 tests passed, and the WPF layout verifier covered 1,380 synthetic cases. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports.
- Add configurable Argon2id iterations, memory and parallelism when creating vaults from WPF, Avalonia or an Avalonia KDBX import. Calibrate iterations from one local derivation and a chosen target time, with a clear message when the 20-iteration limit prevents reaching the target. Preserve existing vault parameters without a migration. Release and legacy WPF builds passed without warnings or errors, all 442 tests passed, and the WPF layout verifier covered 1,380 synthetic cases. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports.
- Add age-based history maintenance to WPF and Avalonia. Remove revisions older than 1 to 365,000 days from all entries, including the recycle bin and templates, inside one cancellable SQLite transaction. Create a pre-maintenance recovery copy and preserve existing vault compatibility without a schema migration. Earlier backups can still contain removed history. Release and legacy WPF builds passed without warnings or errors, all 437 tests passed, and the WPF layout verifier covered 1,320 synthetic cases. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports.
- Add selective entry-history deletion to the WPF and Avalonia editors. Confirm the selected revision, clear its sensitive values in memory, preserve the remaining revisions, and save through the existing revision-checked entry flow. Cancelling the edit also cancels the deletion. Release and legacy WPF builds passed without warnings or errors, all 433 tests passed, and the WPF layout verifier covered 1,260 synthetic cases. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports. Vault backup files may still contain removed revisions.
- Add configurable KeePass-style per-entry history retention in WPF and Avalonia, with defaults of 10 items and 6 MiB and separate unlimited options. Apply limits atomically on each entry save by removing the oldest revisions, and keep caller history unchanged when a transaction rolls back. Preserve the settings through KDBX/XML export and KDBX import, remove the former 50-item export cap, and retain Format 1 history during migration. Format 2 vaults remain compatible without a schema migration. Release and legacy WPF builds passed without warnings or errors, all 432 tests passed, and the WPF layout verifier covered 1,200 synthetic cases. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports.
- Add batch expiration editing in WPF and Avalonia, allowing one date to be applied across selected entries or expiration to be cleared. Require a date when expiration is enabled, snapshot only changed entries, and retain the revision-checked atomic SQLite save with no vault migration. Release and legacy WPF builds passed without warnings or errors, all 426 tests passed, and the WPF layout verifier covered 1,200 synthetic cases including the batch editor. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports.
- Add batch custom-field operations in WPF and Avalonia to add or replace one exact key across selected entries, or remove it. Preserve each existing field's protection flag, protect newly created fields by default, include changes in history, and reject duplicate target keys before mutation. Keep the existing revision-checked atomic save and SQLite vault format. Release and legacy WPF builds passed without warnings or errors, all 425 tests passed, and the WPF layout verifier covered 1,140 synthetic cases. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports.
- Preserve every active group in KDBX imports, including empty top-level and nested groups, and allow groups-only KDBX databases to create a new vault. Include the group tree and entries in the same staging transaction before atomic publication. Remove obsolete unsupported-data report items for empty groups and group rules. Release and legacy WPF builds passed without warnings or errors, all 421 tests passed, and the WPF layout verifier covered 1,140 synthetic cases. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports.
- Preserve empty KeePass XML groups, including nested groups and XML files with no entries. Import source group paths and entry data in one SQLite transaction, retain supported default Auto-Type/search metadata on created groups, and leave existing group defaults intact. Allow group-only imports from both desktop interfaces and explain the included group count before confirmation. Update release-artifact verification for the 420-test suite. Release and legacy WPF builds passed without warnings or errors, all 420 tests passed, and the WPF layout verifier covered 1,140 synthetic cases. Coverlet reported its known U+0001 Cobertura diagnostic, while CI produced 110 reports.
- Add a vault-defaults editor in WPF and Avalonia for the new-entry username and root-group Auto-Type/search rules. Save the username and root-group settings atomically with a revision check and preserve older SQLite vaults without migration. Release build passed with zero warnings and errors, all 419 tests passed, and the WPF layout verifier covered the new dialog in 1,140 synthetic cases. Coverlet reported its known U+0001 Cobertura diagnostic, and CI still produced 110 coverage reports.
- Add tri-state group rules for KeePass-compatible Auto-Type and searching in WPF and Avalonia. Enforce inherited settings during Auto-Type selection and execution and during search, with an advanced-search option to ignore group search rules. Preserve supported rules in KDBX and KeePass XML exchange without migrating existing SQLite vaults. XML merges warn and leave explicit source-root rules unapplied to existing data. The Release build and all 417 tests pass.
- Add inherited group-level Auto-Type defaults to WPF and Avalonia. New entries inherit the nearest configured group sequence, and KDBX/XML import and export preserve supported values without changing existing vault payloads when unset.
- Refresh the archived WPF release package inventory with its already-restored BouncyCastle dependency, and align the legacy artifact verifier with the current 417-test suite.
- Add a per-vault default username for new entries in WPF and Avalonia. Store it encrypted in the authenticated SQLite metadata, preserve it through credential rotation and KDBX import/export, and leave existing entries unchanged.
- Keep explicit Avalonia entry selections across result pages in the same query. Show the selected count and a clear-selection command, and discard off-page selections when the authenticated vault snapshot changes. Batch operations continue to validate expected revisions and remain atomic.
- Add KeePass-style batch editing in WPF and Avalonia for title, username, password, URL, notes, tags and Auto-Type settings. Each field has an explicit apply switch, so empty values can be cleared deliberately while mixed values remain unchanged by default. Preserve history, custom fields and attachments, and save changed entries in one revision-checked SQLite transaction.
- Add multi-selection entry operations in WPF and Avalonia for moving, trashing, restoring and permanently deleting selected entries. Check every revision and commit each move, trash or restore batch atomically. Keep individual entry commands disabled in WPF when multiple entries are selected.
- Add encrypted entry templates groups, draft creation in WPF and Avalonia, and KDBX/XML group-reference round trips with transactional import.
- Offer explicit, filtered selection when multiple Auto-Type entries match, with a 100-candidate limit and the existing destination confirmation.
- Add ordered Auto-Type window associations with bounded wildcard and regular-expression matching, desktop editing, and KeePass KDBX/XML round-trip support.
- Add field-aware advanced search with simple terms, exclusions, bounded regular expressions, group scope and explicit opt-in for protected values. Keep search-only values out of grid results.
- Add a configurable generic CSV importer with encoding and syntax suggestions, column mapping, masked preview, protected custom fields and source-change detection. Support UTF-8, UTF-16 and Windows-1252, configurable separators and backslash escapes.
- Add KeePass-compatible RFC 6238 TOTP from protected `TimeOtp-*` custom fields, support `{TIMEOTP}` in Auto-Type and add timed code copying.
- Add an entry-editor TOTP setup dialog with live preview and protected KeePass field configuration, plus a live code display with countdown and copy action. Preserve unrelated custom fields when replacing a TOTP configuration.
- Add RFC 4226 HOTP from protected KeePass `HmacOtp-*` fields, advance the decimal counter atomically with the encrypted entry revision, and support show, copy and `{HMACOTP}` Auto-Type. QR/`otpauth://` import and clock-drift warnings remain outstanding.
- Add an HOTP setup dialog for KeePass secret encodings and counter values, with a non-consuming live preview. Preserve TOTP and unrelated fields when replacing HOTP settings.
- Import validated `otpauth://totp` and `otpauth://hotp` settings into their matching setup dialogs. Reject duplicates, unsupported parameters and invalid type-specific values. QR image decoding remains outstanding.
- Add encrypted KDBX 4.1 export from the active desktop app, with password and key-file credentials, atomic output, and preservation of groups, entries, attachments, history, custom fields and Recycle Bin contents.
- Correct the KDBX Argon2id identifier to the value in the KeePass file format specification. A synthetic export was opened with KeePass 2.62 and its password and protected custom field were recovered.
- Reject encrypted source payloads above 128 MiB before entry materialization, apply the 96 MiB conservative content estimate, and cap KDBX output at 128 MiB. Compatibility with additional KeePass releases remains an open check.
- Import KDBX 3.x alongside KDBX 4. Validate AES-KDF rounds and hashed blocks, cap decompressed KDBX 3 binaries at 128 MiB total, and add an encrypted KeePass 2.62 KDBX 3.1 fixture. Release solution tests pass 239/239.
- Import unencrypted KeePass 2.x XML exports into the selected vault folder and export active vault entries as bounded XML. Preserve supported fields, groups, history and attachments without changing the SQLite vault format. Reject DTDs, external entities, invalid UTF-8 and encrypted inner-stream values on import. Warn before either plaintext XML transfer.

## [1.3.1] - 2026-11-26

- Fix KeePass CSV format handling and improve KDBX import validation, credential prompts, and missing-file feedback.
- Add resizable entry-grid columns and save their widths per vault; keep the vault toolbar and filter controls on one row.
- Refresh the Windows taskbar icon after the window opens, and localize clipboard and missing-file guidance across all five supported languages.
- On Windows build 26300, allow credential copying only when Windows reports both clipboard history and roaming disabled; continue requesting per-item exclusion from history and synchronization.
- Treat SQLite corruption and non-database files as integrity failures while allowing other SQLite/I/O errors to surface as storage errors.
- Use the label “Username” in the English interface.

## [1.3.0] - 2026-11-24

- Import KeePass KDBX 4.0 and 4.1 into a new encrypted vault with a migration report.
- Use optional machine policy to enforce vault locking and restrict exports or Auto-Type.
- Reduce plaintext retention in entry grids, the editor and selected credential operations.
- Block credential copying when Windows clipboard roaming, Windows build 26300 or incompatible Linux clipboard managers make retention controls unreliable.
- Authenticate updates using an independently held publisher key and a signed freshness checkpoint. Install 1.3.0 manually to establish trust in the publisher key.

## [1.2.2] - 2026-11-23

- Use SQLitePass as the workspace heading.
- Fit the unlock window to its contents and integrate minimize, maximize, restore and close into the workspace header beside the menus.
- Highlight the destination folder while dragging an entry or group over it.
- Keep the entry editor tabs on one row. Fit Credentials at the default size and place any scrollbar beside the fields in smaller windows.

## [1.2.1] - 2026-11-23

- Restore the branded unlock card, light and dark palettes, nested group sidebar, icon toolbar, settings shortcuts and entry preview in the Avalonia desktop app.
- Restore entry double-click actions, column sorting, live search, recent vaults, folder drag-and-drop, and edit discard confirmation.
- Restore timed password reveals, saved window sizes and the Windows Ctrl+Alt+A Auto-Type shortcut with target confirmation.
- Document feature parity and remaining verification for each release from 1.0.0 through the published 1.2.0.
- Verify native Windows folder drag-and-drop and global Auto-Type with synthetic credentials. Test updates from the public 1.2.0 packages on Windows and Linux.

## [1.2.0] - 2026-11-22

### Added

- Ship the shared Avalonia app as a Windows x64 installer and portable build and as a Linux x64 AppImage, with separate update feeds.
- Add Linux clipboard expiry, tray integration, Auto-Type to X11 targets and automatic locking on logind session lock, suspend and Xfce Screensaver activation.
- Verify the Windows 1.1.3 upgrade, Linux AppImage replacement and restart, and desktop integration under X11 and XWayland.

### Changed

- Share the vault, entry editor, settings, password generator and search across Windows and Linux. Existing Vault Format 2 files and credentials remain compatible.
- Restore verified backups to a new destination and preserve the source files.
- Confirm the selected Auto-Type entry, target window and process before sending input.

### Fixed

- Lock the active vault after an unhandled dispatcher error or exit if the lock fails. Route unobserved task errors to the same recovery workflow.

## [1.1.3] - 2026-11-21

### Fixed
- Cancel active Auto-Type when the vault window is minimized, including when lock-on-minimize is disabled.
- Add a synthetic WPF regression for minimize cancellation without displaying a window or sending desktop input.
- Fail closed on unhandled dispatcher errors: lock the active vault before marking the exception handled, and shut down if a vault cannot be locked or no vault window is active. Unobserved task failures now schedule the same lock-or-shutdown response before being marked observed.
- Prevent reentrant editor closing when a vault lock arrives while an entry discard prompt is already closing the window.
- Preserve activation and updater shutdown requests that arrive before the app finishes starting.
- Remove the uninstalled copy's Windows startup entry when it belongs to that installation.
- Remove temporary SQLite journal files after vault backups.
- Correct release claims and repair incomplete recovery and incident-response documentation.

## [1.1.2] - 2026-11-18

### Changed
- Update Microsoft.Data.Sqlite to 11.0.0 and refresh locked transitive dependencies and their license notices.
- Refresh the SHA-pinned GitHub Actions used by the Windows verification and release workflow.
- Give stale revision/session conflicts a specific `VaultConflictException` so callers can distinguish concurrent changes from other invalid operations.
- Recheck the Auto-Type target window and owning process after each injected event, and stop when the target identity changes.
- Show the receiving process name in the Auto-Type confirmation and recheck the foreground target after async lookup.
- Let unexpected drag-and-drop errors reach the safe-lock handler and log expected tray-icon fallback failures.
- Treat only malformed or unauthentic canary data as an invalid credential; propagate unexpected engine errors.
- Retry concurrent application settings updates with bounded backoff under file-lock contention.

Vault format and user data are unchanged. The package is unsigned. The 1.1.2 readiness report documents the open native workflow, accessibility, durability and independent-review checks.

## [1.1.1] - 2026-11-17

### Fixed
- Restore and activate the existing unlock or vault window when SQLitePass is launched again while already running, including instances minimized to the notification area.
- Keep a hidden tray instance responsive to a new launch request by opening its unlock window.
- Ask a running instance to close and wait for it before Velopack updates or uninstalls, so the process and tray icon do not linger.

Vault format and user data are unchanged. Authenticode signing was outside the scope of this release.

## [1.1.0] - 2026-11-17

- Add a pinned Windows CI pipeline with coverage, WPF evidence, package/license/runtime/hash verification and silent installer/update/uninstall checks. Publish verified assets through a draft release, record source provenance and verify the anonymous public update feed with Velopack.

- Add folder breadcrumbs, exact tag and expiry filters across paged queries, explicit global-search scope, and separate operation/clipboard feedback.
- Add inline editor validation, edited-state feedback and discard confirmation. Compare the final draft on a worker, update bound history on the caller context, and skip unchanged existing records.
- Hide revealed entry, preview, list and custom-field values after a monotonic 15-second deadline, on deactivation and on lock. Clear hidden plaintext password controls and show actual attachment byte length.
- Exercise actual asynchronous provider loading, UI filters, dirty-editor lock, deadline and validation workflows in the isolated STA verifier without showing windows or sending desktop input.

- Bound the visible list to 200 rows and an estimated 8 MiB, with stable forward/backward cursors and global search/sort. Keep CSV export, Auto-Type matching and recycle-bin operations independent of the visible page.
- Load confirmed Auto-Type entries with custom fields and revision checks. Stream legacy migration in two validated passes, preserve child ownership and the original username/URL policy, and retain the key-file requirement.
- Replace tree/list emoji with vector icons, bound text previews, skip expensive quality scoring for oversized inputs, and correct selected-row colors in simulated high contrast.

- Move the application to .NET 10 and locked dependencies.
- Introduce authenticated vault format 2 with encrypted group/entry contents, record revisions and key epochs.
- Add guarded legacy migration, validated recovery with preservation of old journals, and versioned backup status.
- Fix session lock, key-file credential changes, draft cancellation, child data persistence, protected fields and Auto-Type target handling.
- Replace desktop-input tests with isolated adapters and recovery regression fixtures.
- Add deterministic build configuration, release checksums, optional certificate signing and explicit unsigned QA packaging.
- Make folder and entry imports atomic, cancellable and observable, with file parsing off the UI thread and strict CSV column validation.
- Merge independent preference edits across instances, reject conflicts, preserve readable recovery settings and distinguish startup-registration failures.
- Persist per-vault folder expansion without rewriting the vault; report global hotkey conflicts and implement Ctrl+H/F5.
- Allow toolbar wrapping and resizable, scrollable dialogs; translate the new import and shortcut-status flows into all five supported languages.
- Load heavy entry details on demand, reject partial-model writes and preserve full content when moving an entry from the list.
- Stream manifest hashing and process rekey, folder trash and recovery validation one entry at a time; reduce redundant AES-GCM and serialization buffers while retaining format-2 compatibility.
- Prepare edit drafts, restore revisions and handle attachment files off the UI thread; add guarded cancellation, atomic attachment export, refresh progress and local date display.
- Add format compatibility, overview integrity and attachment regression tests plus a bounded synthetic memory benchmark.
- Centralize all user interface strings in `TranslationCatalog` with embedded JSON catalogs for English, Italian, French, German, and Spanish; validate key parity and composite format arguments via automated tests (105 tests).
- Modernize accessibility across windows and dialogs: replace text emoji icons with the scalable vector `AppIcon` control (suppressing accessibility peers for decorative elements), and bind `AutomationProperties.Name` across input controls and action buttons.
- Align security terminology: explicitly clarify best-effort screen capture exclusion and differentiate verified backup presence from operational filesystem state.
- Add explicit recycle-bin restoration with a destination picker and revision checks; protect permanent deletion batches against stale confirmations.
- Stream CSV exports in the background with progress, cancellation and atomic destination replacement; preserve existing files on failure.
- Refresh the SDK to 10.0.404 and bundled runtime to 10.0.15; extend synthetic volume, WPF rendering and theme-contrast verification and include dependency license texts.
- The 1.0 release notes below are historical; absolute security and corruption-prevention claims are superseded by SECURITY.md and the current README.


All notable changes to **SQLitePass** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [1.0.2] - 2026-11-12

### 🛡️ Security & Privacy Hardening
- **Best-effort Screen Capture Exclusion**: Added optional Win32 `SetWindowDisplayAffinity` support (`WDA_EXCLUDEFROMCAPTURE`, with a `WDA_MONITOR` fallback). Supported capture paths may omit or blank protected windows; this does not block every capture method, spyware or privileged process.
- **Key-file Buffer Cleanup**: The selected `_keyFileBytes` buffer is cleared after derivation. This does not clear every copy held by the runtime or prevent memory-dump access to other copies.
- **Lock-time Memory Cleanup**: Locking releases references and requests garbage collection for eligible objects. It cannot guarantee that immutable .NET strings have been overwritten or immediately removed from process memory.

### 💾 Database, Performance & Resilience
- **Batch Import**: Added bulk entry writes in a SQLite transaction. Import time depends on vault size, storage, backup configuration and the imported data; no general speedup factor is claimed.
- **Database Integrity Check**: Added SQLite `quick_check` validation and a recovery-candidate flow. This checks database structure; it cannot repair every damaged file or guarantee recovery from physical media failure.
- **Recycle Bin & Soft-Delete**: First-time entry deletions move items to the Recycle Bin. Permanent deletion removes them from the active vault after confirmation, but prior backups or retained history may still contain copies; this is not a secure-erasure guarantee.

### 🚀 Multi-Platform Import Support
- **Bitwarden JSON Importer**: Added import of supported fields from unencrypted Bitwarden `.json` exports. This is not a full-fidelity round trip; unsupported item types are not necessarily converted to native SQLitePass features.
- **Browser CSV Importer**: Added import support for recognized CSV formats from Chrome, Edge, Firefox, Brave and Opera. Export layouts vary; review the imported data and retain the source export until it is verified.

### ✨ User Experience & Ergonomics
- **Interactive Folder / Group Drag & Drop**:
  - Drag and drop folders inside other folders to create nested subfolders.
  - Drag and drop folders above or below other folders to reorder them at the same level.
  - Drag folders out to empty space to promote them back to root level.
  - Built-in cycle detection prevents invalid loops (cannot drop a folder into itself or its descendants).
  - Added right-click context menu and keyboard shortcuts: **Move Up** (`Ctrl+Up`), **Move Down** (`Ctrl+Down`), and **Move to Parent Level**.
- **Interactive Entry Drag & Drop**: Drag credentials directly from the DataGrid onto sidebar folders to organize accounts seamlessly.
- **DataGrid Column Sorting**: Click any column header (*Title*, *User Name*, *Password*, *URL*, *Notes*, *Last Modified*) to sort entries in ascending or descending order.
- **Local Diagnostic File Logging**: Added thread-safe logger writing to `%APPDATA%\SQLitePass\logs\sqlitepass.log` with automatic 5 MB rotation.

---

## [1.0.1] - 2026-11-11

### 🎨 Visual & UI/UX Overhaul
- **Modern Minimalist Design**: Redesigned the entire user interface inspired by Bitwarden and modern KeePassXC principles.
- **Single-Card Unlock Dialog**:
  - Eliminated the double nested box-in-box layout.
  - Re-architected login into an elegant, centered modal dialog with smooth rounded corners (16px).
  - Standardized widths, heights (36px), and styling across Database file selector, Master Password, and Key File fields.
  - Sized primary "Unlock Vault" action button to full width, paired with subtle, clean secondary links for "Create New Vault..." and "Exit".
  - Replaced bulky backup status badge with a quiet, synchronized green indicator dot (`● Isolated .backup synchronized`).
- **Refined Light Mode (Tema Chiaro)**:
  - Replaced glaring white with a soothing, neutral **Slate-50** (`#F8FAFC`) dashboard background.
  - Clean crisp white cards (`#FFFFFF`) with subtle, well-defined **Slate-200/300** (`#E2E8F0` / `#CBD5E1`) borders.
  - High-readability typography with **Slate-900** (`#0F172A`) headings and **Slate-500** (`#64748B`) secondary labels, avoiding harsh pure black.
  - Gentle **Blue-100** (`#DBEAFE`) rounded selection pills for sidebar folder navigation.
- **Polished Dark Mode (Tema Scuro)**:
  - Harmonized palette using deep **Zinc-950** (`#09090B`) canvas, elevated **Zinc-900** (`#121215`) cards, and subtle **Zinc-800** (`#27272A`) border lines.
  - Soft **Zinc-100** (`#F4F4F5`) primary text with muted secondary labels.
- **Streamlined Toolbar**:
  - Replaced oversized `+` block with a cohesive, uniform 32×32px icon button bar.
  - Clean tooltips on hover and smooth opacity transitions for disabled actions.
  - Compact modern search input box with real-time filtering and dynamic placeholder.
- **Sidebar & DataGrid Ergonomics**:
  - Roomier vertical item padding with custom-templated rounded pill indicators on category/folder selection.
  - Enhanced DataGrid row height (36px) with clean horizontal-only dividers and high-contrast row selections.
  - Polished detail inspector card with subtle password entropy meter and rounded quick-copy buttons.

### 🐛 Bug Fixes
- **Password Generator Dialog Crash**: Fixed `NullReferenceException` caused by premature event triggers (`ValueChanged` on slider and `Checked` on checkboxes) during XAML component initialization.
- **Auto-Type Selection Crash**: Fixed a crash when minimizing cleared the selected-entry reference. Version 1.1.3 also cancels active Auto-Type on minimize. The separate race with global `SendInput` remains open.
- **Smart Context-Aware Action Buttons**: Top toolbar buttons (Copy User, Copy Password, Open URL, Auto-Type) and context menus are now dynamically enabled only when the selected entry actually contains that specific data, preventing misleading clickable states on empty fields.
- **Silent Background Auto-Lock**: Prevented the unlock window from aggressively popping up and stealing focus over other applications when idle timeout or Windows session lock occurs while the app is in the background or minimized to the System Tray. Cancelling unlock no longer abruptly shuts down the application.

### 🛡️ Core & Packaging
- Built official release binaries (Setup installer and Portable zip) for v1.0.1 using Velopack.

---

## [1.0.0] - 2026-11-10

### 🚀 Initial Official Release
- **Encrypted SQLite Storage**: Used AES-256-GCM payload encryption and Argon2id key derivation. SQLite structure and some metadata remained visible in this format.
- **SQLite WAL Transactions**: Used SQLite transactions and WAL recovery. These controls reduce software-level partial-write risk but do not guarantee survival of every power, filesystem, controller or media failure.
- **Automatic Backup**: Added a local `.kpd.backup` workflow. Backup creation and publication depend on successful writes, configuration and available storage; a same-device copy does not protect against device loss.
- **Global Auto-Type (`Ctrl+Alt+A`)**: Background hotkey for system-wide credential entry.
- **Password Management Features**: Custom fields, encrypted file attachments, history, CSV import/export and configurable clipboard clearing. This feature list does not imply complete format compatibility with KeePass or other password managers.
- **Multi-Language Support**: English, Italiano, Français, Deutsch, and Español.
- **Velopack Installer & Auto-Updater**: Native background updates and portable edition.
