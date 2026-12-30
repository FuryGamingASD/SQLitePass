# Rapporto storage della Fase 6.2

## Riscontro su main dopo #281 · `2ab11ea`

**6.2 confermata per arresti di processo e recupero.** Esaminati i due TRX e i quattro file JSON di benchmark del [run 52734818319](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52734818319). I quattro casi di arresto, le tre prove `RecoveryCopy*`, gli alias e la revisione obsoleta risultano superati anche nelle due suite locali. La classe xUnit dei casi definiti in `VaultFailureTests.cs` è `VaultSecurityTests`.

| Ambiente | Profili e comandi | Risultato |
| --- | --- | --- |
| Windows locale · Release | `dotnet SQLitePass.TestHost/bin/Release/net10.0/SQLitePass.TestHost.dll` con `--benchmark` e poi `--benchmark-many` | 96/96 e 10.000/10.000 riaperte |
| Windows x64 e Ubuntu 24.04 x64 · CI | `storage-benchmark/ordinary-attachment-history.json` e `large-entry-count.json` per piattaforma | Stessi conteggi su entrambi i sistemi |

Nei sei JSON snapshot, overview, corrispondenze e conteggio alla riapertura coincidono. La prima pagina contiene 96 o 200 voci. L’annullamento dopo la prima lettura lascia il vault leggibile. Il benchmark misura una pagina e il conteggio complessivo. La riapertura verifica autenticazione e conteggio. Le asserzioni specifiche sul contenuto e su Format 2 sono nei test di recovery.

**Controllo supplementare del checkpoint, 3/3 su Windows.** Il segnale del TestHost segue un’attesa temporizzata. Per verificare il punto raggiunto, in ciascuna prova si è usata una copia separata del vault sintetico del verifier, sotto `SQLitePass-tests-*`. Come nel test, mantenere una connessione con autocheckpoint disabilitato, eseguire `REINDEX sp_entries_group`, aprire una transazione di lettura su una seconda connessione e avviare il figlio `--checkpoint-pause`. A 200 ms dal segnale `checkpoint-in-flight` la prima connessione ha restituito `(1, -1, -1)` per `PRAGMA wal_checkpoint(PASSIVE)` in tutte le prove, con il figlio ancora attivo. Terminato solo il figlio e rilasciati i lettori, la riapertura ha confermato `integrity_check=ok`, `user_version=2` e conteggio invariato. La suite controlla separatamente l’autenticazione Core. Questo riscontro temporaneo non aumenta `ExpectedTests`.

## Evidenze originali di #280

**Codice verificato su `d343944e7438e3082c222605c8b6022cb4f1cc77`, PR #280.** Il lotto aggiunge prove di interruzione a livello di processo e due profili di carico sintetici. Non cambia lo schema SQLite, il payload autenticato o le API di storage. Format 2 e `PRAGMA user_version=2` restano invariati. Il catalogo resta **33 complete, 14 parziali, 0 mancanti e 1 fuori ambito**.

## Fixture e misure locali

Le fixture usano soltanto valori sintetici, identificatori fissi e un sale fisso. I nonce crittografici restano casuali. Le durate e le misure di heap descrivono una singola esecuzione locale e non sono soglie portabili.

| Profilo | Voci | Profondità gruppi | Allegato per voce | Snapshot storico per voce | DB e sidecar | Apertura | Snapshot completo | Overview | Ricerca paginata | Annullamento dopo prima lettura | Salvataggio | Copia autenticata | Riapertura |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Ordinario con allegato e storico | 96 | 1 | 128 KiB | 1 | 35.835.904 B | 126,07 ms | 195,61 ms | 167,12 ms | 190,72 ms | 121,93 ms · vault leggibile | 171,07 ms | 660,87 ms · 35.803.136 B | 121,20 ms · 96 voci |
| Conteggio elevato | 10.000 | 1 | 0 | 0 | 14.770.176 B | 158,92 ms | 246,13 ms | 231,92 ms | 239,20 ms | 55,06 ms · vault leggibile | 134,75 ms | 856,50 ms · 14.737.408 B | 98,44 ms · 10.000 voci |

