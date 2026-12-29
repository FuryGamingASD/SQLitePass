# Fase 5 · Estensioni, trigger e CLI

**Stato corrente** — La 5.1 è integrata nella PR #273 a `ab49f38`; [run 52541656874](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52541656874) supera Windows/Linux, entrambi i sandbox verifier e la suite **1.092/1.092**. La 5.2 è integrata nella PR #274 a `f9d2fa0`; [run 52554082024](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52554082024) supera Windows/Linux, Analyze C#, Semgrep e Assemble. La 5.3 CLI e la matrice 5.4 sono implementate sul branch `codex/phase5-cli`, codice `c4b1319`; `d0dade4` registra il fix SIGINT POSIX per processi Unix senza terminale. Debug e Release passano **1.117/1.117**, le build Release shared e Legacy WPF passano con `--warnaserror` senza warning/errori e il verifier UI ha reso **1.680** layout in `artifacts/verification/phase5-3-cli-20261229-171153-597`. Il publish self-contained Windows e il controllo `--version` sono passati localmente. La PR draft #275 è aperta; la prima esecuzione CI ha rilevato il limite SIGINT su Linux, corretto in `d0dade4`, e i check sulla revisione aggiornata sono in corso. Il catalogo dopo #274 conta **32 complete, 14 parziali, 1 mancante e 1 fuori ambito**. Il server WebDAV reale resta un audit separato e aperto.

Leggi [AGENTS.md](../../AGENTS.md) e il registro permanente in [HANDOFF.md](../../HANDOFF.md). Usa [catalogo](KEEPASS_FEATURE_CATALOG.md), [roadmap](KEEPASS_GAP_ROADMAP.md) e [scaletta](KEEPASS_PARITY.md) in quest’ordine. Le istruzioni storiche sullo stop dopo #271 sono superate dalla [revisione finale della Fase 4](KEEPASS_PHASE_4_PLAN.md).

## Registro · 2/4 chiuse

| Ordine e dipendenza | Casella della scaletta | Voce del catalogo | Stato e prove richieste per la chiusura |
| --- | --- | --- | --- |
| 5.1 dopo 5.0 | API versionata, permessi, isolamento | Architettura pubblica per plugin | Integrata in PR #273, `ab49f38`. `ExtensionApiTests` 8 casi, test UI 1, Debug/Release 1.092/1.092, verifier UI 1.680 e sandbox Windows/Linux pass |
| 5.2 dopo 5.1 | Evento, condizione, azione | Trigger configurabili | Integrata in PR #274, `f9d2fa0`. Suite Debug/Release 1.105/1.105, due build Release senza warning, verifier UI 1.680, Windows/Linux, Analyze C#, Semgrep e Assemble pass |
| 5.3 dopo 5.2 | Operazioni senza UI | API o CLI documentata | Implementata in `c4b1319`, fix SIGINT in `d0dade4`, PR draft #275 aperta. Debug/Release **1.117/1.117**, build Release shared/Legacy senza warning, UI 1.680. Check Windows/Linux e publish self-contained aggiornati in corso |
| 5.4 alla chiusura di 5.3 | Compatibilità d’uso KeePass | Valutazione trasversale | Matrice `KEEPASS_AUTOMATION_COMPATIBILITY.md` pubblicata nel branch. Fonti ufficiali KeePass 2.62, flussi limitati/mancanti/esclusi e audit WebDAV reale separato. Chiusura insieme a #275 |

La 5.2 integrata porta il catalogo a **32 complete, 14 parziali, 1 mancante e 1 fuori ambito**. La CLI resta l’unica lacuna implementabile aperta finché #275 non passa CI e merge. La 5.4 valuta l’uso e non aggiunge una voce. La compatibilità universale con plugin di terzi resta fuori ambito. La matrice e la guida CLI sono nella stessa PR del sottosistema 5.3.

## 5.0 · Controllo di ingresso nella stessa sessione di 5.1

1. Controlla `git status -sb`, `git worktree list`, `git stash list` e `gh pr list --state open`, incluse le draft. Preserva modifiche, stash e altri worktree. Su copia pulita esegui `git fetch origin`, `git checkout main`, `git pull --ff-only` e `git log --oneline 8f7cd5e..origin/main`. Riprendi eventuale lavoro pertinente già aperto prima di creare un branch.
2. Verifica che `8f7cd5e` sia antenato di main. Su SDK 10.0.404 ripristina le dipendenze in modalità locked e ripeti il controllo mirato sotto. Il riferimento è 25 test merge e 13 WebDAV su #271. I cinque test indipendenti erano temporanei. Nella suite esistono regressioni equivalenti, elencate nel registro Fase 4.
3. Controlla che restino soddisfatti i [contratti 1–3](KEEPASS_PHASES_1_3_PLAN.md) e i cinque requisiti della Fase 4. In caso di regressione riproducibile, registra ambiente, comando, atteso e osservato e risolvi prima la regressione. Tieni separati gli audit manuali aperti. Non duplicare la ricognizione in una PR.

