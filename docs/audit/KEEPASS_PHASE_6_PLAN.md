# Fase 6 · Parità di release e verifica

## Prossima attività dopo #315 · 2 gennaio 2027

**Base `c2471b6`, verifiche tecniche su `12f75bf`.** [Matrice API](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53312138161) completata per la ricerca (4/4) e per il salvataggio e reimport KDBX con ordine e override (6/6). Il lettore CSV ha superato anche i quattro confronti locali. Riprendere dalle osservazioni desktop. Per ogni esito conservare SHA del codice, sistema, versione del programma, risultato atteso, osservazione e riferimento alla prova priva di dati sensibili.

| Priorità | Prova da completare | Quando registrare un risultato |
| --- | --- | --- |
| 1 · 6.3, voci 1 e 4 | [KeePass desktop](KEEPASS_PHASE_6_KDBX_REPORT.md) 2.61.1 e 2.62 × KDBX 3.1, 4.0, 4.1 | Apertura e controlli dei dati per ciascuna coppia. Registrare ordine e reimport. Usare gli ingressi con `--ordered-override` anche per la voce 12 |
| 2 · Stessa sessione, voci 12 e 13 | Copie con OverrideURL verificato prima e dopo salvataggio, poi CSV standard e opzionale in ciascun client | Separare le sei osservazioni del campo dalle sei aperture generali e dai quattro import CSV. La prova del launcher Avalonia resta distinta |
| 3 · 6.4 | Mandato, revisore indipendente, perimetro e SHA concordati | Registrare rapporto e gestione dei rilievi. In assenza di incarico continuare le prove tecniche disponibili |
| 4 · 6.5 | Avalonia live, estensione 1.0.1 su profili isolati, receiver clipboard/drag e cattura effettiva | Applicare i criteri delle voci 12, 11, 5, 6 e 14 nell’[inventario](KEEPASS_PHASE_6_PARTIALS_INVENTORY.md). Distinguere staging, installazione, upgrade e comportamento osservato |

Se manca una sessione KeePass consentita, lasciare aperte le celle coinvolte. Le copie per la voce 12 si generano con il verifier. Provare Avalonia su loopback con annullamento senza richieste e conferma del percorso esatto. Se anche questo ambiente manca, passare al primo controllo eseguibile della tabella. Non reiterare controlli di versione o PR di solo riepilogo. Con sole dipendenze esterne, registrare per ogni blocco chi può risolverlo e quale prova manca.

## Evidenze precedenti

**2 January 2027 · Direct fill browser · candidate source from `6c088e5`.** Chrome 159 recorded the warning `background.scripts requires manifest version of 2 or lower.` The source now provides separate Manifest V3 manifests for Chromium and Firefox, both extension version `1.0.1`, and installer scripts stage distinct directories. Isolated Linux staging and the local Windows preview-package check pass. Node passes **51/51**, Browser .NET **86/86**, and Debug/Release **1,180/1,180**. Both Release solution builds pass with zero warnings. The updated package was not loaded into a live browser, so item 11 remains partial. KeePass desktop GUI remains 0/6 and 6.4 still awaits the client's mandate. The catalog remains **39/8/0/1**.

**PR #309 · conferma URL override WPF/Avalonia.** Il consenso riceve l’URL assoluto espanso e il flusso condiviso passa lo stesso `Uri` al launcher soltanto dopo consenso e controllo della sessione, della voce selezionata e della revisione prima/dopo. Dieci regressioni Core comprendono un server HTTP sintetico loopback con verifica del path esatto. Un test headless Avalonia controlla preview, conferma, annullamento e pulizia. Il test Core usa un launcher HTTP deterministico. Separatamente, la prova WPF/Chrome sul main 016c672 ha osservato il prompt, l’annullamento senza richiesta e l’apertura del path esatto tramite il launcher di sistema. Un verifier WPF controlla il dialogo protetto, la preview esatta, conferma e annullamento, l’affinità di cattura configurata e la pulizia dopo la chiusura; il gate Release verifica tutte le asserzioni. Debug/Release passano **1.180/1.180**, i due build Release hanno zero avvisi e UI Verification rende **1.860** casi. Il preview può includere dati sensibili. Nessuna voce cambia stato; voce 12 resta parziale.