Ambiente locale rilevato: Windows `10.0.26300`, .NET `10.0.15`, x64, quattro processori logici e 8.569.884.672 byte di memoria disponibile segnalata dal runtime. La pagina è limitata a 200 voci e a un budget stimato di 8 MiB, con una singola voce sovradimensionata ammessa per non saltare record. La misura di heap distingue allocazioni gestite e memoria mantenuta dopo il rilascio del risultato. Non rappresenta l’intera memoria del processo.

| Profilo | Snapshot completo, allocati/mantenuti | Overview, allocati/mantenuti | Ricerca paginata, allocati/mantenuti | Riduzione heap mantenuto tra snapshot e overview |
| --- | ---: | ---: | ---: | ---: |
| Ordinario con allegato e storico | 117.523.912 B / 46.539.616 B | 70.809.264 B / 100.240 B | 70.837.312 B / 100.264 B | 99,78% |
| Conteggio elevato | 61.204.672 B / 12.719.608 B | 57.496.848 B / 10.407.888 B | 61.178.144 B / 208.400 B | 18,17% |

La ricerca paginata ha trovato tutte le 96 o 10.000 voci e restituito al massimo 200 record. L’annullamento viene richiesto alla prima notifica di lettura. Dopo l’annullamento il provider resta autenticato e leggibile. Il salvataggio modifica una voce sintetica, la copia passa da `RecoverBackupCopyAsync`, e il candidato viene autenticato e riaperto con conteggio e Format 2 verificati. I file JSON prodotti da `Invoke-Ci.ps1` si trovano sotto `artifacts/verification/storage-benchmark/` e sono inclusi negli artefatti Windows/Linux della workflow Verify.

## Arresto controllato dei processi

Il TestHost accetta soltanto un vault sotto una directory temporanea `SQLitePass-tests-*`, con nome `vault.kpd`, e un segnale `.signal` fratello. I test avviano e terminano esclusivamente il processo figlio sintetico. Le credenziali e i dati sono fittizi.

| Punto | Sincronizzazione osservata | Stato dopo arresto e riapertura |
| --- | --- | --- |
| Prima del commit | Callback interno `BeforeCommit` blocca il figlio prima del commit | Integrità SQLite, autenticazione e Format 2 validi. La voce già confermata resta presente e la nuova voce non compare |
| Dopo il commit con WAL | Salvataggio completato; un lettore conserva lo snapshot precedente e il file WAL contiene frame | Integrità SQLite, autenticazione e Format 2 validi. La nuova voce committata è presente |
| Durante `wal_checkpoint(RESTART)` | Un lettore impedisce il completamento. Il figlio segnala il checkpoint ancora in corso e viene terminato mentre attende | Dopo il rilascio del lettore, integrità, autenticazione, Format 2 e stato confermato restano leggibili |
| Prima della pubblicazione di recovery | Test preesistente termina il figlio dopo la validazione della copia e prima della pubblicazione atomica | La destinazione non viene pubblicata e resta invariata. Un candidato cifrato di staging può rimanere dopo la terminazione forzata |

`VaultSecurityTests.AbruptExitAtCommitBoundaryReopensToTheLastConfirmedState` include i casi prima/dopo commit. `AbruptExitWhileWalCheckpointWaitsForReaderPreservesCommittedVault` verifica che il checkpoint sia ancora bloccato prima di terminare il figlio. I test di recovery già presenti coprono dati committati nel WAL con un lettore precedente, cancellazione e I/O failure, destinazioni occupate, staging e pubblicazione. `VaultFileSessionLeaseTests.PhysicalFileAliasesShareALeaseWhileCopiedFilesRemainIndependent`, `VaultSecurityTests.ConcurrentWritersLeaveTheLatestBackupComplete` e `StaleRevisionDoesNotOverwriteNewerData` coprono alias, copie indipendenti, contesa e revisione obsoleta.

## Verifiche e limiti

