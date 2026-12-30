# Fase 6 · Revisione del recovery SQLite su Windows

**Candidato indipendente iniziale:** `51a20ec9819be87bcffce9ea1533e39eba371a1f`
**Ultimo commit integrato:** `cb36dcc601ae272bc2bfe4c793954fb3ed7e0d98` (PR #291)
**Stato:** diagnosi intermittente aperta. Dieci cicli pre-fix e dieci post-fix sono passati entrambi 30/30, un run mirato post-diagnostica 3/3 e il workflow post-merge Windows/Linux `52863382574`. Nessuna modifica al comportamento di recovery o ai controlli di integrità.

## Evidenza CI iniziale

Il workflow [Verify `52847440313`](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52847440313) è fallito su Windows mentre Linux è passato. La suite Windows ha riportato 1.145 successi su 1.147. Sono falliti:

- `VaultSecurityTests.AbruptExitWhileWalCheckpointWaitsForReaderPreservesCommittedVault`.
- `VaultSecurityTests.AbruptExitAtCommitBoundaryReopensToTheLastConfirmedState`, caso `before-commit`.

Entrambi hanno ricevuto `SQLite Error 10: disk I/O error` durante `CheckDatabaseIntegrityAsync`, prima dell’autenticazione e della verifica dello snapshot. Il caso `after-commit` della stessa teoria è passato. Questo risultato non prova né corruzione del vault né correttezza del contenuto nel run fallito, perché l’errore ha interrotto la sequenza prima dei controlli successivi.

## Sincronizzazione e confini dei processi

Il caso `before-commit` usa il callback `VaultIoStage.BeforeCommit`. Il processo figlio pubblica il marker sintetico da quel callback mentre la transazione è aperta. Il TestHost scrive prima un file temporaneo chiuso e poi lo rinomina atomicamente, quindi il test attende il marker completo, ne controlla il contenuto, termina il processo e attende `WaitForExitAsync` prima di riaprire SQLite.

Nel test checkpoint il processo figlio avvia `PRAGMA wal_checkpoint(RESTART)` mentre il processo padre mantiene una transazione di lettura sul frame WAL. Il vecchio test aggiungeva un’attesa fissa di 200 ms nel padre dopo il marker. Questa attesa è stata rimossa. Il figlio attesta il checkpoint ancora incompleto, pubblica `checkpoint-in-flight` con la stessa rinomina atomica e resta vivo fino alla terminazione esplicita, così la sincronizzazione usa il marker e lo stato del task SQLite.

Durante l’introduzione del controllo del contenuto del marker, il full Debug ha riprodotto una race nel nuovo test di sincronizzazione. Il padre tentava di leggerlo mentre `File.WriteAllText` del figlio era ancora aperto. Il writer è stato corretto con pubblicazione atomica del marker. Il run mirato successivo ha passato **3/3** scenari. Questa osservazione riguarda il protocollo del marker di test e non identifica la causa dell’errore SQLite 10 del workflow precedente.

## Diagnostica e controlli degli handle

I test controllano separatamente l’apertura esclusiva in sola lettura del database e degli eventuali file `-wal` e `-shm` dopo l’uscita del processo figlio e la chiusura delle connessioni parent. Il controllo è limitato a Windows, usa una scadenza esplicita di cinque secondi e fallisce con una descrizione dei file ancora occupati. Non ritenta `CheckDatabaseIntegrityAsync`.

Se l’integrità SQLite fallisce, il test riporta scenario, PID e codice d’uscita del figlio, codice SQLite base ed esteso, versione SQLite, sistema operativo/runtime, presenza, lunghezza, ultimo timestamp e disponibilità di apertura esclusiva per database e sidecar. I dati dei test sono sintetici.

`SqliteStorageProvider.CheckDatabaseIntegrityAsync` mantiene l’apertura read-only, esegue `quick_check` e `foreign_key_check`, restituisce `false` soltanto per codici di corruzione/non-SQLite e propaga gli errori I/O. Questo comportamento non è stato indebolito. L’autenticazione e i controlli sullo snapshot restano successivi all’integrità.

## Risultati ripetibili disponibili

- Sul Windows locale `Microsoft Windows 10.0.26300`, i dieci cicli iniziali dei tre casi del test process-boundary hanno passato **30/30** prove.
- Prima dell’ultima correzione di pubblicazione atomica del marker, il run mirato ha passato **3/3** casi e dieci ulteriori cicli hanno passato **30/30**. I controlli di apertura esclusiva sui file esistenti sono passati in ogni ciclo. Con la pubblicazione atomica, il run mirato ha passato **3/3** casi.
- Dopo la pubblicazione atomica del marker, suite Debug e Release complete hanno entrambe superato **1.147/1.147** test. Dieci ulteriori cicli in Release hanno superato **30/30** casi, includendo i controlli DB/WAL/SHM. Un nuovo errore `SQLite Error 10` non si è riprodotto localmente.
- Dieci cicli Release dopo la pubblicazione atomica del marker hanno superato 30/30 scenari, dopo dieci cicli iniziali pre-fix 30/30. Un run mirato dopo l’ultima modifica diagnostica ha passato 3/3 scenari. Le suite Debug/Release passano 1.147/1.147.
- La CI Windows/Linux/Assemble della PR #291 e il workflow post-merge `main` [52863382574](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52863382574) su `cb36dcc` sono passati. Un successo locale o di CI non dimostra l’origine del precedente errore intermittente.

## Valutazione causale corrente

L’evidenza individua il punto di osservazione nel controllo read-only eseguito dopo la terminazione forzata di un writer o checkpoint, ma non basta a distinguere ancora fra:

1. un errore temporaneo del VFS/SQLite durante la recovery di WAL/SHM;
2. un handle Windows residuo o incompatibile su database o sidecar;
3. un effetto ambientale del runner o del filesystem;
4. un difetto del test di sincronizzazione.

Le nuove osservazioni separeranno questi casi. Se un file non è apribile in modo esclusivo dopo l’uscita del figlio e la chiusura delle connessioni, il test segnalerà il problema di rilascio degli handle prima dell’integrity check. Se gli handle risultano liberi e ricompare l’errore, il codice esteso e i metadati dei sidecar serviranno per proseguire l’indagine SQLite/VFS. Non viene attribuita una causa senza questa evidenza.

Non è stata introdotta una retry generica, uno skip, una riduzione delle asserzioni, un ritardo aggiuntivo o una gestione che ignora `SQLITE_IOERR`. Format 2, `user_version=2`, recovery e autenticazione non cambiano.