```powershell
dotnet restore SQLitePass.slnx --locked-mode
dotnet test SQLitePass.Tests --no-restore --filter "FullyQualifiedName~VaultMergeTests|FullyQualifiedName~WebDavVaultProviderTests" --verbosity minimal
```

**Esito 5.0** — origin/main era `ab49f38`, con `8f7cd5e` antenato. Non c’erano PR aperte. Gli stash e i worktree elencati sono stati conservati. Restore locked superato e regressioni merge/WebDAV **38/38**. Non sono emerse regressioni delle Fasi 1–4 o modifiche a Format 2. La 5.2 già implementata è stata mantenuta, poi integrata in #274 a `f9d2fa0`. Il branch 5.3 è stato creato da quel main aggiornato.

## 5.1 · API per estensioni e isolamento

**Prima decisione** — Documenta nel [modello di minaccia](../THREAT_MODEL.md) chi esegue il client, come si verifica la sua identità e quali risorse il sistema operativo gli nega su Windows e Linux. Disegna il percorso di una richiesta di sola lettura, per esempio ottenere la versione del protocollo e, dopo consenso, un conteggio aggregato. I nomi e i casi d’uso qui proposti sono indicativi. Rendi espliciti i limiti delle operazioni supportate prima di eseguire codice esterno.

- Pubblica il contratto v1 con schema, versione, negoziazione, limiti di messaggi e tempi, errori stabili e criteri di evoluzione. Fornisci un esempio riproducibile separato dal processo desktop. Non caricare assembly, script o plugin KeePass nella UI o nel Core.
- Definisci l’identità dell’estensione, installazione esplicita, consenso per operazione e sessione, scadenza, revoca e disattivazione. Nega per default. Un aggiornamento che cambia identità o amplia i permessi richiede una nuova decisione. Un manifesto, un PID o un nome dichiarato dal client non provano l’identità.
- Isola l’esecuzione con restrizioni OS verificabili. Un processo separato da solo non garantisce isolamento. Limita accesso a file, rete, processi, ambiente e handle ereditati. Se i vincoli non sono disponibili, disabilita l’esecuzione e registra il limite. Nessun caricamento di estensioni non fidate finché queste prove non passano.
- Mantieni autorizzazione, proiezione minima e lettura autenticata nel Core. Ricontrolla sessione, file fisico, generazione, policy, revisione e ascendenza prima di ogni operazione. Invalida richieste pendenti a lock, chiusura, cambio chiave, revoca e sostituzione del file. Nessun accesso diretto a SQLite, oggetti di dominio, chiavi o stream di segreti.
- Copri con test un client conforme, versioni ignote, messaggi troncati o sovradimensionati, permessi mancanti, identità errata, replay, revoca fra controllo e uso, timeout, crash e pulizia. Usa due copie con UUID e revisioni identici. Verifica per ogni sistema operativo che il client di prova non possa leggere il vault o usare risorse vietate. Prova anche disabilitazione e ripristino senza perdere dati.

**Chiusura** — Il client di esempio usa il contratto pubblicato e riceve solo il risultato consentito. Dimostra dinieghi ed isolamento con test di integrazione. Se esiste solo un’interfaccia interna, la casella resta aperta. Il broker browser #254 e il riempimento diretto #258 conservano ambiti distinti.

## 5.2 · Trigger configurabili e audit

**Integrata in PR #274** — La prima tabella finita contiene solo l’apertura autenticata del vault, la condizione “conteggio di voci attive almeno pari alla soglia” e la notifica locale generica. Le regole e l’audit sono in preferenze locali, non nel vault; sono legati al path locale e al VaultId, persistenti, con creazione disattivata per default e gestione completa in WPF/Avalonia. Il conteggio usa la lettura autenticata Core. Le azioni e le letture ricontrollano sessione, identità fisica e regola attiva. Non c’è coda, il count è limitato a due secondi, l’evento per sessione è deduplicato e lock/revoca annullano l’azione. Gli audit mostrano ID opachi, outcome localizzato e timestamp, senza percorsi o dati dei record. L’audit iniziale deve persistere prima della notifica; se non riesce, l’azione non parte. Un errore nel completamento può lasciare visibile ActionPending.