- Suite completa Debug **1.126/1.126** e suite Release **1.126/1.126**. Le tre nuove istanze teoriche/fact risultano **3/3** nel test mirato.
- Build Release dello shared solution e del TestHost completate con `--warnaserror` e zero warning. `Invoke-Ci.ps1` ha eseguito restore locked, suite Release, entrambi i benchmark, pacchetto CLI autonomo, verifier estensione, otto test browser e audit delle dipendenze.
- Verify [52718624776](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52718624776) è passato su Windows x64, Linux x64 e Assemble, sul commit verificato sopra. Entrambi i job hanno eseguito **1.126/1.126** test Release e hanno archiviato i due JSON sintetici. Gli artifact sono `verification-d343944e7438e3082c222605c8b6022cb4f1cc77` e `verification-linux-core-d343944e7438e3082c222605c8b6022cb4f1cc77`. Entrambe le piattaforme hanno riaperto 96/96 e 10.000/10.000 voci e annullato la lettura dopo il primo record. I due profili sono descritti in dettaglio nell’output di ogni piattaforma. Linux ha anche superato Xfce Clipman e XWayland. Windows ha superato il candidato nativo. Gli upgrade da release pubbliche sono stati saltati per identità preview e non vengono dichiarati eseguiti.
- Un primo Verify, [52716837264](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52716837264) su `0b6543d`, ha passato Linux e fallito Windows nel controllo d’integrità dopo la terminazione, con SQLite `disk I/O error`, mentre il figlio teneva anche il vecchio lettore. Il test è stato reso più esplicito mantenendo il lettore nello stesso processo del test, lasciando il writer nel figlio terminato e rilasciando il lettore prima della riapertura. Il WAL resta attestato oltre la testata e la versione committata viene verificata. La coppia prima/dopo commit ha passato otto ripetizioni locali Release, e il Verify finale sopra è verde su entrambi i sistemi.
- Windows locale e suite Debug verificati. La suite Debug completa è **1.126/1.126** e i tre test mirati d’interruzione sono passati **3/3**. Un run `Invoke-Ci.ps1` avviato direttamente dal percorso UNC ha incontrato il limite di Node nel risolvere `\\vboxsvr\\package.json`; gli stessi otto test browser e la procedura aggregata sono passati da una mappatura Windows temporanea. La mappatura è stata rimossa.
- Nelle esecuzioni originali il collector Coverlet Cobertura ha rifiutato il carattere XML `0x01` su Windows e Linux. Lo stesso problema era presente nella baseline della PR #279. Quattro esecuzioni Release Windows con `Format=json` hanno superato **1.130/1.130** test e prodotto ciascuna un report JSON valido dopo la deduplicazione delle copie byte-identiche. Nell’ultima, l’aggregazione ha contato **22.276/30.699 linee (72,6%)** e **13.992/23.810 branch raggiungibili (58,8%)**. Tra le quattro esecuzioni i valori osservati variano da 22.267 a 22.278 linee e da 13.992 a 14.015 branch. Le linee variabili ricadono in percorsi di timeout/annullamento CLI, retry per contesa di lease di backup, casi limite di normalizzazione qualità password e gestione dell’errore della preview. La variazione resta da esaminare prima di stabilire una baseline; questi risultati non sono una misura cross-platform e non applicano una soglia. `scripts/Invoke-CoreTests.ps1` valida un report nuovo, deduplica copie JSON byte-identiche e conserva il JSON come artifact CI, non come sorgente. Vedi [inventario 6.5](KEEPASS_PHASE_6_PARTIALS_INVENTORY.md).
- Una terminazione di processo non simula interruzione di alimentazione, arresto del kernel, scritture perse dalla cache del dispositivo o guasto fisico. I flush e le garanzie dell’hardware non sono certificati da questi test.
- Nessuna verifica con KeePass reale o server esterno viene attribuita a questo lotto. Queste prove restano separate nelle sezioni 6.3 e successive.

I risultati non promuovono alcuna delle 14 funzionalità parziali. La chiusura 6.2 richiede la matrice automatizzata Windows/Linux verde sulla PR e conserva separati i limiti di interruzione hardware.