**Verifier WPF direct-fill dopo lock · baseline candidato `1f725d3`, controllo pipe integrato in #314 `90bb526`.** Il Release UI verifier controlla lock sia durante picker sia durante conferma, chiusura dei dialoghi, nessun frame credenziali completo, pipe arrestata e riconnessione su sessione nuova. Un nuovo controllo negativo dimostra che l’istanza occupata non viene classificata come arrestata; il gate Release convalida l’asserzione nel JSON. Timeout di lettura e frame parziale falliscono la prova. UI Verification ha reso 1.860 casi. Nessun test live browser ripetuto e nessuna promozione della voce 11.

**Lotto ordine transazionale e perimetro XPath · candidato da `ec3c085`.** Quattro difetti Review306 sono stati riprodotti sul candidato precedente, distinguendo il contratto di visibilità da `CurrentGroup` e `EnableSearching`. L’ordine automatico viene pubblicato solo dopo il commit, e retry dopo rollback con inserimento intermedio conserva l’ordine corretto su disco, XPath, riapertura ed export. La ricerca XPath raccoglie proiezioni bounded in streaming e separa le viste normali e Cestino tramite ascendenza autenticata. Test mirati 10/10; Debug/Release 1.169/1.169; build Release shared e Legacy WPF 0 avvisi. Format 2 e compatibilità esistenti sono preservati. 6.3 resta aperta a 0/6 GUI, 6.4 attende mandato e 6.5 mantiene **39/8/0/1**.

**1 gennaio 2027 · Browser Windows live · candidato `3224f7f`.** La sessione WPF ha osservato Chrome `159.0.8154.113` compilare i due campi sintetici con submit count 0. L’utente attesta il completamento anche in Edge `159.0.4402.78` e Firefox `162.0.2`. I dettagli e gli SHA sono nella [guida browser](../BROWSER_FORM_FILL.md). Le tre prove hanno usato host staged ed estensione unpacked. Restano aperti installazione/aggiornamento tramite installer, Linux, lifecycle live completo, override URL confermato, KeePass desktop GUI **0/6** e revisione indipendente in attesa di mandato. Il catalogo resta **39 complete, 8 parziali, 0 mancanti e 1 fuori ambito**.

**1 gennaio 2027 · Checkpoint sul main `016c672`.** Le suite Debug/Release passano **1.180/1.180**, Browser .NET **86/86**, Node **51/51** e il verifier WPF `--session-only` passa. Chrome WPF ha fill sintetico osservato con submit count zero. La prova live di `OverrideURL` mostra preview e annullamento senza richiesta, poi apre il path esatto dopo conferma. L’item 12 resta parziale per round-trip KeePass GUI e prova Avalonia live. KeePass desktop resta 0/6, 6.4 attende mandato e item 11 resta parziale. Lo smoke test isolato dello script installer Windows passa. Restano install/upgrade browser-managed, Linux e lifecycle live.

