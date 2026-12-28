# Fase 4 · Sessioni multiple e sincronizzazione SQLite

**Piano di lavoro per Luna. Nessuna implementazione di Fase 4 in questa revisione.** Base verificata [#261](https://github.com/FuryGamingASD/SQLitePass/pull/261), `0902c51`. La prima azione è **4.0**. Il primo obiettivo applicativo, superato il controllo, è **4.1**.

Leggere [AGENTS.md](../../AGENTS.md), la tabella permanente in [HANDOFF.md](../../HANDOFF.md), [catalogo](KEEPASS_FEATURE_CATALOG.md), [roadmap](KEEPASS_GAP_ROADMAP.md), [scaletta](KEEPASS_PARITY.md) e [contratti dati](KEEPASS_DATA_CONTRACT_MATRIX.md). Questo documento ordina le cinque caselle già previste. I nomi 4.1–4.5 identificano il lavoro, senza aggiungere voci al catalogo.

## 4.0 · Controllo di ingresso

1. Controllare stato, branch e PR, incluse le draft. Se la copia è sporca, conservare le modifiche locali. Allineare una copia pulita con `git fetch origin`, `git checkout main`, `git pull --ff-only`. Confrontare `git log --oneline 0902c51..origin/main` e `gh pr list --state open`. Se il piano è già integrato, non ripetere una PR di sola ricognizione.
2. Confrontare le undici righe permanenti con le [prove e i limiti delle Fasi 1–3](KEEPASS_PHASES_1_3_PLAN.md). Le caselle aggregate coprono il perimetro documentato. La parità del catalogo completo rimane aperta. Per ogni scostamento indicare requisito originario, prova mancante e motivo. Un difetto riproducibile nel perimetro concordato riapre la riga interessata, nell’ordine 1 → 2 → 3. Correggerlo prima di 4.1.
3. Separare le prove esterne ancora da svolgere dalle differenze tecniche. Il browser Core #254 è verificato. Il percorso diretto #258 è distinto e parziale. Per Chrome/Edge e Avalonia mancano le prove installate e di aggiornamento. Conservare il vincolo di non pubblicare l’host o l’estensione. Le prove esterne documentate possono restare aperte. Non qualificare come prova esterna un backend o una UI assente.
4. Registrare nell’handoff l’esito di ingresso, il commit esaminato e la prima riga eseguibile. Se non ci sono regressioni o requisiti implementabili ancora aperti **nei contratti delle Fasi 1–3**, proseguire con 4.1 nella stessa lavorazione. Non richiedere la chiusura di tutto il catalogo per avviare questa fase. Se un requisito controverso modifica il perimetro o il modello di sicurezza, documentare la scelta necessaria prima di implementarlo.

## Registro di avanzamento

| Ordine e casella nella scaletta | Stato a `0902c51` | Risultato osservabile per la chiusura | PR e prove nuove |
| --- | --- | --- | --- |
| 4.1 · Prima, sessioni | Aperta. #243 e #244 gestiscono recenti e cambio con blocco | Due vault restano aperti, indipendenti e bloccabili singolarmente o insieme | — |
| 4.2 · Seconda, modifiche esterne | Parziale. Esistono monitor e ricarica esplicita | Un cambio esterno viene attribuito al vault corretto senza perdere modifiche locali | — |
| 4.3 · Quarta, trasferimenti | Aperta. Esistono primitive di backup e ripristino | Copia consistente e verificata anche con WAL attivo, recupero provato | — |
| 4.4 · Terza, merge | Aperta. Manca una semantica di sincronizzazione tra copie | Conflitti visibili, decisioni ripetibili e applicazione atomica con recupero | — |
| 4.5 · Quinta, protocolli | Aperta. Nessun provider remoto dichiarato supportato | Matrice di supporto esplicita e prove di ciascun trasporto approvato | — |

L’ordine operativo anticipa il trasferimento sicuro rispetto all’applicazione del merge. Una copia verificata è necessaria per provare il recupero. Si può descrivere prima il modello di conflitto senza iniziare scritture fra copie.

## 4.1 · Sessioni indipendenti

**Partenza.** [VaultSession](../../SQLitePass.Core/Services/VaultSession.cs) possiede storage, motore e metadata. [Avalonia](../../SQLitePass.Desktop/VaultWindow.axaml.cs) conserva una singola `_session` e `SwitchVaultAsync` blocca la precedente. [WPF](../../SQLitePass.UI/MainWindow.xaml.cs) conserva storage, motore, metadata e generazione della sessione nella finestra. Preservare il [cambio esplicito](../RECENT_VAULTS.md) e aggiungere un percorso distinto per aprire un altro vault. La forma dell’interfaccia va scelta nel batch.

- Prima dei cambiamenti, estendere `AvaloniaRecentVaultTests` e i controlli WPF di login e blocco. Usare due vault sintetici A e B con credenziali diverse e voci omonime. Verificare anche tentativo di riapertura dello stesso file e copie distinte con lo stesso `VaultId`.
- Separare sessione aperta, file fisico e identità logica. Un percorso testuale o il solo `VaultId` non bastano per indirizzare i comandi. Rendere esplicita la gestione degli alias e delle copie. Evitare due writer inconsapevoli sullo stesso file.
- Vincolare a una sessione operazioni, cancellazione, selezione, editor, ricerca, gruppi, timer, preferenze, watcher e callback asincroni. Rifiutare i risultati obsoleti dopo cambio, lock, chiusura o rekey. Una modifica avviata su A non deve finire su B.
- Provare blocco singolo, blocco globale, chiusura, inattività e lock del sistema. Eliminare i riferimenti ai segreti e rilasciare le risorse della sola sessione coinvolta. Un login fallito o annullato su B non deve sbloccare, bloccare o alterare A fuori dalla policy.
- Definire un unico proprietario per hotkey, clipboard e pipe condivisi. Riesaminare [Auto-Type](../../SQLitePass.Desktop/VaultWindow.AutoType.cs) e [browser](../../SQLitePass.Desktop/VaultWindow.BrowserFill.cs). Un cambio fra scelta e uso deve impedire il riuso della conferma su un’altra sessione. Verificare stesso UUID e stessa revisione in A e B. In dubbio annullare, senza ripiegare sul primo vault disponibile. Per la ricerca globale Auto-Type fra vault sbloccati richiedere selezione non ambigua e ricontrollo del target. Nessuna ricerca implicita fra vault per il browser.

**Prova di uscita.** Riaprire A e B e controllare che ogni scrittura, backup e preferenza abbia raggiunto solo la destinazione prevista. Coprire lock durante operazioni pendenti, cancellazione, conflitti, chiusura di una sessione e pulizia globale in entrambi i client. Conservare le regressioni di #244. Non introdurre sync o rete in questo batch.

## 4.2 · Modifiche esterne per sessione

Partire da [monitor Avalonia](../../SQLitePass.Desktop/VaultWindow.ExternalChanges.cs), [monitor WPF](../../SQLitePass.UI/MainWindow.ExternalChanges.cs), [guida](../EXTERNAL_VAULT_CHANGES.md) e `LoadSnapshotStampAsync`. Il watcher segnala un possibile cambio. La decisione dipende dalla verifica autenticata.

- Simulare un secondo writer su A mentre B è attivo. Provare raffiche di notifiche DB/WAL/SHM, sostituzione del file, lock e chiusura durante il controllo. Nessun avviso o refresh su B.
- Distinguere variazione innocua, revisione superata, editor con modifiche pendenti e fallimento di integrità. Richiedere una scelta chiara per ricaricare o conservare il lavoro. Mantenere il percorso protetto di sola lettura dove previsto.
- Verificare che un aggiornamento arrivato dopo la conferma non sovrascriva una revisione più recente. Provare anche reload annullato e nuova lettura dopo riapertura.

## 4.3 · Copia e recupero

Riutilizzare [VaultBackup.cs](../../SQLitePass.Core/Database/VaultBackup.cs), inclusi `BackupDatabase` e `RecoverBackupCopyAsync`. Non copiare a mano il database attivo o i sidecar. Un checkpoint da solo non garantisce una copia coerente.

- Stabilire quando la sorgente è autenticata, come si isola lo staging e come si pubblica il risultato completo. Verificare la copia prima della pubblicazione e preservare la destinazione precedente se il controllo fallisce.
- Esercitare WAL con dati non ancora trasferiti al database, lettori e writer concorrenti, destinazione occupata, disco pieno simulato, annullamento e arresto fra staging e pubblicazione. Provare il ripristino reale con credenziali sintetiche e confronto di gruppi, voci, allegati, cronologia, Cestino e revisioni. Pulire solo i temporanei di proprietà dell’operazione.

## 4.4 · Merge tra copie

Prima di scrivere, definire e testare identità, relazione fra copie, base comune e gestione delle cancellazioni. `Id`, `KeePassUuid`, revisione locale e [DeletedObjects](../../SQLitePass.Core/Models/KeePassDeletedObject.cs) hanno significati diversi. Due copie divergenti possono avere lo stesso numero di revisione. Non scegliere il vincitore dal timestamp o dalla revisione più alta.

- Autenticare completamente entrambe le copie. Costruire prima un confronto senza scritture. Coprire modifiche indipendenti e concorrenti, spostamento o rinomina, edit contro cancellazione, ripristino, UUID ambiguo, collisioni di icone e gruppi ciclici. Non dedurre una cancellazione dalla sola assenza di una voce.
- Presentare all’utente conflitti e conseguenze senza rivelare segreti nei log. Conservare una traccia protetta delle decisioni. Ricontrollare le revisioni dopo la conferma. Applicare alla destinazione in una transazione autenticata, con copia di recupero verificata. Non promettere atomicità distribuita su due file.
- Verificare idempotenza, rollback su conflitto tardivo e annullamento, nessuna riattivazione dal Cestino, esclusione dei discendenti eliminati da ricerca, riferimenti, OTP e Auto-Type. Se serve un cambiamento di formato, documentare e testare migrazione e rollback prima di abilitarlo.

## 4.5 · Trasporti e limite di fase

Definire prima protocolli, file system, semantica di lock, integrità, sostituzione e comportamento offline. Per ogni adapter autorizzato usare lo staging verificato e il rilevamento dei conflitti. Provare timeout, revoca, upload parziale e destinazione cambiata. Non esporre credenziali in URL, settings o log. Nessun provider implicito. Una matrice di progetto da sola non chiude la voce del catalogo relativa all’accesso remoto.

**A ogni merge** registrare casella, PR, SHA, test, prove esterne e prossima dipendenza qui e nell’handoff. Conservare le undici righe originali. Aggiornare README, CHANGELOG, guide, matrice, catalogo e conteggi solo con evidenza. Seguire [AGENTS.md](../../AGENTS.md) per sessioni headless serializzate, build, test e PR. Non fare merge con check richiesti pendenti, rossi o conflitti. Al termine riconciliare le cinque caselle e le voci correlate. Plugin, trigger e CLI appartengono alla Fase 5.