**Prove locali** — `VaultTriggerAutomationTests` 12 casi e `AvaloniaTriggerRulesWindowTests` 1 caso. Al momento della chiusura, le suite complete Debug e Release passavano **1.105/1.105**. Build Release shared e Legacy WPF passavano senza warning/errori e il verifier UI rendeva **1.680** layout. Windows/Linux e analisi passati nella CI PR #274. Test coprono scope, regole off, count autenticato, anteprima senza effetti, condizioni vere/false, regole malformate/disattivate, duplicati, lock, revoca, timeout, fallimento audit/azione, audit senza stringhe sensibili e persistenza dopo reopen settings. L’evento è read-only e viene emesso solo dopo lettura autenticata riuscita, quindi non esiste un commit vault da rendere triggerabile. Il catalogo segna la voce completa.

- Definisci una tabella finita di eventi, condizioni e azioni con autorizzazioni e dati ammessi. Un primo flusso verificabile è una notifica locale generica dopo apertura autenticata, subordinata a una condizione esplicita. Offri creazione, modifica, attivazione, disattivazione, eliminazione e anteprima senza effetti nelle UI supportate. Documenta ambito e persistenza delle regole. Nessuna regola importata o copiata si attiva implicitamente.
- Emetti eventi dopo il commit. Associa ogni esecuzione alla sessione origine, applica la policy anche al momento dell’azione, limita coda, durata e ricorsione, definisci deduplicazione e annullamento. Escludi shell, comandi liberi, rete arbitraria, apertura di documenti, interpolazione di segreti, clipboard e Auto-Type impliciti.
- Rendi consultabili esito, motivo e orario con identificativi opachi e conservazione limitata. Niente payload, percorsi sensibili o contenuti dei record. Se l’audit persiste nel vault, verifica integrità, rollback, rekey, riapertura e idempotenza senza alterare la traccia del merge. Definisci cosa succede se l’audit obbligatorio non può essere scritto.
- Verifica condizione vera e falsa, regola disabilitata o malformata, evento duplicato, errore di commit, ciclo fra regole, revoca, lock durante la coda e isolamento fra finestre. Prova accessibilità, localizzazione e assenza di dati sensibili nell’audit.

**Chiusura** — Una regola completa sopravvive al riavvio, esegue solo l’azione prevista e lascia una prova visibile. I percorsi di rifiuto e la disattivazione sono testati. L’utente deve poter gestire la regola dal client.

## 5.3 · CLI e API senza interfaccia grafica

**Implementata in `c4b1319`, fix SIGINT in `d0dade4`, PR draft #275 aperta** — Il progetto separato `SQLitePass.Cli` offre `--help`, `--version` e `vault summary --file … [--key-file …] [--credential-stdin] [--timeout-ms …]`. Ogni operazione apre una nuova sessione autenticata e restituisce soltanto un conteggio aggregato. Nessuna credenziale in argomenti o variabili d’ambiente; terminale senza eco oppure stdin opt-in, buffer temporanei azzerati, input e operazione con limiti, lease del file e codici d’errore JSON redatti. Su Windows Ctrl+C usa `Console.CancelKeyPress`, su Unix `PosixSignalRegistration` per `SIGINT`, anche senza terminale. Non scrive il vault, non usa una sessione desktop, non migra Format 1 e non si installa con le UI.

**Verifiche locali** — `CliProcessTests` contiene 11 test che avviano l’apphost reale, `MasterKeySpanTests` aggiunge una regressione per l’input in buffer. Debug e Release passano **1.117/1.117**; le due build Release passano con `--warnaserror` e zero warning/errori. Il verifier UI ha reso **1.680** layout. Publish self-contained Windows e `--version` passati. Il test Linux di Ctrl+C e il pacchetto self-contained Linux attendono i check della revisione `d0dade4`. La prima revisione CI ha riprodotto il mancato segnale in sessione senza terminale; la correzione POSIX è ora inclusa. La guida è [CLI_AUTOMATION.md](../CLI_AUTOMATION.md). Nessun cambiamento a Format 2.

- Riusa il contratto e le autorizzazioni di 5.1. Mantieni separati gli avvii di Avalonia, WPF, host browser e verificatori. Documenta comandi utili e loro versione, ad esempio controllo autenticato del vault e riepilogo aggregato, con help, formato strutturato, errori e codici di uscita.
- Richiedi la selezione esplicita del file e autenticazione per ogni nuova sessione. Prevedi input interattivo senza eco e un canale dedicato e protetto per l’automazione senza terminale. Nessuna credenziale in argomenti, ambiente, cronologia, log o output. Nessun riuso silenzioso di una sessione desktop. Rifiuta file occupati, policy non valide e credenziali errate senza fallback.
- Limita stdout ai risultati ammessi e stderr a diagnostica redatta. Non stampare titoli, nomi, URL, password, OTP, stack trace con input o messaggi grezzi. Chiudi sessioni, rilascia lease e pulisci buffer anche su interruzione, pipe chiusa e timeout. Eventuali scritture richiedono transazioni autenticate e verifica delle revisioni.
- Esegui il binario effettivo in test di processo Windows e Linux con e senza terminale. Verifica help, versione, output analizzabile, autenticazione, rifiuto di opzioni per segreti, input mancante, credenziale errata, file in uso, integrità, annullamento e riapertura. Cerca marcatori sintetici nelle uscite, nei log e nei temporanei. Verifica distribuzione e istruzioni di utilizzo nel pacchetto di prova.