**1 gennaio 2027 · [PR #305](https://github.com/FuryGamingASD/SQLitePass/pull/305) · ricerca XPath.** La scelta del committente sul documento multi-voce è implementata nel branch dedicato. Il Core valuta una proiezione bounded dello snapshot autenticato e associa i risultati alle identità delle voci con annotazioni non visibili a XPath. Il nuovo ordine opzionale è cifrato nel payload Format 2, senza migrazione; i payload legacy restano leggibili. Debug e Release passano **1.159/1.159**; il build Core Release `--warnaserror` ha 0 warning ed errori. La voce 4 rimane parziale solo per le sei prove GUI KeePass, tuttora 0/6. Il totale ufficiale rimane 39 complete, 8 parziali, 0 mancanti e 1 fuori ambito.

**1 gennaio 2027 · [PR #304](https://github.com/FuryGamingASD/SQLitePass/pull/304), codice `0d939bf` · affidabilità lifecycle login WPF.** Un test sintetico UI ha riprodotto la finestra di login ancora aperta dopo autenticazione e trasferimento della lease. Un secondo tentativo veniva rifiutato come vault già aperto. Il percorso di successo ora rimuove il blocco di chiusura solo dopo il completamento dell’autenticazione e il trasferimento della sessione. Il verifier conferma la chiusura, la lease mantenuta dal proprietario autenticato e il rifiuto della sessione duplicata. Node passa **51/51**, Browser .NET **86/86**, i test del progetto **1.156/1.156** in Debug e Release, e UI Verification rende **1.860** casi. Le build aggregate locali continuano a segnalare `WindowsBase` v4/v10 e `PresentationFramework` mancato nel target Windows di `SQLitePass.Desktop`; i build mirati Release di `SQLitePass.UI` e UI Verification passano. Al merge il fill live non era ancora stato osservato. La successiva prova Windows è registrata all’inizio di questo piano. La voce 11 resta parziale.

**31 dicembre 2026 · PR [#299](https://github.com/FuryGamingASD/SQLitePass/pull/299) verificata su `a46d96d`.** Il controllo indipendente passa da 4/8 a 8/8. Le verifiche automatiche sono nel [dossier](KEEPASS_PHASE_6_REVIEW_DOSSIER.md). La fase resta **2/5**. Per 6.3 confermare l’eseguibile effettivo nella sessione di prova e seguire il [rapporto KDBX](KEEPASS_PHASE_6_KDBX_REPORT.md). Per 6.4 serve il mandato del committente.

**31 dicembre 2026 · direct fill WPF, [PR #301](https://github.com/FuryGamingASD/SQLitePass/pull/301), integrata in `main` al commit `24ff7d18ee4da1e43ac051a7996953fab91d86d3`.** Il pipe autenticato è condiviso fra Avalonia e WPF. Il verifier UI rende 1.860 casi, inclusa la chiusura del picker sul lock. I test Browser .NET passano 86/86, Node 51/51 e Debug/Release 1.156/1.156. Verify, CodeQL e Semgrep post-merge sono verdi. Chrome 159 ha osservato il worker aggiornato su un form localhost sintetico senza invio. La voce 11 resta parziale perché la matrice browser installata e la sessione WPF live non sono state completate.

**Dipendenza esterna 6.5 · voce 11** — Al merge #301 il fill Chrome era stato osservato con Avalonia, mentre il tentativo WPF non era riuscito perché il login restava aperto. La correzione WPF è coperta da una regressione permanente. Il successivo fill con il candidato `3224f7f` è registrato nell’aggiornamento browser in apertura. Restano da osservare tab/finestra, redirect, revisione obsoleta, lock e riconnessione nella matrice live. Le prove simulate non sostituiscono le osservazioni reali.

Leggi [AGENTS.md](../../AGENTS.md) e il registro permanente di [HANDOFF.md](../../HANDOFF.md). Segui [catalogo](KEEPASS_FEATURE_CATALOG.md), [roadmap](KEEPASS_GAP_ROADMAP.md) e [scaletta](KEEPASS_PARITY.md) in quest’ordine.

## Registro · 2/5

Le cinque righe corrispondono alle cinque caselle della scaletta. 6.0 è un controllo preliminare. Aggiorna il registro dopo ogni lotto con commit, PR, prove, limiti residui e prossima dipendenza.

| Ordine | Stato | Risultato da archiviare | Dipendenza |
| --- | --- | --- | --- |
| 6.1 · Matrice Windows/Linux | CI verde · PR #279 | Matrice su `2c97e93`, Windows x64 e Linux x64. Suite Debug/Release 1.123/1.123, 1.680 layout, test CLI idle stdin, deadline estensione dopo ACK, Auto-Type Windows/XWayland, Clipman. [Rapporto](KEEPASS_PHASE_6_PLATFORM_MATRIX.md) · [Verify 52707223533](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707223533) · [Verify 52707228719](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707228719) | 6.0 |
| 6.2 · Robustezza dello storage | CI verde · PR #280 | Carico, annullamento, contesa, revisione obsoleta, interruzione prima/dopo commit, checkpoint e recovery. Debug/Release locali 1.126/1.126. Verify Windows/Linux e Assemble 52718624776. [Rapporto](KEEPASS_PHASE_6_STORAGE_REPORT.md) | 6.1 per le piattaforme provate |
| 6.3 · KDBX reale | Aperta · ordine e override via API 6/6, GUI 0/6 | Le versioni disponibili dipendono dalla sessione operatore. Verificare il binario effettivamente aperto e seguire la [matrice KDBX](KEEPASS_PHASE_6_KDBX_REPORT.md). Le verifiche sui file e gli script su KeePassLib restano distinti dalle osservazioni desktop. | 6.2 |
| 6.4 · Revisione indipendente | Dossier pronto, mandato in attesa | Registrare incarico, revisore, rapporto, decisioni e nuove prove | Autorizzazione del committente. Includere le prove 6.1–6.3 e dichiarare le esclusioni |
| 6.5 · Riconciliazione e verifica finale | Aperta · 39 complete, 8 parziali | La [matrice delle 14 voci iniziali](KEEPASS_PHASE_6_PARTIALS_INVENTORY.md) ne chiude sei nei rispettivi perimetri. Su `90bb526` passano Review311 8/8, Review306 10/10 e i controlli WPF di sessione. Restano 1, 4, 5, 6, 11, 12, 13 e 14 con le prove riportate in apertura. | 6.1–6.4, requisiti implementabili e verifica finale |

## 6.0 · Preparazione

1. Controlla `git status -sb`, `git worktree list`, `git stash list` e `gh pr list --state open`, incluse le draft. Preserva file locali, stash e altri worktree. Su una copia pulita esegui `git fetch origin`, `git checkout main`, `git pull --ff-only` e `git log --oneline f3b4c37..origin/main`. Verifica l’ascendenza di #277 e riprendi eventuali lavori pertinenti già aperti.
2. Usa SDK 10.0.404 e restore locked. Leggi i test e gli esiti disponibili prima di duplicare verifiche. La base di confronto di #277 è 1.123 test, 1.680 layout e una prova WPF separata per i trigger. Confronta il totale rilevato con `scripts/Verify-ReleaseArtifacts.ps1`. I test indipendenti temporanei non incrementano la suite.
3. Per la prima PR usa ad esempio `codex/phase6-platform-verification`. Mantieni insieme la matrice, le verifiche di piattaforma mancanti e le relative regressioni. Evita una PR di sola ricognizione. Se una regressione riapre una fase precedente, registra il caso e risolvilo prima di continuare.
4. Prepara il perimetro di 6.4 e individua chi deve autorizzare l’incarico. Non inviare materiali, assumere spese o pubblicare pacchetti senza autorizzazione. Puoi procedere con le prove tecniche durante l’attesa di una revisione esterna.

**Esito 6.0** — `main` era aggiornato su `c800010` dopo la PR #278 e conteneva #277. Non risultavano PR aperte. Sono rimasti intatti i due stash e i nove worktree preesistenti. SDK 10.0.404 e restore locked verificati. La suite base era allineata a `ExpectedTests=1123`, con 1.680 layout UI. È stato individuato che il timeout di risposta dell’estensione dopo ACK non veniva eseguito su Linux e che il test Xfce Clipman non era agganciato al workflow. Il mandato 6.4 è preparabile, ma l’incarico a un revisore esterno richiede autorizzazione.

### Come registrare ogni verifica

Usa una riga per combinazione di piattaforma e scenario, con dati esclusivamente sintetici. Registra `SHA | PR | sistema e ambiente | scenario e comando | atteso | osservato | esito | prova archiviata | limite o prossimo passo`. Distingui **passata**, **fallita**, **non eseguita**, **esterna** e **non supportata**. Se manca codice, registralo come requisito tecnico. Se manca un dispositivo, indica quale. Conserva nel repository rapporti sintetici privi di dati privati e collegamenti ai run. Archivia separatamente gli artefatti ammessi prima della loro scadenza. Nessun vault personale, chiave, log grezzo o output generato nei commit.

## 6.1 · Matrice Windows/Linux

Parti da [Verify](../../.github/workflows/verify.yml), [procedura CI](../CI_AND_RELEASE_VERIFICATION.md) e [supporto piattaforme](../CROSS_PLATFORM.md). Confronta le azioni effettivamente eseguite su ciascun runner. Un test che termina subito su un sistema non supportato non dimostra quel comportamento.

| Controllo | Windows x64 | Linux x64 | Criterio |
| --- | --- | --- | --- |
| Build, test, pacchetto | Avalonia, CLI, sandbox AppContainer e build Legacy WPF separata | Avalonia, CLI e sandbox Bubblewrap | Restore locked, build senza avvisi, risultati TRX e avvio dei binari del commit. Verificare anche la CLI con stdin inattiva e la scadenza dopo ACK |
| Accessibilità | WPF e Avalonia, poi Narrator o NVDA | Avalonia, poi Orca e AT-SPI | Login, ricerca, griglia, editor e regole trigger. Nomi accessibili, ordine del focus, tastiera, contrasto e DPI. Separare headless, rendering e prove native |
| Clipboard e Auto-Type | Proprietario della clipboard e ripristino dei formati di testo | X11 e XWayland con selezione vuota e senza gestore. Eseguire anche il caso con gestore rilevato | Testo sintetico al target corretto, scadenza, nessuna cancellazione di copie altrui, fallback sicuro. Per XWayland dimostrare acquisizione, ricezione e selezione finale vuota |
| Lock e isolamento | Evento di sessione, lock locale e globale | Sessione desktop reale o isolata dichiarata, X11/XWayland distinti | Due copie con ID coincidenti. Lock e revoca impediscono azioni tardive, lasciano indipendente l’altra finestra e distinguono le sessioni |

Riusa `scripts/Invoke-Ci.ps1`, `scripts/Verify-AvaloniaWindowsSessionLock.ps1`, `scripts/Verify-AvaloniaLinuxSessionLock.sh`, `scripts/Verify-AvaloniaXWayland.ps1` e `scripts/Verify-LinuxClipboardManagerRetention.sh` nei rispettivi ambienti. Consulta [accessibilità](../KEYBOARD_ACCESSIBILITY.md) e [Auto-Type](../AUTOTYPE_ASSOCIATIONS.md). Wayland nativo resta distinto da XWayland. Mantieni i vincoli sul gestore clipboard e sulle sessioni isolate descritti in AGENTS.

**Chiusura** — Ogni cella indica una prova osservabile o un limite motivato con attività residua. Chiudi la parte automatica solo quando tutte le prove eseguibili passano. Le prove native mancanti restano visibili nel registro e non ricevono esito positivo per deduzione.

**Esito 6.1** — Il verifier di timeout dell’estensione ora esegue il caso dopo ACK anche su Linux. Verify esegue la prova con Xfce Clipman su un candidato Linux nativo e conserva il rapporto sintetico. La verifica UI ha stabilizzato il proprio peer Windows per il focus e la cattura degli alias Enter. Un primo run su `e34031d` ha fallito gli alias Enter nel verifier, corretto su `7d71483`. Su `955a789`, il run push 52705490351 è passato e il run PR 52705517826 ha fallito il ripristino clipboard TCATO. La lettura dello stato clipboard ora gira su STA e i controlli hanno diagnostica separata. Build shared e Legacy WPF Release senza warning, suite Debug e Release 1.123/1.123, UI 1.680 e CI Verify Windows/Linux passano su `2c97e93` nei run 52707223533 e 52707228719. Un tentativo dal terminale locale non interattivo è fallito al probe clipboard, quindi non viene usato come evidenza nativa. Installazione/upgrade pubblici saltati per identità preview. Restano esterni Narrator/NVDA, Orca/AT-SPI, contrasto/DPI nativi, session lock Windows con Win+L e session lock logind reale. Wayland nativo resta non supportato. Le 14 parziali del catalogo sono invariate. [Matrice completa](KEEPASS_PHASE_6_PLATFORM_MATRIX.md).

## 6.2 · Database grandi, WAL, lock e recupero

- Parti da `VaultFailureTests`, `VaultSecurityTests`, `VaultFileSessionLeaseTests`, `VaultMergeTests` e `SQLitePass.TestHost`. I test esistenti di copia con lettore precedente e riapertura dopo interruzione sono la base. Documenta quali punti di interruzione sono davvero coperti.
- Genera fixture deterministiche di almeno due dimensioni, una ordinaria e una grande. Registra numero di voci, profondità, storico, allegati, dimensione su disco e risorse della macchina. Scegli e documenta i limiti prima della prova. Misura apertura, ricerca paginata, salvataggio, copia e riapertura, con annullamento e osservazione della memoria.
- In una directory temporanea dedicata avvia processi di prova separati. Sincronizzali con segnali ripetibili prima e dopo il commit, con WAL attivo, durante il checkpoint e prima della pubblicazione di una copia. Interrompi solo il processo di prova. Registra il punto realmente raggiunto. Conserva database, WAL e SHM necessari al recupero.
- Verifica contesa sullo stesso file e sugli alias, indipendenza delle copie, revisione obsoleta, recupero da backup e fallimento della recovery. Alla riapertura controlla integrità SQLite e autenticazione Core, Format 2, contenuti attesi, assenza di scritture parziali e rilascio del lease. Confronta gli stati ammessi rispetto all’ultimo commit confermato.

**Chiusura** — Su Windows e Linux gli scenari sono ripetibili e non producono perdita di commit confermati, duplicazioni o pubblicazioni incomplete. Registra separatamente gli eventuali residui cifrati di staging dopo arresto forzato. Segui [backup e recupero](../BACKUP_AND_RECOVERY.md).

**Esito 6.2** — PR #280 integra il commit di codice `d343944e7438e3082c222605c8b6022cb4f1cc77`. Verify [52718624776](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52718624776) è passato su Windows x64, Linux x64 e Assemble. Entrambi i job hanno eseguito 1.126/1.126 test Release e hanno archiviato i JSON dei profili sintetici. Le suite locali Debug e Release passano 1.126/1.126 e i tre test d’interruzione passano 3/3. Un primo run, 52716837264, ha fallito Windows nel controllo d’integrità dopo l’uccisione del writer mentre il lettore precedente apparteneva allo stesso figlio. Il test mantiene ora il lettore nello stesso processo xUnit, attesta il WAL e lo rilascia prima della riapertura. La coppia prima/dopo commit ha passato otto ripetizioni Release locali. Nessun formato o comportamento di storage prodotto è cambiato. La prova non simula guasti di alimentazione o hardware. Il report Cobertura originale non è stato prodotto per l’errore XML `0x01`, già presente nella baseline di #279. Il [lotto 6.5](KEEPASS_PHASE_6_PARTIALS_INVENTORY.md) ripristina la misura Coverlet in JSON senza gate percentuale. [Rapporto completo](KEEPASS_PHASE_6_STORAGE_REPORT.md).

## 6.3 · Interoperabilità KDBX reale

Usa la [provenienza delle fixture](../../SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md), la [guida KDBX](../KDBX_INTEROPERABILITY.md), la [matrice dati](KEEPASS_DATA_CONTRACT_MATRIX.md), `SQLitePass.InteropVerifier` e `scripts/Verify-KeePassRealInterop.ps1`. Parti dalle evidenze per KeePass 2.61.1 e 2.62. Verifica prima quali versioni reali sono disponibili.

1. Per i profili supportati 3.1, 4.0 e 4.1 registra produttore, lettore, versione esatta, formato, opzioni e provenienza. Distingui il client KeePass, KeePassLib e le letture interne.
2. Importa fixture di almeno due versioni reali in nuovi vault e confronta i dati attesi. Esporta da SQLitePass, apri con KeePass reale e controlla anche la reimportazione. Copri gruppi, Cestino, modelli, storico, allegati, icone, campi protetti, riferimenti, sequenze ereditate, OTP e tombstone rilevanti.
3. Verifica errori e limiti dichiarati, incluso il rifiuto di perdite non consentite. Registra hash delle fixture sintetiche, strumenti, versioni, esito e differenze senza credenziali o valori dei record. Usa la procedura delle fixture per l’input sintetico.

**Chiusura** — Ogni direzione richiesta ha prove riconducibili a produttore e lettore. Se manca una versione o un’applicazione reale, mantieni aperta quella combinazione. Un round-trip interno non sostituisce la verifica esterna.

**Esito automatizzato 6.3** — KeePass 2.62 ha prodotto fixture 3.1 e 4.0, mentre KeePass 2.61.1 ha prodotto la fixture 4.1 derivata dal KDBX 4.0. KeePassLib 2.61.1.0 e 2.62.0.0 hanno letto le tre fixture e i tre profili esportati da SQLitePass. Core ha importato ogni fixture in un nuovo vault autenticato e ha reimportato ogni export. I controlli coprono gruppi, Cestino, template negli export, cronologia, allegati, campi protetti, riferimenti, sequenza di gruppo, OTP, tombstone e icona 4.1. La correzione del nome XML di `DeletedObject` mantiene la lettura del vecchio `Object` usato da export SQLitePass precedenti. Debug e Release passano **1.130/1.130** test; build Release shared e Legacy WPF passano con `--warnaserror`, zero avvisi. Format 2 non cambia. La GUI KeePass non è stata verificata. Gli archivi portatili ufficiali 2.61.1 e 2.62 corrispondono agli hash pubblicati, ma lo strumento UI ha rifiutato il loro avvio. Tutte le sei coppie restano pendenti. Segui la [scheda di esecuzione e registrazione](KEEPASS_PHASE_6_KDBX_REPORT.md).

## 6.4 · Revisione indipendente

Aggiorna il [dossier esistente](KEEPASS_PHASE_6_REVIEW_DOSSIER.md) sullo SHA concordato con [modello di minaccia](../THREAT_MODEL.md), limiti, test e risultati 6.1–6.3. Includi storage, transazioni e recovery, import/export e gestione delle perdite, autorizzazioni e isolamento delle estensioni, trigger, CLI e confini browser. Il [rapporto della Fase 5](KEEPASS_PHASE_5_REVIEW.md) copre solo i casi descritti nel documento.

**Chiusura** — Registra chi ha commissionato la revisione, indipendenza del revisore, data, perimetro e riferimento al rapporto. Traccia ogni rilievo con impatto, responsabile, decisione, PR e nuova prova. Finché manca l’incarico o il rapporto, registra la dipendenza esterna. Non attribuire a CI, CodeQL o Semgrep il valore di una revisione indipendente.

## 6.5 · Catalogo e verifica finale

**Prove sulle otto voci** — Segui la sequenza indicata in apertura. Per ogni prova registra SHA, ambiente, comportamento osservato ed evidenza. Prepara i casi ripetibili con dati sintetici e procedi dove il sistema è disponibile. Registra le dipendenze esterne una volta, senza duplicare gli inventari.

Il conteggio iniziale alla chiusura della Fase 5 era **33 complete, 14 parziali, 0 mancanti e 1 fuori ambito**. La riconciliazione finale chiude sei voci con prova sufficiente nel perimetro documentato e registra **39 complete, 8 parziali, 0 mancanti e 1 fuori ambito**. Per ogni voce distingui requisiti implementabili, limiti di formato/policy, decisioni e verifiche esterne. 6.3 desktop e 6.4 indipendente restano aperte nel registro e non vengono sostituite dalla classificazione funzionale.

| Gruppo | Voci parziali da riesaminare | Evidenza da usare |
| --- | --- | --- |
| Database e protezione · 1 | 1 · Derivazione della chiave | Mantenere Argon2id per Format 2. Distinguere le prove dei profili KDBX da eventuali nuovi requisiti nativi. Nessuna migrazione implicita |
| Navigazione · 3 | 4 · Ricerca, 5 · Clipboard, 6 · Trascinamento | Verificare i limiti della proiezione XPath, i destinatari desktop, la scadenza e il rispetto della proprietà della clipboard |
| Password e accesso · 2 | 11 · Riempimento browser, 12 · Override URL | Verificare installazione e aggiornamento, conferma Avalonia/WPF, origine, scheda, lock e mancato invio. Distinguere broker #254, riempimento #258/#293 e apertura URL confermata |
| Portabilità · 1 | 13 · Esportazione CSV | Confrontare il mapping con i due client KeePass reali in una prova distinta da KDBX |
| Configurazione · 1 | 14 · Protezione dalla cattura dello schermo | Acquisizioni sintetiche su Windows, limiti documentati per GNOME e KDE |

Mantieni separati i controlli esterni della [scaletta](KEEPASS_PARITY.md), tra cui stampanti, PassKeeper e Steganos originali, browser installati e [WebDAV reale](../WEBDAV_REMOTE_VAULTS.md). Un backend assente richiede una decisione tecnica. Non ridurre le protezioni per far salire i conteggi.

Per ogni lotto esegui i test mirati, `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` e `git diff --check`. Per interventi desktop, rendering e hook applica le prove Release e native previste da AGENTS. Aggiorna una volta per lotto README, CHANGELOG, guide, registri e HANDOFF. Allinea i conteggi di `scripts/Verify-ReleaseArtifacts.ps1` alle prove effettive. Apri la draft solo a lotto completo, attendi i check sullo SHA corrente, poi ready, squash merge, eliminazione del branch e riallineamento di main.

**Verifica finale** — Quando tutti i requisiti implementabili sono completati e provati, esegui dal commit candidato con SDK fissato, fermandoti al primo errore. Usa una cartella nuova a ogni esecuzione.

```powershell
dotnet restore SQLitePass.slnx --locked-mode &&
dotnet restore SQLitePass.LegacyWpf.slnx --locked-mode &&
dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror &&
dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror &&
dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal --logger "trx;LogFileName=phase6-final.trx" &&
dotnet run --project SQLitePass.UI.Verification -c Release --no-build --no-restore -- "artifacts/verification/phase6-$([guid]::NewGuid().ToString('N'))" &&
git diff --check
```

Per le modifiche agli import assistiti esegui anche `dotnet run --project SQLitePass.WindowsImport.Verification -c Release --no-build --no-restore` in una sessione Windows interattiva. Archivia i risultati e registra quanto resta esterno. Ricalcola le 48 marcature e i subtotali nei due registri, senza sommare test mirati alla suite. Solo a criteri soddisfatti aggiorna il riepilogo finale in CHANGELOG e KEEPASS_PARITY e interrompi l’apertura di PR come previsto da AGENTS. Nessuna pubblicazione è implicita.