**Chiusura** — Un client esterno può completare un’operazione documentata senza UI e distinguere successo, errore e diniego senza ottenere segreti. La pubblicazione di release o su store è un’attività separata.

## 5.4 · Compatibilità d’uso e uscita

**Matrice pubblicata nella PR draft #275** — [KEEPASS_AUTOMATION_COMPATIBILITY.md](KEEPASS_AUTOMATION_COMPATIBILITY.md) confronta quattro flussi basati sulla documentazione KeePass 2.62, con fonti ufficiali per plugin, trigger e opzioni CLI. Distingue contratto estensioni limitato, trigger limitati, apertura autenticata CLI e riepilogo aggregato. Non attribuisce compatibilità binaria, non esegue plugin di terzi e separa il server WebDAV reale non verificato. La chiusura documentale segue i check e il merge #275.

Compila la matrice con una riga per ciascun flusso di estensione, automazione e CLI esaminato. Registra versione e fonte KeePass, risultato atteso, equivalente SQLitePass, permessi, sistemi provati, differenze, test e decisione motivata. Verifica gli esempi con fixture sintetiche. Distingui flussi equivalenti, limitati, mancanti ed esclusi. Non promettere compatibilità binaria né eseguire plugin di terzi per completare la tabella.

Chiudi la casella solo dopo aver pubblicato la matrice con prove e limiti. Riconcilia le tre voci del catalogo e le quattro della scaletta, riconta le parziali e registra i requisiti implementabili residui prima della Fase 6. Nessuna dichiarazione di parità complessiva finché rimangono lacune implementabili o manca il gate finale di [AGENTS.md](../../AGENTS.md).

## File di partenza e verifiche comuni

| Ambito | Riferimenti nel repository |
| --- | --- |
| Sessione e policy | `SQLitePass.Core/Services/VaultSession.cs`, `VaultFileSessionLease.cs`, `MachinePolicy.cs` e test `VaultFileSessionLeaseTests`, `MachinePolicyTests` |
| Letture, scritture e audit | `SQLitePass.Core/Database/SqliteStorageProvider.cs`, `VaultMerge.cs` e [matrice dati](KEEPASS_DATA_CONTRACT_MATRIX.md). Conserva Format 2. Ogni eventuale cambio richiede migrazione e rollback provati |
| Precedenti di autorizzazione | `SQLitePass.Core/Services/BrowserFillAuthorizationBroker.cs`, `BrowserFillAuthorizationBrokerTests` e `AutoTypeCandidateAggregatorTests`. Studia i vincoli di revoca e selezione senza estendere implicitamente i permessi browser |
| Avvio e interfaccia | `SQLitePass.Desktop/Program.cs`, `SQLitePass.UI/Program.cs`, `SQLitePass.UI.Verification` e [procedure di accessibilità](../KEYBOARD_ACCESSIBILITY.md) |

Per ogni lotto parti da main aggiornato e usa un branch `codex/`. Aggiungi test mirati e controlli negativi prima della chiusura. Gli errori di sintassi sono validazione utente. Riserva il percorso di errore d’integrità dello storage ai dati non attendibili del vault. Serializza le sessioni headless nella raccolta xUnit dedicata e rilasciale prima di rimuovere i vault sintetici.

1. Esegui `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` e `git diff --check`. Per modifiche di UI, rendering o hook esegui anche le due build Release con `--warnaserror`, test Release e verifier in una directory univoca come da AGENTS. Registra separatamente i test di processo e di piattaforma.
2. In un solo commit documentale finale aggiorna README, CHANGELOG, guide, modello di minaccia, matrice se interessata, catalogo, roadmap, scaletta, questo registro e HANDOFF. Aggiorna `ExpectedTests` in `scripts/Verify-ReleaseArtifacts.ps1` solo in base alla suite effettiva. Versiona solo fixture sintetiche riproducibili ed escludi gli artefatti generati.
3. Apri la draft a lotto completo. Controlla tutti i check sullo SHA corrente, correggi sul branch e attendi il verde prima di ready e squash merge. Elimina il branch remoto e riallinea main con fast-forward. Nel commit documentale registra esiti, limiti e prossima riga. Integra numero PR e SHA di merge nell’handoff al primo aggiornamento utile. Conserva le undici righe permanenti. Se review o policy esterne bloccano, documenta il blocco e fermati.
